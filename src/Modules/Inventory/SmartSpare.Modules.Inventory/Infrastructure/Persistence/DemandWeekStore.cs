using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence;

/// <summary>A hub x week claimed for publication, with the revision it is published under.</summary>
internal sealed record ClaimedDemandWeek(short WarehouseId, DateOnly WeekStart, long Revision);

/// <summary>One part's demand in a claimed week, as <c>inventory.demand_week_lines</c> returns it.</summary>
internal sealed record DemandWeekRow(long PartId, decimal SaleQty, decimal RepairQty, decimal PlannedKitQty);

/// <summary>One non-trivial demand key, as <c>inventory.demand_keys</c> returns it.</summary>
internal sealed record PartDemandKeyRow(long PartId, long CurrentPartId, long GroupId, decimal Factor);

/// <summary>
/// The SQL behind Forecasting's demand copy (PR 8c1, ADR 0034 decision 1 and its amendment): recording planned-kit shares,
/// claiming dirty hub x weeks and reading their state. Runs in the caller's transaction.
/// </summary>
internal sealed class DemandWeekStore(InventoryDbContext db)
{
    /// <summary><c>inventory.record_planned_kit</c>: the part of each completed line the plan's kit prescribes.</summary>
    public Task RecordPlannedKitAsync(IReadOnlyList<(long LineId, decimal PlannedQty)> lines, CancellationToken cancellationToken) =>
        lines.Count == 0
            ? Task.CompletedTask
            : db.Database.ExecuteSqlRawAsync(
                "SELECT inventory.record_planned_kit(@lines, @planned)",
                [
                    new NpgsqlParameter<long[]>("lines", [.. lines.Select(l => l.LineId)]),
                    new NpgsqlParameter<decimal[]>("planned", [.. lines.Select(l => l.PlannedQty)]),
                ],
                cancellationToken);

    /// <summary><c>inventory.claim_demand_weeks</c>: up to <paramref name="limit"/> dirty weeks, oldest first, with their next revision.</summary>
    public async Task<IReadOnlyList<ClaimedDemandWeek>> ClaimAsync(int limit, CancellationToken cancellationToken) =>
        await db.Database.SqlQueryRaw<ClaimedDemandWeek>(
                "SELECT warehouse_id, week_start, revision FROM inventory.claim_demand_weeks(@limit)",
                new NpgsqlParameter<int>("limit", limit))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    /// <summary><c>inventory.claim_demand_keys</c>: the next revision of the demand keys if they changed, otherwise null.</summary>
    public async Task<long?> ClaimDemandKeysAsync(CancellationToken cancellationToken) =>
        (await db.Database.SqlQueryRaw<long?>("SELECT inventory.claim_demand_keys() AS \"Value\"")
            .ToListAsync(cancellationToken).ConfigureAwait(false)).Single();

    /// <summary><c>inventory.demand_keys</c>: the non-trivial demand keys of the catalogue, in part order.</summary>
    public async Task<IReadOnlyList<PartDemandKeyRow>> DemandKeysAsync(CancellationToken cancellationToken) =>
        await db.Database.SqlQueryRaw<PartDemandKeyRow>("SELECT part_id, current_part_id, group_id, factor FROM inventory.demand_keys()")
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    /// <summary><c>inventory.claim_route_warehouses</c>: the warehouses whose routes changed, in id order.</summary>
    public async Task<IReadOnlyList<short>> ClaimRouteWarehousesAsync(CancellationToken cancellationToken) =>
        await db.Database.SqlQueryRaw<short>("SELECT warehouse_id AS \"Value\" FROM inventory.claim_route_warehouses()")
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    /// <summary><c>inventory.demand_week_lines</c>: the week's demand per part, in part order.</summary>
    public async Task<IReadOnlyList<DemandWeekRow>> LinesAsync(short warehouseId, DateOnly weekStart, CancellationToken cancellationToken) =>
        await db.Database.SqlQueryRaw<DemandWeekRow>(
                "SELECT part_id, sale_qty, repair_qty, planned_kit_qty FROM inventory.demand_week_lines(@warehouse, @week)",
                new NpgsqlParameter<short>("warehouse", warehouseId),
                new NpgsqlParameter<DateOnly>("week", weekStart))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
}
