using SmartSpare.Infrastructure.Jobs;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Inventory.Contracts;
using SmartSpare.Modules.Inventory.Infrastructure.Persistence;

namespace SmartSpare.Modules.Inventory.Features.Demand;

/// <summary>
/// Publishes the demand weeks that changed (PR 8c1, ADR 0034 decision 1): claims dirty hub x weeks in batches of
/// <see cref="BatchSize"/>, reads each week's full state and writes one <see cref="DemandWeekChanged"/> per week to the
/// outbox, in the claim's transaction, so a failed batch stays dirty. The migration marks every week that already has
/// demand, so the first run is the initial fill of Forecasting's copy. After the weeks, the catalogue's demand keys are
/// published as one <see cref="PartDemandKeysChanged"/> if an analogue link changed since the last run (PR 8c2a; the
/// migration marks them, so the first run fills <c>forecast.demand_key_copy</c> too). Every 15 minutes from Quartz in the single host;
/// <c>--job inventory.demand-publish</c> in the services topology (a Container Apps cron job from stage 10, #85).
/// </summary>
internal sealed class DemandWeekPublishJob(DemandWeekStore store, EfUnitOfWork<InventoryDbContext> unitOfWork) : IJob
{
    public const string JobName = "inventory.demand-publish";

    /// <summary>Weeks per transaction: 728 weeks of a two-year backfill go in 15 transactions.</summary>
    public const int BatchSize = 50;

    public string Name => JobName;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        int published;
        do
        {
            published = await unitOfWork.ExecuteInTransactionAsync(PublishBatchAsync, _ => true, cancellationToken).ConfigureAwait(false);
        }
        while (published == BatchSize);

        await unitOfWork.ExecuteInTransactionAsync(PublishDemandKeysAsync, _ => true, cancellationToken).ConfigureAwait(false);
    }

    private async Task<bool> PublishDemandKeysAsync(CancellationToken cancellationToken)
    {
        var revision = await store.ClaimDemandKeysAsync(cancellationToken).ConfigureAwait(false);
        if (revision is null)
        {
            return false;
        }

        var keys = await store.DemandKeysAsync(cancellationToken).ConfigureAwait(false);
        unitOfWork.AddIntegrationEvent(DemandWeekEvents.Keys(revision.Value, keys));
        return true;
    }

    private async Task<int> PublishBatchAsync(CancellationToken cancellationToken)
    {
        var weeks = await store.ClaimAsync(BatchSize, cancellationToken).ConfigureAwait(false);
        foreach (var week in weeks)
        {
            var lines = await store.LinesAsync(week.WarehouseId, week.WeekStart, cancellationToken).ConfigureAwait(false);
            unitOfWork.AddIntegrationEvent(DemandWeekEvents.Event(week, lines));
        }

        return weeks.Count;
    }
}

/// <summary>A claimed week and its rows as the event Forecasting copies.</summary>
internal static class DemandWeekEvents
{
    public static DemandWeekChanged Event(ClaimedDemandWeek week, IReadOnlyList<DemandWeekRow> rows)
    {
        ArgumentNullException.ThrowIfNull(week);
        ArgumentNullException.ThrowIfNull(rows);
        return new DemandWeekChanged(
            week.WarehouseId,
            week.WeekStart,
            week.Revision,
            [.. rows.OrderBy(r => r.PartId).Select(r => new DemandWeekLine(r.PartId, r.SaleQty, r.RepairQty, r.PlannedKitQty))]);
    }

    /// <summary>The claimed revision and the non-trivial keys as the event Forecasting copies.</summary>
    public static PartDemandKeysChanged Keys(long revision, IReadOnlyList<PartDemandKeyRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        return new PartDemandKeysChanged(
            revision, [.. rows.OrderBy(r => r.PartId).Select(r => new PartDemandKey(r.PartId, r.CurrentPartId, r.GroupId, r.Factor))]);
    }
}
