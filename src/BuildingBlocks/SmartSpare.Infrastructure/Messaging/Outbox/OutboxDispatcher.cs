using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace SmartSpare.Infrastructure.Messaging.Outbox;

/// <summary>
/// Background service that drains every module's outbox (ADR 0003): claims batches with
/// FOR UPDATE SKIP LOCKED, publishes them in-process and marks them delivered. Safe with several
/// host instances. Polls while idle and keeps draining while there is work.
/// </summary>
public sealed partial class OutboxDispatcher(
    IServiceScopeFactory scopeFactory,
    IEnumerable<IOutboxStore> stores,
    IIntegrationEventPublisher publisher,
    OutboxMonitor monitor,
    TimeProvider time,
    IOptions<OutboxOptions> options,
    ILogger<OutboxDispatcher> logger) : BackgroundService
{
    private readonly IOutboxStore[] _stores = [.. stores];

    /// <summary>Reads every outbox's status into the <see cref="OutboxMonitor"/> (metric and health check, #31).</summary>
    public async Task RefreshStatusAsync(CancellationToken cancellationToken)
    {
        var statuses = new List<OutboxStatus>(_stores.Length);
        foreach (var store in _stores)
        {
            var scope = scopeFactory.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                var status = await store.GetStatusAsync(scope.ServiceProvider, cancellationToken).ConfigureAwait(false);
                if (status.Exhausted > 0)
                {
                    LogParked(status.Exhausted, store.Schema);
                }

                statuses.Add(status);
            }
        }

        monitor.Update(statuses);
    }

    /// <summary>One pass over all outboxes; returns the number of messages claimed.</summary>
    public async Task<int> DispatchOnceAsync(CancellationToken cancellationToken)
    {
        var total = 0;
        foreach (var store in _stores)
        {
            var scope = scopeFactory.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                var claimed = await store.DispatchBatchAsync(scope.ServiceProvider, publisher.PublishAsync, options.Value, cancellationToken)
                    .ConfigureAwait(false);
                if (claimed > 0)
                {
                    LogDispatched(claimed, store.Schema);
                }

                total += claimed;
            }
        }

        return total;
    }

    /// <summary>
    /// Dispatches until no message is due or <paramref name="limit"/> has passed; returns the number of messages claimed.
    /// A job run in a service image (<c>--job</c>) never starts the host, so this background service never runs there, and
    /// the job's events (a publish job's) would wait until the service itself wakes: the job drains its outbox before it
    /// exits. A message that fails backs off and is not due again within the drain, so the loop ends; the service's own
    /// dispatcher retries it later.
    /// </summary>
    public async Task<int> DrainAsync(TimeSpan limit, CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(limit);
        var total = 0;
        try
        {
            int claimed;
            while ((claimed = await DispatchOnceAsync(timeout.Token).ConfigureAwait(false)) > 0)
            {
                total += claimed;
            }
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            LogDrainStopped(total, limit);
        }

        return total;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var nextStatus = DateTimeOffset.MinValue;
        while (!stoppingToken.IsCancellationRequested)
        {
            var claimed = 0;
            try
            {
                if (time.GetUtcNow() >= nextStatus)
                {
                    await RefreshStatusAsync(stoppingToken).ConfigureAwait(false);
                    nextStatus = time.GetUtcNow() + options.Value.StatusInterval;
                }

                claimed = await DispatchOnceAsync(stoppingToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
#pragma warning disable CA1031 // The dispatcher must survive a database outage and retry.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                LogFailed(ex);
            }

            if (claimed == 0)
            {
                await Task.Delay(options.Value.PollingInterval, stoppingToken).ConfigureAwait(false);
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Outbox {Schema}: dispatched {Count} message(s).")]
    private partial void LogDispatched(int count, string schema);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox drain stopped after {Limit} with {Count} message(s) claimed; the service's dispatcher delivers the rest.")]
    private partial void LogDrainStopped(int count, TimeSpan limit);

    [LoggerMessage(Level = LogLevel.Error, Message = "Outbox dispatch failed; retrying after the polling interval.")]
    private partial void LogFailed(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Outbox {Schema}: {Count} integration event(s) ran out of delivery attempts and wait for an operator (docs/operations/OUTBOX.md).")]
    private partial void LogParked(long count, string schema);
}

public static class OutboxRegistration
{
    /// <summary>Registers the in-process publisher and the dispatcher. Called by the host when a database is configured.</summary>
    public static IServiceCollection AddOutboxDispatcher(this IServiceCollection services, Action<OutboxOptions>? configure = null)
    {
        services.AddOptions<OutboxOptions>().Configure(o => configure?.Invoke(o));
        services.TryAddSingleton<IIntegrationEventPublisher, InProcessIntegrationEventPublisher>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddMetrics();
        services.TryAddSingleton<OutboxMonitor>();
        services.AddHealthChecks().AddCheck<OutboxHealthCheck>("outbox");
        services.AddHostedService<OutboxDispatcher>();
        return services;
    }
}
