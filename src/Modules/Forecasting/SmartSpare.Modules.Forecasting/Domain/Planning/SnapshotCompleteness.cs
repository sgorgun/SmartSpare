using System.Globalization;

namespace SmartSpare.Modules.Forecasting.Domain.Planning;

/// <summary>Which module's answer a planning snapshot waits for.</summary>
internal enum SnapshotSource
{
    /// <summary>Inventory's <c>StockPositionsCaptured</c> (8g1a2).</summary>
    Stock,

    /// <summary>Fleet's <c>MaintenanceDemandCaptured</c> (8g1b).</summary>
    Maintenance,
}

/// <summary>The state of a planning snapshot.</summary>
internal enum SnapshotStatus
{
    /// <summary>Some hubs have not answered yet, and the timeout has not passed.</summary>
    Awaiting,

    /// <summary>Every expected hub answered every required source.</summary>
    Complete,

    /// <summary>The timeout passed with answers missing; they are named.</summary>
    TimedOut,
}

/// <summary>An expected answer that has not arrived: the hub and the source.</summary>
internal sealed record MissingAnswer(short WarehouseId, SnapshotSource Source);

/// <summary>Where a snapshot stands, with the answers still missing (empty when complete).</summary>
internal sealed record SnapshotProgress(SnapshotStatus Status, IReadOnlyList<MissingAnswer> Missing);

/// <summary>
/// When a planning snapshot is complete (STAGE_8_PLAN 2.2, PR 8g1a2): every hub that was active when it was requested has
/// answered every required source. A snapshot whose answers have not all arrived within <see cref="Timeout"/> fails, with
/// the missing hubs named. An answer from a hub that was not expected (activated after the request) neither completes nor
/// blocks it.
/// </summary>
internal static class SnapshotCompleteness
{
    /// <summary>How long a snapshot waits for its answers (2.2: 10 minutes).</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromMinutes(10);

    public static SnapshotProgress Evaluate(
        IReadOnlyCollection<short> expectedHubs,
        IReadOnlyCollection<SnapshotSource> requiredSources,
        IReadOnlyCollection<(short WarehouseId, SnapshotSource Source)> answered,
        DateTimeOffset requestedAt,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(expectedHubs);
        ArgumentNullException.ThrowIfNull(requiredSources);
        ArgumentNullException.ThrowIfNull(answered);
        var received = answered.ToHashSet();
        var missing = expectedHubs.Distinct().Order()
            .SelectMany(hub => requiredSources.Distinct().Order().Select(source => new MissingAnswer(hub, source)))
            .Where(m => !received.Contains((m.WarehouseId, m.Source)))
            .ToList();

        if (missing.Count == 0)
        {
            return new SnapshotProgress(SnapshotStatus.Complete, []);
        }

        return new SnapshotProgress(now - requestedAt >= Timeout ? SnapshotStatus.TimedOut : SnapshotStatus.Awaiting, missing);
    }

    /// <summary>The missing answers as the run's error says them, e.g. "KLP (stock), PNV (stock)"; unknown hubs by id.</summary>
    public static string Describe(IEnumerable<MissingAnswer> missing, IReadOnlyDictionary<short, string> hubCodes)
    {
        ArgumentNullException.ThrowIfNull(missing);
        ArgumentNullException.ThrowIfNull(hubCodes);
        return string.Join(", ", missing.Select(m =>
            string.Create(CultureInfo.InvariantCulture,
            $"{(hubCodes.TryGetValue(m.WarehouseId, out var code) ? code : string.Create(CultureInfo.InvariantCulture, $"hub {m.WarehouseId}"))} ({m.Source.ToString().ToLowerInvariant()})")));
    }
}
