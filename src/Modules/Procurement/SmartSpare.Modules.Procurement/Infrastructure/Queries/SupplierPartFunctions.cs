using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;

namespace SmartSpare.Modules.Procurement.Infrastructure.Queries;

/// <summary>The SQL behind part suppliers that EF cannot express (PR 7k3a).</summary>
internal sealed class SupplierPartFunctions(ProcurementDbContext db)
{
    /// <summary>What still uses a part supplier, from <c>procurement.supplier_part_archive_reasons</c>, which the trigger checks too (SS501).</summary>
    public async Task<IReadOnlyList<string>> ArchiveReasonsAsync(long supplierPartId, CancellationToken cancellationToken) =>
        (await db.Database.SqlQueryRaw<string[]>(
                "SELECT procurement.supplier_part_archive_reasons(@id) AS \"Value\"", new NpgsqlParameter<long>("id", supplierPartId))
            .SingleAsync(cancellationToken).ConfigureAwait(false)) ?? [];

    /// <summary>
    /// Demotes the part's current primary supplier other than <paramref name="keepId"/>, before the new one is saved: the
    /// partial unique index allows one active primary per part at any moment. Runs in the command's transaction.
    /// </summary>
    public Task DemotePrimaryAsync(long partId, long keepId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync(
            "UPDATE procurement.supplier_part SET is_preferred = false WHERE part_id = @part AND is_preferred AND id <> @keep",
            [new NpgsqlParameter<long>("part", partId), new NpgsqlParameter<long>("keep", keepId)], cancellationToken);
}
