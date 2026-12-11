using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using OpenTelemetry;
using OpenTelemetry.Metrics;

namespace SmartSpare.ArchitectureTests;

/// <summary>
/// The metric selection of STAGE_10_PLAN R26 against what Grafana reads. Every metric that a dashboard of
/// <c>infra/observability/dashboards</c> or an alert rule of <c>rules.json</c> queries must still leave the process,
/// with the attributes the queries group or filter by; everything else stays home. The pipeline under test is the real
/// one (<c>ConfigureOpenTelemetry</c>), read by an in-memory reader.
/// </summary>
public sealed partial class TelemetryContractTests
{
    private static readonly string Observability = Path.Combine(Solution.RootDirectory, "infra", "observability");

    /// <summary>Prometheus name in Grafana → the instrument that produces it.</summary>
    private static readonly Dictionary<string, (string Meter, string Instrument)> Framework = new(StringComparer.Ordinal)
    {
        ["http_server_request_duration_seconds_bucket"] = (MetricSelection.HostingMeter, MetricSelection.RequestDuration),
        ["http_server_request_duration_seconds_count"] = (MetricSelection.HostingMeter, MetricSelection.RequestDuration),
        ["http_server_request_duration_seconds_sum"] = (MetricSelection.HostingMeter, MetricSelection.RequestDuration),
        ["http_server_active_requests"] = (MetricSelection.HostingMeter, MetricSelection.ActiveRequests),
        ["kestrel_active_connections"] = (MetricSelection.KestrelMeter, MetricSelection.ActiveConnections),
    };

    /// <summary>Series Grafana Cloud produces itself (usage, synthetic probes, the local Prometheus).</summary>
    private static readonly HashSet<string> Platform =
        ["grafanacloud_instance_active_series", "prometheus_tsdb_head_series", "probe_success"];

    /// <summary>Labels the queries use that come from the resource or the scrape, not from an attribute.</summary>
    private static readonly HashSet<string> ResourceLabels = ["job", "instance", "le", "method_route"];

    [Fact]
    public void Every_metric_a_dashboard_or_rule_reads_is_exported()
    {
        var exported = Export(provider =>
        {
            foreach (var (meter, instrument) in Framework.Values.Distinct())
            {
                Emit(meter, instrument);
            }

            Emit("SmartSpare.Caching", "smartspare.cache.requests");
        });

        var unknown = new List<string>();
        foreach (var name in ReferencedMetrics())
        {
            if (Platform.Contains(name))
            {
                continue;
            }

            if (name.StartsWith("smartspare_", StringComparison.Ordinal))
            {
                // Every SmartSpare meter is kept whole; its instruments are created by the modules themselves.
                exported.ShouldContainKey("smartspare.cache.requests");
                continue;
            }

            if (!Framework.TryGetValue(name, out var source))
            {
                unknown.Add(name);
                continue;
            }

            exported.ShouldContainKey(source.Instrument, $"{name} is read by Grafana but no longer exported");
        }

        unknown.ShouldBeEmpty("Grafana reads a metric this test does not know: add its source to Framework or Platform");
    }

    [Fact]
    public void The_request_duration_keeps_every_label_the_queries_use_and_the_alert_boundary()
    {
        var exported = Export(_ => Emit(MetricSelection.HostingMeter, MetricSelection.RequestDuration));

        var duration = exported[MetricSelection.RequestDuration];
        duration.Boundaries.ShouldBe(MetricSelection.RequestDurationBoundaries);
        duration.Boundaries.ShouldContain(2.0, "the p95 alert fires above 2 s");
        duration.TagKeys.ShouldNotContain("network.protocol.version");

        var labels = HttpQueryLabels().Where(label => !ResourceLabels.Contains(label)).ToList();
        labels.ShouldNotBeEmpty();
        foreach (var label in labels)
        {
            MetricSelection.RequestAttributes.Select(key => key.Replace('.', '_')).ShouldContain(label);
        }
    }

    [Theory]
    [InlineData("Microsoft.AspNetCore.Components", "aspnetcore.components.update_parameters.duration")]
    [InlineData("System.Net.Http", "http.client.request.duration")]
    [InlineData("System.Net.NameResolution", "dns.lookup.duration")]
    [InlineData("Microsoft.AspNetCore.Server.Kestrel", "kestrel.connection.duration")]
    [InlineData("Microsoft.AspNetCore.Authentication", "aspnetcore.authentication.authenticate.duration")]
    [InlineData("Microsoft.AspNetCore.Routing", "aspnetcore.routing.match_attempts")]
    [InlineData("System.Runtime", "dotnet.gc.collections")]
    public void A_metric_no_panel_reads_stays_in_the_process(string meter, string instrument)
    {
        var exported = Export(_ => Emit(meter, instrument));

        exported.ShouldNotContainKey(instrument);
    }

    private static Dictionary<string, Exported> Export(Action<MeterProvider> emit)
    {
        var exporter = new CapturingExporter();
        var builder = Host.CreateApplicationBuilder();
        builder.ConfigureOpenTelemetry();
        builder.Services.AddOpenTelemetry().WithMetrics(metrics => metrics
            .AddMeter("SmartSpare.Caching", "Microsoft.AspNetCore.Components", "System.Net.Http",
                "System.Net.NameResolution", "Microsoft.AspNetCore.Authentication", "Microsoft.AspNetCore.Routing",
                "System.Runtime")
            .AddReader(new BaseExportingMetricReader(exporter)));

        using var host = builder.Build();
        var provider = host.Services.GetRequiredService<MeterProvider>();
        emit(provider);
        provider.ForceFlush().ShouldBeTrue();
        return exporter.Metrics;
    }

