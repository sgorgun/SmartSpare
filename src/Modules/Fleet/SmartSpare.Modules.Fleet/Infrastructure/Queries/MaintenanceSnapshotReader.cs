using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartSpare.Modules.Fleet.Domain.Maintenance;
using SmartSpare.Modules.Fleet.Features.Planning;
using SmartSpare.Modules.Fleet.Infrastructure.Persistence;

namespace SmartSpare.Modules.Fleet.Infrastructure.Queries;

/// <summary>
/// Reads what the maintenance answer to a planning snapshot needs, as of the snapshot's moment (STAGE_8_PLAN 2.3, PR 8g1b1): the
/// active hubs, every active plan on the machines in service with the readings, orders and completions from before that moment,
/// the plans' kits, the unheld kits of the service orders open then, and the planned orders completed in the 52 weeks before
/// it per brand × machine type. Nothing is calculated in SQL.
/// </summary>
internal sealed class MaintenanceSnapshotReader(FleetDbContext db)
{
    private const string PlansSql =
        """
        SELECT m.id AS machine_id, m.home_warehouse_id AS warehouse_id, m.model_id, mm.brand_id, mm.machine_type_id,
               mp.id AS maintenance_plan_id, mp.interval_hours, mp.interval_months, oc.interval_factor, m.commissioned_on,
               served.last_served, served.open_threshold, served.last_completed_on
        FROM fleet.machine m
        JOIN fleet.machine_model mm ON mm.id = m.model_id
        JOIN ref.operating_condition oc ON oc.id = m.operating_condition_id
        JOIN fleet.maintenance_plan mp ON mp.model_id = m.model_id AND mp.is_active
        LEFT JOIN LATERAL (
            SELECT max(so.due_engine_hours) FILTER (WHERE NOT (so.status = 'cancelled' AND so.updated_at <= @as_of)) AS last_served,
                   max(so.due_engine_hours) FILTER (WHERE NOT (so.status = 'completed' AND so.completed_at <= @as_of)
                                                      AND NOT (so.status = 'cancelled' AND so.updated_at <= @as_of)) AS open_threshold,
                   max((so.completed_at AT TIME ZONE 'UTC')::date) FILTER (WHERE so.status = 'completed' AND so.completed_at <= @as_of) AS last_completed_on
            FROM fleet.service_order so
            WHERE so.machine_id = m.id AND so.maintenance_plan_id = mp.id AND so.created_at <= @as_of
        ) served ON true
        WHERE m.status <> 'decommissioned' AND m.created_at <= @as_of
        ORDER BY m.id, mp.id
        """;

    private const string ReadingsSql =
        """
        SELECT r.machine_id, r.read_at, r.reading_hours
        FROM fleet.engine_hours_reading r
        JOIN fleet.machine m ON m.id = r.machine_id
        WHERE m.status <> 'decommissioned' AND r.read_at <= @as_of
        ORDER BY r.machine_id, r.read_at
        """;

    private const string OpenOrdersSql =
        """
        SELECT so.warehouse_id, so.machine_id, m.model_id, l.part_id,
               CASE WHEN so.status IN ('draft', 'parts_reserved', 'in_progress')
                    THEN greatest(least(l.qty_required, k.quantity) - l.qty_reserved, 0)
                    ELSE least(l.qty_required, k.quantity) END AS quantity
        FROM fleet.service_order so
        JOIN fleet.machine m ON m.id = so.machine_id
        JOIN fleet.service_order_line l ON l.service_order_id = so.id
        JOIN fleet.maintenance_plan_part k ON k.maintenance_plan_id = so.maintenance_plan_id AND k.part_id = l.part_id
        WHERE so.created_at <= @as_of
          AND NOT (so.status = 'completed' AND so.completed_at <= @as_of)
          AND NOT (so.status = 'cancelled' AND so.updated_at <= @as_of)
        ORDER BY so.warehouse_id, so.id, l.part_id
        """;

