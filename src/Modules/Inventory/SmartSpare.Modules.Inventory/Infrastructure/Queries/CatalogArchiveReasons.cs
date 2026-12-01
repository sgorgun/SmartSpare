using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartSpare.Modules.Inventory.Infrastructure.Persistence;

namespace SmartSpare.Modules.Inventory.Infrastructure.Queries;

/// <summary>
/// What still uses a brand or a manufacturer (#315), from <c>catalog.brand_archive_reasons</c> and
/// <c>catalog.manufacturer_archive_reasons</c>, the functions the archive triggers call too, so the API and the database
/// refuse for the same reasons (SS501), as <see cref="WarehouseArchiveReasons"/> does for warehouses.
/// </summary>
internal static class CatalogArchiveReasons
{
    public static Task<IReadOnlyList<string>> ForBrandAsync(InventoryDbContext db, short brandId, CancellationToken cancellationToken) =>
        LoadAsync(db, "SELECT catalog.brand_archive_reasons(@id) AS \"Value\"", brandId, cancellationToken);

    public static Task<IReadOnlyList<string>> ForManufacturerAsync(InventoryDbContext db, short manufacturerId, CancellationToken cancellationToken) =>
        LoadAsync(db, "SELECT catalog.manufacturer_archive_reasons(@id) AS \"Value\"", manufacturerId, cancellationToken);

    private static async Task<IReadOnlyList<string>> LoadAsync(InventoryDbContext db, string sql, short id, CancellationToken cancellationToken) =>
        (await db.Database.SqlQueryRaw<string[]>(sql, new NpgsqlParameter<short>("id", id))
            .SingleAsync(cancellationToken).ConfigureAwait(false)) ?? [];
}
