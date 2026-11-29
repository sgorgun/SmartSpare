namespace SmartSpare.Modules.Forecasting.Domain.LeadTimes;

/// <summary>
/// A part's lead time for forecasting (ADR 0030 decision 4): the lead time of its primary supplier, else the configurable
/// default. Both come from Forecasting's copies of Procurement's facts; nothing is asked of Procurement synchronously.
/// </summary>
internal static class LeadTimeResolution
{
    /// <summary>The lead time and where it came from; none while neither copy has arrived yet.</summary>
    public static LeadTime? Resolve(short? primaryLeadTimeDays, short? defaultLeadTimeDays)
    {
        if (primaryLeadTimeDays is > 0)
        {
            return new LeadTime(primaryLeadTimeDays.Value, LeadTimeSource.PrimarySupplier);
        }

        return defaultLeadTimeDays is > 0 ? new LeadTime(defaultLeadTimeDays.Value, LeadTimeSource.Default) : null;
    }
}

/// <summary>Where a part's lead time came from.</summary>
internal enum LeadTimeSource
{
    PrimarySupplier,
    Default,
}

/// <summary>A part's lead time in days and its source.</summary>
internal sealed record LeadTime(short Days, LeadTimeSource Source);

/// <summary>Forecasting's lead times of parts (stage 8 reads them), from its copies (ADR 0030 decision 4).</summary>
internal interface ILeadTimes
{
    /// <summary>The lead time of each part; a part is missing while neither copy has arrived.</summary>
    Task<IReadOnlyDictionary<long, LeadTime>> ForPartsAsync(IReadOnlyCollection<long> partIds, CancellationToken cancellationToken);
}
