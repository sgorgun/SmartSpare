using Microsoft.EntityFrameworkCore;
using SmartSpare.Modules.Fleet.Contracts;
using SmartSpare.Modules.Fleet.Infrastructure.Persistence;

namespace SmartSpare.Modules.Fleet.Infrastructure.Queries;

/// <summary>
/// Every completed service order line with a planned-kit share (<c>qty_planned</c> &gt; 0), in line order, for
/// <c>fleet.planned-kit-publish</c> (ADR 0034 amendment, STAGE_8_PLAN 14.3).
/// </summary>
internal static class PlannedKitShareRows
{
    public static async Task<IReadOnlyList<PlannedKitShareLine>> AllAsync(FleetDbContext db, CancellationToken cancellationToken)
    {
        var rows = await db.Database.SqlQueryRaw<Row>(
                """
                SELECT l.id AS line_id, l.qty_planned
                FROM fleet.service_order_line l
                JOIN fleet.service_order o ON o.id = l.service_order_id
                WHERE o.status = 'completed' AND l.qty_planned > 0
                ORDER BY l.id
                """)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(r => new PlannedKitShareLine(r.LineId, r.QtyPlanned))];
    }

    internal sealed record Row(long LineId, decimal QtyPlanned);
}
