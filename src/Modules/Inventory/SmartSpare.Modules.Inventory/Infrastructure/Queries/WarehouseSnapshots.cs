using Microsoft.EntityFrameworkCore;
using SmartSpare.Modules.Inventory.Contracts;
using SmartSpare.Modules.Inventory.Domain.Catalog;
using SmartSpare.Modules.Inventory.Infrastructure.Persistence;

namespace SmartSpare.Modules.Inventory.Infrastructure.Queries;

/// <summary>
/// Reads warehouses as the <see cref="WarehouseSnapshot"/>s of <see cref="WarehouseCatalogChanged"/> with their active routes
/// (PR 8c2b, ADR 0034, STAGE_8_PLAN 2.1): Forecasting's warehouse and route copies. Archived routes are left out.
/// </summary>
internal static class WarehouseSnapshots
{
    /// <summary>The given warehouses (every warehouse when <paramref name="ids"/> is null) with their routes, in id order.</summary>
    public static async Task<IReadOnlyList<WarehouseSnapshot>> WithRoutesAsync(
        InventoryDbContext db, IReadOnlyCollection<short>? ids, CancellationToken cancellationToken)
    {
        var warehouses = await db.Set<Warehouse>().AsNoTracking()
            .Where(w => ids == null || ids.Contains(w.Id)).OrderBy(w => w.Id)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var from = warehouses.Select(w => w.Id).ToList();
        var routes = await db.Set<WarehouseRoute>().AsNoTracking()
            .Where(r => !r.IsArchived && from.Contains(r.FromWarehouseId))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. warehouses.Select(w => WithRoutes(w, routes))];
    }

    /// <summary>One warehouse and its active routes, in destination order.</summary>
    public static WarehouseSnapshot WithRoutes(Warehouse warehouse, IEnumerable<WarehouseRoute> routes)
    {
        ArgumentNullException.ThrowIfNull(warehouse);
        ArgumentNullException.ThrowIfNull(routes);
        return new WarehouseSnapshot(
            warehouse.Id, warehouse.Code, warehouse.Name, warehouse.IsCentralHub, warehouse.IsArchived,
            [.. routes.Where(r => r.FromWarehouseId == warehouse.Id && !r.IsArchived).OrderBy(r => r.ToWarehouseId)
                .Select(r => new WarehouseRouteSnapshot(r.ToWarehouseId, r.DistanceKm, r.TransitHours, r.TransportCostEur))]);
    }
}
