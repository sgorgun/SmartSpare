using Microsoft.Extensions.Http.Resilience;

namespace Microsoft.Extensions.Hosting;

/// <summary>
/// Timeouts of every HTTP call between the apps (the gateway's calls to Identity, the warm-up, Contracts queries between
/// services; ADR 0009 amendment 4). In Azure every service scales to zero, and a call to a service that is starting waits
/// until it is ready: about 21 s for one service, up to about 45 s when several start together. The standard handler's
/// defaults (10 s per attempt, 30 s in total) turned a cold Identity into a 503 at sign-in, so an attempt may take 60 s and
/// the call 90 s; the circuit breaker samples twice the attempt time, as the resilience library requires.
/// </summary>
public static class ColdStartTolerance
{
    public static readonly TimeSpan AttemptTimeout = TimeSpan.FromSeconds(60);

    public static readonly TimeSpan TotalTimeout = TimeSpan.FromSeconds(90);

    public static void Configure(HttpStandardResilienceOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.AttemptTimeout.Timeout = AttemptTimeout;
        options.TotalRequestTimeout.Timeout = TotalTimeout;
        options.CircuitBreaker.SamplingDuration = AttemptTimeout * 2;
    }
}
