using Microsoft.EntityFrameworkCore;
using SmartSpare.Modules.Forecasting.Domain.LeadTimes;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Queries;

/// <summary>Lead times from Forecasting's copies (ADR 0030 decision 4): the primary supplier's, else the default.</summary>
internal sealed class LeadTimes(ForecastingDbContext db) : ILeadTimes
{
    public async Task<IReadOnlyDictionary<long, LeadTime>> ForPartsAsync(IReadOnlyCollection<long> partIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(partIds);
        var primaries = await db.Set<PrimarySupplierCopy>().AsNoTracking().Where(p => partIds.Contains(p.PartId))
            .ToDictionaryAsync(p => p.PartId, p => p.LeadTimeDays, cancellationToken).ConfigureAwait(false);
        var fallback = await db.Set<LeadTimeDefaultCopy>().AsNoTracking().Select(d => (short?)d.DefaultLeadTimeDays)
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var result = new Dictionary<long, LeadTime>();
        foreach (var partId in partIds.Distinct())
        {
            if (LeadTimeResolution.Resolve(primaries.GetValueOrDefault(partId), fallback) is { } leadTime)
            {
                result[partId] = leadTime;
            }
        }

        return result;
    }
}
