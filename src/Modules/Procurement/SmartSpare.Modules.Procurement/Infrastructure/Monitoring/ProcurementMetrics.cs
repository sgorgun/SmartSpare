using System.Diagnostics.Metrics;

namespace SmartSpare.Modules.Procurement.Infrastructure.Monitoring;

/// <summary>
/// The Procurement module's metrics (STAGE_7_PLAN section 7, 7v): purchase-order steps for the procurement panel of the
/// business dashboard (orders created, released, approved and received per day). ServiceDefaults exports the meter
/// (<c>ServiceDefaultsExtensions.ProcurementMeter</c>).
/// </summary>
internal sealed class ProcurementMetrics
{
    public const string MeterName = "SmartSpare.Procurement";

    private readonly Counter<long> _steps;

    public ProcurementMetrics(IMeterFactory meterFactory)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);
        _steps = meterFactory.Create(MeterName).CreateCounter<long>(
            "smartspare.procurement.purchase_orders",
            unit: "{step}",
            description: "Purchase-order steps by step: created, submitted, released, approved, exported, returned_to_draft, cancelled, received (a goods receipt).");
    }

    /// <summary>A step of a purchase order was saved.</summary>
    public void Step(string step) => _steps.Add(1, new KeyValuePair<string, object?>("step", step));
}
