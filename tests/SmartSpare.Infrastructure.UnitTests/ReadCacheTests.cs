using System.Diagnostics.Metrics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartSpare.Infrastructure.Caching;

namespace SmartSpare.Infrastructure.UnitTests;

/// <summary>The read cache (ADR 0036): hits, misses, tag invalidation, expiration and its metrics.</summary>
public sealed class ReadCacheTests : IDisposable
{
    private readonly ServiceProvider _services = new ServiceCollection()
        .AddReadCache(new ConfigurationBuilder().Build())
        .BuildServiceProvider();

    private readonly string _name = "test." + Guid.NewGuid().ToString("N")[..8];

    private ReadCache Cache => _services.GetRequiredService<ReadCache>();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public void Dispose() => _services.Dispose();

    [Fact]
    public async Task The_second_read_is_a_hit_and_does_not_load_again()
    {
        var loads = 0;
        using var metrics = new RequestRecorder(_name);

        var first = await ReadAsync("key", () => ++loads);
        var second = await ReadAsync("key", () => ++loads);

        (first, second, loads).ShouldBe((1, 1, 1));
        metrics.Results.ShouldBe(["miss", "hit"]);
    }

    [Fact]
    public async Task Removing_a_tag_makes_the_next_read_load_the_current_value()
    {
        var value = 1;
        (await ReadAsync("key", () => value, tag: "catalog:a")).ShouldBe(1);
        value = 2;
        (await ReadAsync("key", () => value, tag: "catalog:a")).ShouldBe(1, "a hit until the owner removes the tag");

        await Cache.InvalidateAsync("catalog:a", Ct);

        (await ReadAsync("key", () => value, tag: "catalog:a")).ShouldBe(2, "no stale value after the write's invalidation");
    }

    [Fact]
    public async Task Removing_another_tag_leaves_the_entry_cached()
    {
        var value = 1;
        await ReadAsync("key", () => value, tag: "catalog:a");
        value = 2;

        await Cache.InvalidateAsync("catalog:b", Ct);

        (await ReadAsync("key", () => value, tag: "catalog:a")).ShouldBe(1);
    }

    [Fact]
    public async Task The_load_runs_in_the_callers_execution_context()
    {
        // The request's user reaches the database through AsyncLocal state (HttpContext, the session context): a load
        // without it fails the database's permission check (the KPI figures, SS301).
        Caller.Value = "the request's user";

        var seen = await Cache.GetOrCreateAsync(_name, $"{_name}:context", _ => ValueTask.FromResult(Caller.Value), TimeSpan.FromMinutes(1), [], Ct);

        seen.ShouldBe("the request's user");
    }

    private static readonly AsyncLocal<string?> Caller = new();

    [Fact]
    public async Task A_list_of_an_internal_record_is_cached()
    {
        // The KPI figures are a List of an internal nested record: HybridCache keeps L1 entries serialised, so the type
        // must survive System.Text.Json, or every read would load again.
        var loads = 0;
        async ValueTask<List<Row>> Load(CancellationToken _)
        {
            loads++;
            await Task.Yield();
            return [new Row("KPI-03", 2.9m, DateTimeOffset.UnixEpoch, 140, null, 7)];
        }

        var first = await Cache.GetOrCreateAsync(_name, $"{_name}:rows", Load, TimeSpan.FromMinutes(1), [], Ct);
        var second = await Cache.GetOrCreateAsync(_name, $"{_name}:rows", Load, TimeSpan.FromMinutes(1), [], Ct);

        loads.ShouldBe(1);
        second.ShouldBe(first);
    }

    internal sealed record Row(string KpiCode, decimal? Value, DateTimeOffset? AsOf, long? SampleSize, string? Breakdown, long? SourceId);

    [Fact]
    public async Task The_wildcard_tag_removes_every_entry()
    {
        var value = 1;
        await ReadAsync("a", () => value, tag: "catalog:a");
        await ReadAsync("b", () => value, tag: "reference");
        value = 2;

        await Cache.InvalidateAsync("*", Ct);

        (await ReadAsync("a", () => value, tag: "catalog:a")).ShouldBe(2);
        (await ReadAsync("b", () => value, tag: "reference")).ShouldBe(2);
    }

    [Fact]
    public async Task An_entry_created_after_a_wildcard_removal_is_a_hit()
    {
        var loads = 0;
        await Cache.InvalidateAsync("*", Ct);

        await ReadAsync("after", () => ++loads);
        await ReadAsync("after", () => ++loads);

        loads.ShouldBe(1, "the measurement's misses and hits rely on it (CacheLatencyMeasurementTests)");
    }