    /// <summary>Records one value with the attributes ASP.NET Core sets, on a meter of the given name.</summary>
    private static void Emit(string meterName, string instrumentName)
    {
#pragma warning disable CA2000 // The meter lives until the provider has read it; the process ends the test run.
        var meter = new Meter(meterName);
#pragma warning restore CA2000
        var tags = new TagList
        {
            { "http.route", "/api/v1/inventory/parts" },
            { "http.request.method", "GET" },
            { "http.response.status_code", 200 },
            { "url.scheme", "http" },
            { "network.protocol.version", "1.1" },
        };
        meter.CreateHistogram<double>(instrumentName, unit: "s").Record(0.2, tags);
    }

    /// <summary>Metric names: identifiers left after removing label lists, selectors and strings, not called.</summary>
    private static IEnumerable<string> ReferencedMetrics() =>
        Queries().Select(query => LabelValues().Replace(query, "${metric}"))
            .Select(query => Strings().Replace(Selectors().Replace(Groupings().Replace(query, " "), "{}"), " "))
            .SelectMany(query => MetricName().Matches(query).Select(match => match.Groups["name"].Value))
            .Where(name => name.Contains('_', StringComparison.Ordinal) && !Functions.Contains(name))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal);

    private static IEnumerable<string> HttpQueryLabels() =>
        Queries().Where(query => query.Contains("http_server_", StringComparison.Ordinal))
            .SelectMany(query => Label().Matches(query).SelectMany(match =>
                match.Groups["labels"].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)))
            .Select(label => label.Split(['=', '!', '~'], 2)[0].Trim())
            .Where(label => label.Length > 0 && !label.StartsWith('$') && !label.StartsWith('"'))
            .Distinct(StringComparer.Ordinal);

    private static readonly HashSet<string> Functions =
        ["histogram_quantile", "clamp_min", "clamp_max", "max_over_time", "last_over_time", "label_values", "sort_desc",
         "label_join", "label_replace", "count_over_time", "avg_over_time", "sum_over_time"];

    private static List<string> Queries()
    {
        var queries = new List<string>();
        var files = Directory.GetFiles(Path.Combine(Observability, "dashboards"), "*.json")
            .Append(Path.Combine(Observability, "grafana", "provisioning", "alerting", "rules.json"));
        foreach (var file in files)
        {
            using var document = JsonDocument.Parse(File.ReadAllText(file));
            Collect(document.RootElement, queries);
        }

        queries.Count.ShouldBeGreaterThan(20);
        return queries;
    }

    private static void Collect(JsonElement element, List<string> queries)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in element.EnumerateObject())
                {
                    if (property.Name is "expr" or "query" or "definition" && property.Value.ValueKind == JsonValueKind.String)
                    {
                        queries.Add(property.Value.GetString()!);
                    }

                    Collect(property.Value, queries);
                }

                break;
            case JsonValueKind.Array:
                foreach (var item in element.EnumerateArray())
                {
                    Collect(item, queries);
                }

                break;
        }
    }

    [GeneratedRegex(@"(?<![\w$])(?<name>[a-z][a-z0-9_:]*)(?![a-z0-9_:]|\s*\()")]
    private static partial Regex MetricName();

    [GeneratedRegex(@"\b(?:by|without|on|ignoring|group_left|group_right)\s*\([^)]*\)")]
    private static partial Regex Groupings();

    /// <summary>A template variable <c>label_values(metric, label)</c>: keep the metric, drop the label.</summary>
    [GeneratedRegex(@"label_values\((?<metric>[^,()]*(?:\{[^}]*\})?)\s*,[^)]*\)")]
    private static partial Regex LabelValues();

    [GeneratedRegex(@"\{[^}]*\}")]
    private static partial Regex Selectors();

    [GeneratedRegex(@"""[^""]*""")]
    private static partial Regex Strings();

    [GeneratedRegex(@"(?:by|without)\s*\((?<labels>[^)]*)\)|\{(?<labels>[^}]*)\}")]
    private static partial Regex Label();

    private sealed record Exported(double[] Boundaries, string[] TagKeys);

    private sealed class CapturingExporter : BaseExporter<Metric>
    {
        public Dictionary<string, Exported> Metrics { get; } = new(StringComparer.Ordinal);

        public override ExportResult Export(in Batch<Metric> batch)
        {
            foreach (var metric in batch)
            {
                double[] boundaries = [];
                var keys = new SortedSet<string>(StringComparer.Ordinal);
                foreach (ref readonly var point in metric.GetMetricPoints())
                {
                    foreach (var tag in point.Tags)
                    {
                        keys.Add(tag.Key);
                    }

                    if (metric.MetricType == MetricType.Histogram)
                    {
                        var bounds = new List<double>();
                        foreach (var bucket in point.GetHistogramBuckets())
                        {
                            if (!double.IsPositiveInfinity(bucket.ExplicitBound))
                            {
                                bounds.Add(bucket.ExplicitBound);
                            }
                        }

                        boundaries = [.. bounds];
                    }
                }

                Metrics[metric.Name] = new Exported(boundaries, [.. keys]);
            }

            return ExportResult.Success;
        }
    }
}
