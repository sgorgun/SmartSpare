using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using SmartSpare.Infrastructure.Jobs;
using SmartSpare.Infrastructure.Messaging.Outbox;

namespace SmartSpare.Host;

/// <summary>
/// <c>--job &lt;name&gt;</c> in the single host (docs/operations/FORECASTING_JOBS.md, "Running a job again"): runs one job
/// through <see cref="JobRunner"/> and exits instead of serving HTTP, as a service image does. The host is never started, so
/// Quartz does not run; the outbox dispatcher runs for the job's duration and the outbox is drained before the process
/// exits. The single host delivers events in process, so what a job writes is consumed before it ends: the forecast run's
/// planning snapshot is answered by Inventory and Fleet, and <c>inventory.demand-publish</c> fills Forecasting's copies
/// (the demo pipeline after "Load demo data", STAGE_8_PLAN 15.37).
/// </summary>
internal static partial class HostJobMode
{
    private static readonly TimeSpan OutboxDrainLimit = TimeSpan.FromMinutes(2);

    /// <summary>Runs one job by name.</summary>
    public static Task<int> RunAsync(WebApplication app, string job) =>
        RunAsync(app, (services, ct) => JobRunner.RunAsync(services, job, ct));

    /// <summary>Runs <paramref name="work"/> (one job, or <see cref="DemoPipeline"/>) with the outbox dispatcher running.</summary>
    public static async Task<int> RunAsync(WebApplication app, Func<IServiceProvider, CancellationToken, Task<int>> work)
    {
        ArgumentNullException.ThrowIfNull(app);
        ArgumentNullException.ThrowIfNull(work);
        var meters = app.Services.GetService<MeterProvider>();
        var tracers = app.Services.GetService<TracerProvider>();
        var loggers = app.Services.GetService<LoggerProvider>();

        var outbox = app.Services.GetServices<IHostedService>().OfType<OutboxDispatcher>().SingleOrDefault();
        if (outbox is not null)
        {
            await outbox.StartAsync(app.Lifetime.ApplicationStopping).ConfigureAwait(false);
        }

        var exitCode = await work(app.Services, app.Lifetime.ApplicationStopping).ConfigureAwait(false);
        if (outbox is not null)
        {
            await outbox.StopAsync(CancellationToken.None).ConfigureAwait(false);
            try
            {
                var claimed = await outbox.DrainAsync(OutboxDrainLimit, app.Lifetime.ApplicationStopping).ConfigureAwait(false);
                LogOutboxDrained(app.Logger, claimed);
            }
#pragma warning disable CA1031 // Reported through the exit code; the events stay in the outbox for the host's dispatcher.
            catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
            {
                LogOutboxDrainFailed(app.Logger, ex);
                exitCode = JobRunner.Failed;
            }
        }

        const int FlushTimeoutMilliseconds = 10_000;
        meters?.ForceFlush(FlushTimeoutMilliseconds);
        tracers?.ForceFlush(FlushTimeoutMilliseconds);
        loggers?.ForceFlush(FlushTimeoutMilliseconds);
        return exitCode;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Job outbox drained: {Count} message(s) claimed.")]
    private static partial void LogOutboxDrained(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "The job's outbox could not be drained; the host's dispatcher delivers it when the host runs.")]
    private static partial void LogOutboxDrainFailed(ILogger logger, Exception exception);
}
