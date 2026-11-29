using Microsoft.EntityFrameworkCore;
using SmartSpare.Infrastructure.MasterData;
using SmartSpare.Modules.Fleet.Infrastructure.Persistence;

namespace SmartSpare.Modules.Fleet.Infrastructure.Queries;

/// <summary>"Who changed it" in the history of a Fleet catalogue record: display names from Fleet's employee copy (ADR 0029 amendment 2).</summary>
internal sealed class EmployeeNames(FleetDbContext db) : IActorNames
{
    public async Task<IReadOnlyDictionary<Guid, string>> FullNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken) =>
        userIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.Set<EmployeeSnapshot>().AsNoTracking().Where(e => e.AccountId != null && userIds.Contains(e.AccountId.Value))
                .ToDictionaryAsync(e => e.AccountId!.Value, e => e.DisplayName, cancellationToken).ConfigureAwait(false);
}
