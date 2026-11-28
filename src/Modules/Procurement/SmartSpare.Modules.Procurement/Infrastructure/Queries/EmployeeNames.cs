using Microsoft.EntityFrameworkCore;
using SmartSpare.Infrastructure.MasterData;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;

namespace SmartSpare.Modules.Procurement.Infrastructure.Queries;

/// <summary>"Who changed it" in a supplier's history: display names from Procurement's employee copy (ADR 0029 amendment 2).</summary>
internal sealed class EmployeeNames(ProcurementDbContext db) : IActorNames
{
    public async Task<IReadOnlyDictionary<Guid, string>> FullNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        userIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Set<EmployeeSnapshot>().AsNoTracking().Where(e => e.AccountId != null && userIds.Contains(e.AccountId.Value))
                .ToDictionaryAsync(e => e.AccountId!.Value, e => e.DisplayName, cancellationToken).ConfigureAwait(false);
}