    private const string CompletedSql =
        """
        SELECT mm.brand_id, mm.machine_type_id, count(*)::int AS completed
        FROM fleet.service_order so
        JOIN fleet.machine m ON m.id = so.machine_id
        JOIN fleet.machine_model mm ON mm.id = m.model_id
        WHERE so.maintenance_plan_id IS NOT NULL AND so.status = 'completed'
          AND so.completed_at > @from AND so.completed_at <= @as_of
        GROUP BY mm.brand_id, mm.machine_type_id
        """;

    public async Task<MaintenanceSnapshotData> LoadAsync(DateTimeOffset asOf, CancellationToken cancellationToken)
    {
        var hubs = await db.Set<WarehouseSnapshot>().AsNoTracking().Where(w => !w.IsArchived).OrderBy(w => w.WarehouseId)
            .Select(w => w.WarehouseId).ToListAsync(cancellationToken).ConfigureAwait(false);
        var plans = await db.Database.SqlQueryRaw<PlanRow>(PlansSql, AsOf(asOf)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var readings = (await db.Database.SqlQueryRaw<ReadingRow>(ReadingsSql, AsOf(asOf)).ToListAsync(cancellationToken).ConfigureAwait(false))
            .GroupBy(r => r.MachineId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<ReadingPoint>)[.. g.Select(r => new ReadingPoint(r.ReadAt, r.ReadingHours))]);
        var kits = (await db.Database.SqlQueryRaw<KitRow>("SELECT maintenance_plan_id, part_id, quantity FROM fleet.maintenance_plan_part ORDER BY maintenance_plan_id, part_id")
                .ToListAsync(cancellationToken).ConfigureAwait(false))
            .GroupBy(k => k.MaintenancePlanId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<KitPart>)[.. g.Select(k => new KitPart(k.PartId, k.Quantity))]);
        var open = await db.Database.SqlQueryRaw<OpenOrderKitLine>(OpenOrdersSql, AsOf(asOf)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var completed = (await db.Database.SqlQueryRaw<CompletedRow>(
                    CompletedSql, [.. AsOf(asOf), new NpgsqlParameter<DateTimeOffset>("from", asOf - AttachRate.Window)])
                .ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToDictionary(c => (c.BrandId, c.MachineTypeId), c => c.Completed);

        return new MaintenanceSnapshotData(
            hubs,
            [
                .. plans.Select(p =>
                {
                    var history = readings.GetValueOrDefault(p.MachineId, []);
                    return new PlannedMachine(p.MachineId, p.WarehouseId, p.ModelId, p.BrandId, p.MachineTypeId, p.MaintenancePlanId, new MaintenanceDueInput(
                        p.IntervalHours, p.IntervalMonths, p.IntervalFactor, history.Count > 0 ? history[^1].Hours : 0,
                        history.Count > 0 ? history[0].Hours : null, p.LastServed, p.OpenThreshold, p.LastCompletedOn, p.CommissionedOn, history));
                }),
            ],
            kits,
            open,
            completed);
    }

    private static NpgsqlParameter[] AsOf(DateTimeOffset asOf) => [new NpgsqlParameter<DateTimeOffset>("as_of", asOf.ToUniversalTime())];

    internal sealed record PlanRow(
        long MachineId,
        short WarehouseId,
        int ModelId,
        short BrandId,
        short MachineTypeId,
        int MaintenancePlanId,
        int IntervalHours,
        short? IntervalMonths,
        decimal IntervalFactor,
        DateOnly? CommissionedOn,
        decimal? LastServed,
        decimal? OpenThreshold,
        DateOnly? LastCompletedOn);

    internal sealed record ReadingRow(long MachineId, DateTimeOffset ReadAt, decimal ReadingHours);

    internal sealed record KitRow(int MaintenancePlanId, long PartId, decimal Quantity);

    internal sealed record CompletedRow(short BrandId, short MachineTypeId, int Completed);
}
