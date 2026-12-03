using Microsoft.EntityFrameworkCore;
using SmartSpare.Modules.Inventory.Features.Planning;
using SmartSpare.Modules.Inventory.Infrastructure.Persistence;

namespace SmartSpare.Modules.Inventory.Infrastructure.Queries;

/// <summary>
/// Reads what a planning snapshot needs from Inventory (STAGE_8_PLAN 2.2, PR 8g1a2): the active hubs, and every stocked part of
/// them with its available stock, what is on its way (transfers dispatched to the hub and open purchase receipts expected
/// there), the levels and the "set by planner" mark with the planner's name from the employee copy.
/// </summary>
internal sealed class StockSnapshotReader(InventoryDbContext db)
{
    private const string PositionsSql =
        """
        SELECT wp.warehouse_id, wp.part_id,
               coalesce(sb.on_hand_qty, 0) - coalesce(sb.reserved_qty, 0) AS available,
               coalesce(t.qty, 0) + coalesce(er.qty, 0) AS in_transit,
               wp.safety_stock_qty AS safety_stock, wp.max_stock_qty AS max_stock,
               wp.levels_set_by, wp.levels_set_at, e.display_name AS levels_set_by_name
        FROM inventory.warehouse_part wp
        JOIN inventory.warehouse w ON w.id = wp.warehouse_id AND NOT w.is_archived
        LEFT JOIN inventory.stock_balance sb ON sb.warehouse_id = wp.warehouse_id AND sb.part_id = wp.part_id
        LEFT JOIN (
            SELECT o.to_warehouse_id AS warehouse_id, l.part_id, sum(l.quantity) AS qty
            FROM inventory.transfer_order o
            JOIN inventory.transfer_order_line l ON l.transfer_order_id = o.id
            WHERE o.status = 'dispatched'
            GROUP BY o.to_warehouse_id, l.part_id
        ) t ON t.warehouse_id = wp.warehouse_id AND t.part_id = wp.part_id
        LEFT JOIN (
            SELECT warehouse_id, part_id, sum(open_qty) AS qty FROM inventory.expected_receipt GROUP BY warehouse_id, part_id
        ) er ON er.warehouse_id = wp.warehouse_id AND er.part_id = wp.part_id
        LEFT JOIN LATERAL (
            SELECT s.display_name FROM inventory.employee_snapshot s WHERE s.account_id = wp.levels_set_by ORDER BY s.employee_id LIMIT 1
        ) e ON true
        WHERE wp.is_stocked
        ORDER BY wp.warehouse_id, wp.part_id
        """;

    public async Task<IReadOnlyList<short>> ActiveHubsAsync(CancellationToken cancellationToken) =>
        await db.Set<Domain.Catalog.Warehouse>().AsNoTracking().Where(w => !w.IsArchived).OrderBy(w => w.Id).Select(w => w.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<IReadOnlyList<StockSnapshotRow>> PositionsAsync(CancellationToken cancellationToken) =>
        await db.Database.SqlQueryRaw<StockSnapshotRow>(PositionsSql).ToListAsync(cancellationToken).ConfigureAwait(false);
}
