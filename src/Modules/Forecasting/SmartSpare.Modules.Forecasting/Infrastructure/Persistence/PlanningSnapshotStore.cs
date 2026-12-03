using Microsoft.EntityFrameworkCore;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Contracts;
using SmartSpare.Modules.Forecasting.Domain.Planning;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

/// <summary>
/// Asks for planning snapshots and follows them to the end (STAGE_8_PLAN 2.2, PR 8g1a2). A request stores the snapshot with
/// the hubs active in the warehouse copy and writes <see cref="PlanningSnapshotRequested"/> in the same transaction; the
/// answers are applied by the consumers; <see cref="RefreshAsync"/> decides with <see cref="SnapshotCompleteness"/> whether
/// the snapshot is complete or timed out and records it. The forecast run of 8g2 waits on it with <see cref="WaitAsync"/>.
/// </summary>
internal sealed class PlanningSnapshotStore(ForecastingDbContext db, IUnitOfWork<ForecastingDbContext> unitOfWork, TimeProvider time)
{
    /// <summary>The sources a forecast run's snapshot waits for: Inventory's stock and Fleet's maintenance projection (8g1b1).</summary>
    public static readonly IReadOnlyList<SnapshotSource> RequiredSources = [SnapshotSource.Stock, SnapshotSource.Maintenance];

    /// <summary>How often <see cref="WaitAsync"/> looks for new answers.</summary>
    public static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(2);

    public async Task<long> RequestAsync(DateTimeOffset asOf, short horizonWeeks, bool isBacktest, CancellationToken cancellationToken)
    {
        var hubs = await db.Set<WarehouseCopy>().AsNoTracking().Where(w => !w.IsArchived).OrderBy(w => w.WarehouseId)
            .Select(w => w.WarehouseId).ToArrayAsync(cancellationToken).ConfigureAwait(false);

        // The id first, so the request event carries it and both are written in one SaveChanges.
        var id = await db.Database
            .SqlQueryRaw<long>("SELECT nextval(pg_get_serial_sequence('forecast.planning_snapshot', 'id')) AS \"Value\"")
            .SingleAsync(cancellationToken).ConfigureAwait(false);
        db.Add(new PlanningSnapshot
        {
            Id = id,
            AsOf = asOf,
            HorizonWeeks = horizonWeeks,
            IsBacktest = isBacktest,
            ExpectedHubs = hubs,
            Status = PlanningSnapshotStatuses.Awaiting,
            RequestedAt = time.GetUtcNow(),
        });
        unitOfWork.AddIntegrationEvent(new PlanningSnapshotRequested(id, asOf, horizonWeeks, isBacktest));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return id;
    }

    /// <summary>Where the snapshot stands now; a complete or timed-out snapshot is recorded as such (once).</summary>
    public async Task<SnapshotProgress> RefreshAsync(long snapshotId, CancellationToken cancellationToken)
    {
        var snapshot = await db.Set<PlanningSnapshot>().SingleAsync(s => s.Id == snapshotId, cancellationToken).ConfigureAwait(false);
        var answered = (await db.Set<SnapshotAnswer>().AsNoTracking().Where(a => a.SnapshotId == snapshotId)
                .Select(a => new { a.WarehouseId, a.Source }).ToListAsync(cancellationToken).ConfigureAwait(false))
            .Select(a => (a.WarehouseId, SourceOf(a.Source))).ToList();
        var now = time.GetUtcNow();
        var required = snapshot.IsBacktest ? [SnapshotSource.Maintenance] : RequiredSources;
        var progress = SnapshotCompleteness.Evaluate(snapshot.ExpectedHubs, required, answered, snapshot.RequestedAt, now);

        if (snapshot.Status == PlanningSnapshotStatuses.Awaiting && progress.Status != SnapshotStatus.Awaiting)
        {
            snapshot.Status = progress.Status == SnapshotStatus.Complete ? PlanningSnapshotStatuses.Complete : PlanningSnapshotStatuses.TimedOut;
            snapshot.FinishedAt = now;
            if (progress.Status == SnapshotStatus.TimedOut)
            {
                var codes = await db.Set<WarehouseCopy>().AsNoTracking().ToDictionaryAsync(w => w.WarehouseId, w => w.Code, cancellationToken)
                    .ConfigureAwait(false);
                snapshot.Missing = SnapshotCompleteness.Describe(progress.Missing, codes);
            }

            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return progress;
    }

    /// <summary>Waits until the snapshot is complete or timed out, looking every <see cref="PollInterval"/>.</summary>
    public async Task<SnapshotProgress> WaitAsync(long snapshotId, CancellationToken cancellationToken)
    {
        while (true)
        {
            var progress = await RefreshAsync(snapshotId, cancellationToken).ConfigureAwait(false);
            if (progress.Status != SnapshotStatus.Awaiting)
            {
                return progress;
            }

            await Task.Delay(PollInterval, time, cancellationToken).ConfigureAwait(false);
        }
    }

    private static SnapshotSource SourceOf(string source) =>
        source == PlanningSnapshotStatuses.Maintenance ? SnapshotSource.Maintenance : SnapshotSource.Stock;
}