    [Fact]
    public async Task With_a_clock_that_stands_still_a_removal_also_covers_entries_created_at_that_instant()
    {
        // HybridCache takes its clock from DI and compares an entry's creation time with the removal's: with a frozen
        // FakeTimeProvider (the default test host) nothing created after a removal ever hits. Production runs on the
        // system clock; a test that measures hits uses one too (CacheLatencyMeasurementTests).
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var services = new ServiceCollection().AddSingleton<TimeProvider>(clock)
            .AddReadCache(new ConfigurationBuilder().Build()).BuildServiceProvider();
        var cache = services.GetRequiredService<ReadCache>();
        var loads = 0;
        await cache.InvalidateAsync("*", Ct);
        await cache.GetOrCreateAsync("p", "p:k", _ => ValueTask.FromResult(++loads), TimeSpan.FromMinutes(1), ["t"], Ct);
        await cache.GetOrCreateAsync("p", "p:k", _ => ValueTask.FromResult(++loads), TimeSpan.FromMinutes(1), ["t"], Ct);
        loads.ShouldBe(2, "the entry has the removal's timestamp, so it counts as removed");

        clock.Advance(TimeSpan.FromMilliseconds(1));
        await cache.GetOrCreateAsync("p", "p:k", _ => ValueTask.FromResult(++loads), TimeSpan.FromMinutes(1), ["t"], Ct);
        await cache.GetOrCreateAsync("p", "p:k", _ => ValueTask.FromResult(++loads), TimeSpan.FromMinutes(1), ["t"], Ct);
        loads.ShouldBe(3, "once the clock moves on, the new entry is a hit");
    }

    [Fact]
    public async Task An_entry_expires_after_its_expiration()
    {
        var value = 1;
        var expiration = TimeSpan.FromMilliseconds(150);
        await ReadAsync("key", () => value, expiration: expiration);
        value = 2;

        await Task.Delay(TimeSpan.FromMilliseconds(400), Ct);

        (await ReadAsync("key", () => value, expiration: expiration)).ShouldBe(2, "an expired entry is loaded again");
    }

    [Fact]
    public async Task Concurrent_misses_of_one_key_load_once()
    {
        var loads = 0;
        var gate = new TaskCompletionSource();
        var readers = Enumerable.Range(0, 8).Select(_ => Cache.GetOrCreateAsync(_name, "key", async ct =>
        {
            Interlocked.Increment(ref loads);
            await gate.Task.WaitAsync(ct).ConfigureAwait(false);
            return 42;
        }, TimeSpan.FromMinutes(1), [], Ct).AsTask()).ToList();

        gate.SetResult();
        var values = await Task.WhenAll(readers);

        values.ShouldAllBe(v => v == 42);
        loads.ShouldBe(1, "HybridCache's stampede protection: one load for all waiting callers");
    }

    [Fact]
    public void Registration_is_idempotent_and_uses_no_L2_without_a_redis_connection_string()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder().Build();

        services.AddReadCache(configuration).AddReadCache(configuration);

        services.Count(d => d.ServiceType == typeof(ReadCache)).ShouldBe(1);
        services.ShouldNotContain(d => d.ServiceType == typeof(Microsoft.Extensions.Caching.Distributed.IDistributedCache));
    }

    [Fact]
    public void A_redis_connection_string_turns_on_the_L2()
    {
        var services = new ServiceCollection();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:redis"] = "localhost:6379" })
            .Build();

        services.AddReadCache(configuration);

        services.ShouldContain(d => d.ServiceType == typeof(Microsoft.Extensions.Caching.Distributed.IDistributedCache));
    }

    private async Task<int> ReadAsync(string key, Func<int> load, string tag = "t", TimeSpan? expiration = null) =>
        await Cache.GetOrCreateAsync(_name, $"{_name}:{key}", _ => ValueTask.FromResult(load()), expiration ?? TimeSpan.FromMinutes(1), [tag], Ct);

    /// <summary>Collects the <c>result</c> label of <c>smartspare.cache.requests</c> for one cache name.</summary>
    private sealed class RequestRecorder : IDisposable
    {
        private readonly MeterListener _listener = new();
        private readonly List<string> _results = [];

        public RequestRecorder(string name)
        {
            _listener.InstrumentPublished = (instrument, listener) =>
            {
                if (instrument.Meter.Name == ReadCache.MeterName && instrument.Name == "smartspare.cache.requests")
                {
                    listener.EnableMeasurementEvents(instrument);
                }
            };
            _listener.SetMeasurementEventCallback<long>((_, _, tags, _) =>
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

                if (cache == name && result is not null)
                {
                    lock (_results)
                    {
                        _results.Add(result);
                    }
                }
            });
            _listener.Start();
        }

        public IReadOnlyList<string> Results
        {
            get
            {
                lock (_results)
                {
                    return [.. _results];
                }
            }
        }

        public void Dispose() => _listener.Dispose();
    }
}
