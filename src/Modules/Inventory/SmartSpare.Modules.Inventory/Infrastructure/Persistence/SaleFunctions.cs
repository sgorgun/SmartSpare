using Microsoft.EntityFrameworkCore;

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence;

/// <summary>The counter sale's SECURITY DEFINER function, <c>inventory.record_counter_sale</c> (<c>inventory/0046</c>, #479).</summary>
internal static class SaleFunctions
{
    /// <summary>Posts the ISSUE_SALE in the command's transaction and returns its ledger id.</summary>
    public static async Task<long> RecordAsync(
        InventoryDbContext db, short warehouseId, long partId, decimal quantity, string documentRef, CancellationToken cancellationToken) =>
        (await db.Database.SqlQuery<long>(
                $"SELECT inventory.record_counter_sale({warehouseId}, {partId}, {quantity}, {documentRef}) AS \"Value\"")
            .ToListAsync(cancellationToken).ConfigureAwait(false)).Single();
}
