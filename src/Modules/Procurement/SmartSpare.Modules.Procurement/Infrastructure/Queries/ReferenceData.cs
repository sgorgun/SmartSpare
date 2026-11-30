using Microsoft.EntityFrameworkCore;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;

namespace SmartSpare.Modules.Procurement.Infrastructure.Queries;

/// <summary>Reads of the platform's reference data (<c>ref</c>) that Procurement's features need; Features run no SQL.</summary>
internal static class ReferenceData
{
    /// <summary>Whether <paramref name="code"/> is an ISO 4217 currency of <c>ref.currency</c>.</summary>
    public static Task<bool> CurrencyExistsAsync(ProcurementDbContext db, string code, CancellationToken cancellationToken) =>
        db.Database.SqlQuery<bool>($"SELECT EXISTS (SELECT 1 FROM ref.currency WHERE code = {code}) AS \"Value\"").SingleAsync(cancellationToken);
}
