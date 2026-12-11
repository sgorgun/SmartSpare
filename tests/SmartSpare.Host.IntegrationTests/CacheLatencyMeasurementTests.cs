using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.Host.IntegrationTests.Support;
using SmartSpare.Infrastructure.Caching;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// The before/after measurement of the cached reads (ADR 0036) on the demo data: for each endpoint, the median latency
/// of a miss (every cache entry removed before the request, as before the cache existed) and of a hit, through the whole
/// single host (authentication, policy, handler, serialisation). Written to <c>TestResults/cache-latency/cache-latency.md</c>,
/// which CI uploads with the integration test results; the run id is the evidence. It asserts only that every request
/// succeeds: timings on a shared runner are a measurement, not a gate.
/// </summary>
[Trait("Category", "Integration")]
[Collection(DemoDatabaseGroup.Name)]
public sealed class CacheLatencyMeasurementTests(DemoDatabaseFixture database) : IAsyncLifetime
{
    private const int Rounds = 15;

    private static readonly (string Name, string Path, string Cache)[] Endpoints =
    [
        ("KPI dashboard (mart.kpi_dashboard)", "/api/v1/reporting/kpis", "reporting.kpis"),
        ("Warehouse lookup (catalogue)", "/api/v1/inventory/warehouses/lookup", "catalog.lookup"),
        ("Brand lookup (catalogue)", "/api/v1/inventory/brands/lookup?search=C", "catalog.lookup"),
        ("Units of measure (reference data)", "/api/v1/inventory/units-of-measure", "reference"),
        ("Machine types (reference data)", "/api/v1/fleet/machine-types", "reference"),
    ];

    private static readonly TestUser Planner = TestUser.Create("cache.measure", [AppRoles.InventoryPlanner, AppRoles.Administrator]);

    private HostFactory _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync()
    {
        // The system clock, as in production: HybridCache takes its clock from DI, and with the test host's frozen clock an
        // entry created after a removal never hits (ReadCacheTests).
        _host = new HostFactory { ConnectionString = database.ApiConnectionString, WithSystemClock = true };
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task Cached_reads_are_measured_as_misses_and_hits()
    {
        _ = Listener;
        var hitsSeen = new List<string>();
        var cache = _host.Services.GetRequiredService<ReadCache>();
        var token = _host.Token(Planner.Principal());
        using var browser = _host.NewBrowser();
        var report = new StringBuilder()
            .AppendLine("### Read cache: latency of a miss and of a hit (ADR 0036)")
            .AppendLine()
            .AppendLine(CultureInfo.InvariantCulture, $"Single host on the demo data, {Rounds} requests each, median and 90th percentile in milliseconds, measured {DateTimeOffset.UtcNow:yyyy-MM-dd HH:mm} UTC.")
            .AppendLine()
            .AppendLine("| Endpoint | Miss median | Miss p90 | Hit median | Hit p90 | Median saved | Cache hits / misses counted |")
            .AppendLine("|---|---:|---:|---:|---:|---:|---|");

        foreach (var (name, path, cacheName) in Endpoints)
        {
            for (var i = 0; i < 3; i++)
            {
                await TimeAsync(browser, path, token);   // JIT, connection pool, plan cache
            }

            var counted = Counted(cacheName);
            var misses = new List<double>();
            for (var i = 0; i < Rounds; i++)
            {
                await cache.InvalidateAsync("*", Ct);   // HybridCache's wildcard: every entry, as without the cache
                misses.Add(await TimeAsync(browser, path, token));
            }

            var hits = new List<double>();
            for (var i = 0; i < Rounds; i++)
            {
                hits.Add(await TimeAsync(browser, path, token));
            }

            var (missMedian, hitMedian) = (Percentile(misses, 0.5), Percentile(hits, 0.5));
            var (hitCount, missCount) = Counted(cacheName);
            if (hitCount - counted.Hits >= Rounds)
            {
                hitsSeen.Add(name);
            }

            report.AppendLine(CultureInfo.InvariantCulture,
                $"| {name} | {missMedian:0.0} | {Percentile(misses, 0.9):0.0} | {hitMedian:0.0} | {Percentile(hits, 0.9):0.0} | {(missMedian <= 0 ? 0 : 100 * (missMedian - hitMedian) / missMedian):0} % | {hitCount - counted.Hits} / {missCount - counted.Misses} |");
        }

        var directory = Path.Combine(DemoDatabaseFixture.RepositoryRoot(), "TestResults", "cache-latency");
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(Path.Combine(directory, "cache-latency.md"), report.ToString(), Ct);
        TestContext.Current.SendDiagnosticMessage(report.ToString());
        hitsSeen.Count.ShouldBe(Endpoints.Length, "every second loop's request is a cache hit: " + report);
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Cache, string Result), long> Counts = new();

    /// <summary>The read cache's own hits and misses of one cache so far (the meter SmartSpare.Caching), to show the hits are hits.</summary>
    private static (long Hits, long Misses) Counted(string cache) =>
        (Counts.GetValueOrDefault((cache, "hit")), Counts.GetValueOrDefault((cache, "miss")));

    private static readonly MeterListener Listener = StartListener();

    private static MeterListener StartListener()
    {
        var listener = new MeterListener
        {
            InstrumentPublished = (instrument, l) =>
            {
                if (instrument.Meter.Name == ReadCache.MeterName && instrument.Name == "smartspare.cache.requests")
                {
                    l.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<long>((_, value, tags, _) =>
        {
            string? cache = null, result = null;
            foreach (var tag in tags)
            {
                if (tag.Key == "cache")
                {
                    cache = tag.Value as string;
                }
                else if (tag.Key == "result")
                {
                    result = tag.Value as string;
                }
            }

            if (cache is not null && result is not null)
            {
                Counts.AddOrUpdate((cache, result), value, (_, total) => total + value);
            }
        });
        listener.Start();
        return listener;
    }

    private static async Task<double> TimeAsync(Browser browser, string path, string token)
    {
        var started = Stopwatch.GetTimestamp();
        using var response = await browser.GetAsync(path, bearer: token);
        _ = await response.Content.ReadAsByteArrayAsync(Ct);
        var elapsed = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
        response.StatusCode.ShouldBe(HttpStatusCode.OK, $"{path}: {await response.Content.ReadAsStringAsync(Ct)}");
        return elapsed;
    }

    private static double Percentile(List<double> values, double p)
    {
        var sorted = values.Order().ToList();
        return sorted[(int)Math.Min(sorted.Count - 1, Math.Ceiling(p * sorted.Count) - 1)];
    }
}
