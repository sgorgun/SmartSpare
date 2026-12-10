using SmartSpare.Bff;

namespace SmartSpare.Gateway;

/// <summary>
/// Wakes every service from zero when a browser becomes active (ADR 0009 amendments 4 and 5): when the web app loads, the
/// sign-in page included, and after a sign-in. Each service scales to zero on its own, so without this the first page of
/// every module waited 20–30 seconds for its service; the wake-up starts them all while the user is still signing in.
/// The fan-out is the one of <c>/warmup</c> (each service's <c>/health/ready</c> over internal ingress), runs in the
/// background so the sign-in answer never waits for it, and runs at most once per <see cref="MinimumInterval"/>, however
/// many sessions start.
/// </summary>
public sealed partial class ServiceWakeUp(
    IHttpClientFactory clients, TimeProvider time, IHostApplicationLifetime lifetime, ILogger<ServiceWakeUp> logger) : IBffSessionObserver
{
    /// <summary>The named client of the fan-out (the warm-up's 90-second timeout).</summary>
    public const string HttpClientName = "service-wake-up";

    /// <summary>A started service stays up for its cool-down period (at least 300 s), so one wake-up a minute is plenty.</summary>
    public static readonly TimeSpan MinimumInterval = TimeSpan.FromMinutes(1);

    private long _lastWakeTicks = long.MinValue;

    /// <summary>The latest wake-up, or a completed task when none ran; tests await it.</summary>
    public Task LastWakeUp { get; private set; } = Task.CompletedTask;

    public void SessionActive()
    {
        var now = time.GetUtcNow().UtcTicks;
        var last = Interlocked.Read(ref _lastWakeTicks);
        if (last != long.MinValue && now - last < MinimumInterval.Ticks)
        {
            return;
        }

        if (Interlocked.CompareExchange(ref _lastWakeTicks, now, last) != last)
        {
            return;   // another session started the wake-up at the same moment
        }

        LastWakeUp = Task.Run(() => WakeAsync(lifetime.ApplicationStopping));
    }

    private async Task WakeAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var client = clients.CreateClient(HttpClientName);
            var results = await Task.WhenAll(GatewayRoutes.Modules.Select(m => WarmupEndpoint.ProbeReadyAsync(client, m, cancellationToken)))
                .ConfigureAwait(false);
            var ready = 0;
            long slowest = 0;
            foreach (var result in results)
            {
                ready += result.Status == 200 ? 1 : 0;
                slowest = Math.Max(slowest, result.Milliseconds);
            }

            LogWokeUp(ready, results.Length, slowest);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The gateway is stopping.
        }
#pragma warning disable CA1031 // A wake-up is best effort: the user's own request starts the service anyway.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogFailed(ex);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Session wake-up: {Ready} of {Total} services ready after {Milliseconds} ms.")]
    private partial void LogWokeUp(int ready, int total, long milliseconds);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Session wake-up failed; each service starts on its first request instead.")]
    private partial void LogFailed(Exception exception);
}
