using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Queries;

/// <summary>
/// The state of the copies a training or a run read, for its structured input record (STAGE_8_PLAN 15.8): the demand keys'
/// revision and when the newest demand week was applied.
/// </summary>
internal sealed record CopyRevisions(long DemandKeyRevision, DateTimeOffset? DemandWeeksAppliedAt);

/// <summary>Reads what Forecasting's own copies know (ADR 0034 decision 1): the run's input check and the input records.</summary>
internal static class CopyState
{
    public static async Task<CopyRevisions> RevisionsAsync(ForecastingDbContext db, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var key = await db.Set<DemandKeyRevision>().AsNoTracking().Select(r => r.Revision).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var weeks = await db.Set<DemandWeekRevision>().AsNoTracking().MaxAsync(r => (DateTimeOffset?)r.AppliedAt, cancellationToken).ConfigureAwait(false);
        return new CopyRevisions(key, weeks);
    }

    /// <summary>The hubs in the warehouse copy.</summary>
    public static async Task<HashSet<short>> HubsAsync(ForecastingDbContext db, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var hubs = await db.Database.SqlQueryRaw<short>("SELECT warehouse_id AS \"Value\" FROM forecast.warehouse_copy").ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. hubs];
    }

    /// <summary>Which of <paramref name="partIds"/> the part copy holds.</summary>
    public static async Task<HashSet<long>> PartsAsync(ForecastingDbContext db, IReadOnlyCollection<long> partIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(partIds);
        var parts = await db.Database.SqlQueryRaw<long>(
                "SELECT part_id AS \"Value\" FROM forecast.part_snapshot WHERE part_id = ANY (@ids)",
                new NpgsqlParameter<long[]>("ids", [.. partIds]))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. parts];
    }
}
