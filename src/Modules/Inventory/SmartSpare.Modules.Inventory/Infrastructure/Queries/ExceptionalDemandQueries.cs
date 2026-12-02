using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts.Inventory;
using Npgsql;
using NpgsqlTypes;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Modules.Inventory.Infrastructure.Persistence;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Inventory.Infrastructure.Queries;

/// <summary>The candidates for exceptional demand (US08, #104), optionally at one hub, highest z-score first.</summary>
internal sealed record ListExceptionalDemandCandidatesQuery(short? WarehouseId, int Limit) : IQuery<IReadOnlyList<ExceptionalDemandCandidate>>;

/// <summary>The demand lines flagged as exceptional, newest flag first.</summary>
internal sealed record ListExceptionalDemandFlagsQuery(short? WarehouseId, int Limit) : IQuery<IReadOnlyList<ExceptionalDemandFlag>>;

/// <summary>
/// Reads the exceptional-demand lists (US08, #104): the candidates from <c>inventory.find_exceptional_demand_candidates</c>
/// (mean + 3σ of the part's demand lines over 24 months, at least 8 lines) and the flags of <c>inventory.demand_exception</c>,
/// each with the hub and the part.
/// </summary>
internal sealed class ExceptionalDemandQueryHandler(InventoryDbContext db)
    : IQueryHandler<ListExceptionalDemandCandidatesQuery, IReadOnlyList<ExceptionalDemandCandidate>>,
      IQueryHandler<ListExceptionalDemandFlagsQuery, IReadOnlyList<ExceptionalDemandFlag>>
{
    public async Task<Result<IReadOnlyList<ExceptionalDemandCandidate>>> Handle(ListExceptionalDemandCandidatesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var rows = await db.Database.SqlQueryRaw<ExceptionalDemandCandidate>(
                """
                SELECT c.movement_id, c.occurred_at, c.warehouse_id, w.code AS warehouse_code, c.part_id, p.oem_part_number, p.description,
                       m.movement_type_code AS movement_type, c.quantity, c.mean_qty AS mean_quantity, c.stddev_qty AS std_dev_quantity, c.z_score
                FROM inventory.find_exceptional_demand_candidates() c
                JOIN inventory.stock_movement m ON m.id = c.movement_id AND m.occurred_at = c.occurred_at
                JOIN inventory.warehouse w ON w.id = c.warehouse_id
                JOIN catalog.part p ON p.id = c.part_id
                WHERE @warehouse::smallint IS NULL OR c.warehouse_id = @warehouse
                ORDER BY c.z_score DESC, c.movement_id
                LIMIT @limit
                """, Parameters(query.WarehouseId, query.Limit))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows;
    }

    public async Task<Result<IReadOnlyList<ExceptionalDemandFlag>>> Handle(ListExceptionalDemandFlagsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var rows = await db.Database.SqlQueryRaw<ExceptionalDemandFlag>(
                """
                SELECT e.movement_id, e.movement_occurred_at AS occurred_at, w.code AS warehouse_code, m.part_id, p.oem_part_number, p.description,
                       m.quantity, e.reason, e.detection_method, e.flagged_at
                FROM inventory.demand_exception e
                JOIN inventory.stock_movement m ON m.id = e.movement_id AND m.occurred_at = e.movement_occurred_at
                JOIN inventory.warehouse w ON w.id = m.warehouse_id
                JOIN catalog.part p ON p.id = m.part_id
                WHERE @warehouse::smallint IS NULL OR m.warehouse_id = @warehouse
                ORDER BY e.flagged_at DESC, e.movement_id
                LIMIT @limit
                """, Parameters(query.WarehouseId, query.Limit))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows;
    }

    private static object[] Parameters(short? warehouseId, int limit) =>
    [
        new NpgsqlParameter("warehouse", NpgsqlDbType.Smallint) { Value = warehouseId is { } id ? id : DBNull.Value },
        new NpgsqlParameter<int>("limit", limit),
    ];
}
