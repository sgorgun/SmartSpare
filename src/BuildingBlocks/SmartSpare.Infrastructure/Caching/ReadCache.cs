using System.Diagnostics.Metrics;
using Microsoft.Extensions.Caching.Hybrid;

namespace SmartSpare.Infrastructure.Caching;

/// <summary>
/// The read cache of every service (ADR 0036): <see cref="HybridCache"/> with an in-memory L1 and, when a Redis connection
/// string is configured, Redis as L2. Only reads whose staleness is harmless or bounded go through it; stock, reservations
/// and anything a command decides on never do (DATABASE_DESIGN 1.2, NFR03). Every entry names its cache (a low-cardinality
/// label for the metrics), its key, its expiration and its tags; the owner of the data removes the tags on every write,
/// and a consumer removes them when an integration event changes a copy the entry was read from.
/// </summary>
public sealed class ReadCache(HybridCache cache)
{
    /// <summary>The meter of the cache metrics (exported by ServiceDefaults).</summary>
    public const string MeterName = "SmartSpare.Caching";

    private static readonly Meter Meter = new(MeterName);

    /// <summary><c>smartspare.cache.requests</c>: reads through the cache, labelled <c>cache</c> and <c>result</c> (hit or miss).</summary>
    private static readonly Counter<long> Requests = Meter.CreateCounter<long>(
        "smartspare.cache.requests", "{request}", "Reads through the read cache, by cache and result (hit or miss).");

    /// <summary><c>smartspare.cache.invalidations</c>: tag removals, labelled <c>tag</c>.</summary>
    private static readonly Counter<long> Invalidations = Meter.CreateCounter<long>(
        "smartspare.cache.invalidations", "{invalidation}", "Tags removed from the read cache because their data changed.");

    /// <summary>
    /// Returns the cached value of <paramref name="key"/>, or runs <paramref name="load"/> once (concurrent callers of the
    /// same key wait for it) and keeps its result for <paramref name="expiration"/>.
    /// </summary>
    public async ValueTask<T> GetOrCreateAsync<T>(
        string name, string key, Func<CancellationToken, ValueTask<T>> load, TimeSpan expiration, IReadOnlyCollection<string> tags,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        ArgumentException.ThrowIfNullOrEmpty(key);
        ArgumentNullException.ThrowIfNull(load);
        var loaded = false;

        // HybridCache may run the factory on a work item that does not flow the caller's ExecutionContext, so the
        // request's user (HttpContext, the session context of the database transaction) would be missing there. The
        // load runs in the caller's context instead; callers of the same key that wait for it get its result.
        var caller = ExecutionContext.Capture();
        var value = await cache.GetOrCreateAsync(
                key,
                load,
                async (factory, ct) =>
                {
                    loaded = true;
                    if (caller is null)
                    {
                        return await factory(ct).ConfigureAwait(false);
                    }

                    ValueTask<T> pending = default;
                    ExecutionContext.Run(caller, _ => pending = factory(ct), null);
                    return await pending.ConfigureAwait(false);
                },
                new HybridCacheEntryOptions { Expiration = expiration, LocalCacheExpiration = expiration },
                tags,
                cancellationToken)
            .ConfigureAwait(false);
        Record(name, hit: !loaded);
        return value;
    }

    /// <summary>Removes every entry carrying <paramref name="tag"/>, in L1 and L2 (when configured).</summary>
    public async ValueTask InvalidateAsync(string tag, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrEmpty(tag);
        await cache.RemoveByTagAsync(tag, cancellationToken).ConfigureAwait(false);
        Invalidations.Add(1, new KeyValuePair<string, object?>("tag", tag));
    }

    /// <summary>Records a hit or miss of a cache kept outside HybridCache (the BFF's role → permissions map).</summary>
    public static void Record(string name, bool hit) =>
        Requests.Add(1, new KeyValuePair<string, object?>("cache", name), new KeyValuePair<string, object?>("result", hit ? "hit" : "miss"));
}

/// <summary>
/// The Platform's seeded reference data (<c>ref.*</c>: units of measure, part categories, machine types, operating
/// conditions): no API writes it, only migrations and the demo refresh, so it is cached for an hour (ADR 0036).
/// </summary>
public static class ReferenceDataCache
{
    /// <summary>The cache label of the metrics.</summary>
    public const string Name = "reference";

    /// <summary>The tag of every reference list, for a host that must drop them (none today: only migrations write them).</summary>
    public const string Tag = "reference";

    /// <summary>One hour: reference data changes only with a migration, which deploys a new revision with an empty L1.</summary>
    public static readonly TimeSpan Expiration = TimeSpan.FromHours(1);

    /// <summary>Reads <paramref name="list"/> through the cache.</summary>
    public static ValueTask<List<T>> GetAsync<T>(this ReadCache cache, string list, Func<CancellationToken, Task<List<T>>> load, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(cache);
        ArgumentNullException.ThrowIfNull(load);
        return cache.GetOrCreateAsync(Name, $"reference:{list}", ct => new ValueTask<List<T>>(load(ct)), Expiration, [Tag], cancellationToken);
    }
}
