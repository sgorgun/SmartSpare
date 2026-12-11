using System.Diagnostics.Metrics;
using OpenTelemetry.Metrics;

namespace Microsoft.Extensions.Hosting;

/// <summary>
/// Which metrics leave a process, with which attributes and buckets (STAGE_10_PLAN R26). Grafana Cloud Free allows
/// 10,000 active series (ADR 0018 §5); on 10 December production peaked above 12,000, mostly from instruments no
/// dashboard or alert rule reads. Only what a panel or a rule of <c>infra/observability</c> reads is exported:
/// <list type="bullet">
/// <item>ASP.NET Core hosting: <c>http.server.request.duration</c> and <c>http.server.active_requests</c>;</item>
/// <item>Kestrel: <c>kestrel.active_connections</c> only;</item>
/// <item>every SmartSpare meter (<c>SmartSpare.*</c>), whose attributes are already bounded.</item>
/// </list>
/// Dropped: Blazor's component metrics (one series set per component and parameter on the prerendering gateway),
/// the HTTP client and DNS histograms, authentication, authorization, routing, rate limiting, memory pool and runtime
/// metrics. Traces and logs are unchanged. <c>TelemetryContractTests</c> keeps every dashboard and rule fed.
/// </summary>
public static class MetricSelection
{
    public const string HostingMeter = "Microsoft.AspNetCore.Hosting";
    public const string KestrelMeter = "Microsoft.AspNetCore.Server.Kestrel";
    public const string RequestDuration = "http.server.request.duration";
    public const string ActiveRequests = "http.server.active_requests";
    public const string ActiveConnections = "kestrel.active_connections";

    /// <summary>
    /// Ten boundaries instead of the default fourteen. The p95 alert fires above 2 s (rules.json), so 1, 2 and 5 s are
    /// boundaries; the dashboards' p50/p95 need no finer steps for requests that take milliseconds to seconds.
    /// </summary>
    public static readonly double[] RequestDurationBoundaries = [0.01, 0.025, 0.05, 0.1, 0.25, 0.5, 1, 2, 5, 10];

    /// <summary>
    /// The attributes a dashboard or rule reads (route, method, status, error type, scheme). Dropped:
    /// <c>network.protocol.version</c>, which no panel reads and which doubles a route's series when HTTP/1.1 and
    /// HTTP/2 both reach it.
    /// </summary>
    public static readonly string[] RequestAttributes =
        ["http.route", "http.request.method", "http.response.status_code", "error.type", "url.scheme"];

    /// <summary>The meters a process listens to besides its own <c>SmartSpare.*</c> meters.</summary>
    public static readonly string[] FrameworkMeters = [HostingMeter, KestrelMeter];

    /// <summary>The view for one instrument: drop it, reshape it, or keep it as it is (<see langword="null"/>).</summary>
    public static MetricStreamConfiguration? Select(Instrument instrument)
    {
        ArgumentNullException.ThrowIfNull(instrument);

        return instrument.Meter.Name switch
        {
            HostingMeter when instrument.Name == RequestDuration => new ExplicitBucketHistogramConfiguration
            {
                Boundaries = RequestDurationBoundaries,
                TagKeys = RequestAttributes,
            },
            HostingMeter when instrument.Name == ActiveRequests => null,
            KestrelMeter when instrument.Name == ActiveConnections => null,
            HostingMeter or KestrelMeter => MetricStreamConfiguration.Drop,
            _ when instrument.Meter.Name.StartsWith("SmartSpare.", StringComparison.Ordinal) => null,
            _ => MetricStreamConfiguration.Drop,
        };
    }
}
