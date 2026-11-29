using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Procurement.Domain.Suppliers;

/// <summary>
/// The configurable default lead time (<c>procurement.lead_time_policy</c>, one row, ADR 0030 decision 4): the lead time of
/// a part that has no primary supplier. Changed by an administrator with If-Match; every change is published to
/// Forecasting as <c>LeadTimeDefaultChanged</c>.
/// </summary>
internal sealed class LeadTimePolicy
{
    public const short SingletonId = 1;

    public const short MaxDays = 365;

    public static readonly Error InvalidDefault = Error.Validation("Procurement.InvalidLeadTime", "The default lead time is 1 to 365 days.");

    private LeadTimePolicy()
    {
    }

    public short Id { get; private set; } = SingletonId;

    public short DefaultLeadTimeDays { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Sets the default; <see langword="true"/> if it changed.</summary>
    public Result<bool> Change(short defaultLeadTimeDays)
    {
        if (defaultLeadTimeDays is < 1 or > MaxDays)
        {
            return InvalidDefault;
        }

        var changed = DefaultLeadTimeDays != defaultLeadTimeDays;
        DefaultLeadTimeDays = defaultLeadTimeDays;
        return changed;
    }

    /// <summary>The primary supplier of a part as Forecasting needs it: its supplier and lead time while it is primary, otherwise none.</summary>
    public static (int? SupplierId, short? LeadTimeDays) PrimaryOf(SupplierPart? primary) =>
        primary is { IsPrimary: true, IsArchived: false } ? (primary.SupplierId, primary.LeadTimeDays) : (null, null);
}
