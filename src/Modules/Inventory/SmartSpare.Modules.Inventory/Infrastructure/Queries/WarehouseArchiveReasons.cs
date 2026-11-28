using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartSpare.Modules.Inventory.Infrastructure.Persistence;

namespace SmartSpare.Modules.Inventory.Infrastructure.Queries;

/// <summary>
/// What still uses a warehouse (PR 7j2), from <c>inventory.warehouse_archive_reasons</c>, the function the archive trigger
/// calls too, so the API and the database refuse for the same reasons (SS501).
/// </summary>
internal static class WarehouseArchiveReasons
{
    public static async Task<IReadOnlyList<string>> LoadAsync(InventoryDbContext db, short warehouseId, CancellationToken cancellationToken) =>
        (await db.Database.SqlQueryRaw<string[]>(
                "SELECT inventory.warehouse_archive_reasons(@id) AS \"Value\"", new NpgsqlParameter<short>("id", warehouseId))
            .SingleAsync(cancellationToken).ConfigureAwait(false)) ?? [];
}
