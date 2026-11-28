using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;

namespace SmartSpare.Modules.Procurement.Infrastructure.Queries;

/// <summary>
/// What still uses a supplier (PR 7k2), from <c>procurement.supplier_archive_reasons</c>, the function the archive trigger
/// calls too, so the API and the database refuse for the same reasons (SS501).
/// </summary>
internal static class SupplierArchiveReasons
{
    public static async Task<IReadOnlyList<string>> LoadAsync(ProcurementDbContext db, int supplierId, CancellationToken cancellationToken) =>
        (await db.Database.SqlQueryRaw<string[]>(
                "SELECT procurement.supplier_archive_reasons(@id) AS \"Value\"", new NpgsqlParameter<int>("id", supplierId))
            .SingleAsync(cancellationToken).ConfigureAwait(false)) ?? [];
}

/// <summary>The SQL behind the contact persons of suppliers that EF cannot express (ADR 0030 decision 7).</summary>
internal sealed class SupplierContactFunctions(ProcurementDbContext db)
{
    /// <summary>
    /// Erases the personal data of a contact through <c>procurement.anonymise_supplier_contact</c> (SECURITY DEFINER,
    /// permission Procurement.Supplier.Edit, idempotent); the row stays for history.
    /// </summary>
    public Task AnonymiseAsync(long contactId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync("SELECT procurement.anonymise_supplier_contact(@id)", [new NpgsqlParameter<long>("id", contactId)], cancellationToken);
}
