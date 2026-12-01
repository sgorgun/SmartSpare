using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using SmartSpare.Modules.Procurement.Infrastructure.Monitoring;

namespace SmartSpare.Modules.Procurement;

/// <summary>The procurement panel's counts (7v): one per purchase-order step, tagged with the step.</summary>
public sealed class ProcurementMetricsTests
{
    [Fact]
    public void Each_step_counts_once_with_its_name()
    {
        var metrics = new ProcurementMetrics(new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<IMeterFactory>());
        var counted = new List<string>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == ProcurementMetrics.MeterName)
            {
                l.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((i, v, tags, _) => counted.Add($"{i.Name} {v} {tags[0].Key}={tags[0].Value}"));
        listener.Start();

        metrics.Step("created");
        metrics.Step("received");

        counted.ShouldBe(["smartspare.procurement.purchase_orders 1 step=created", "smartspare.procurement.purchase_orders 1 step=received"]);
    }
}
