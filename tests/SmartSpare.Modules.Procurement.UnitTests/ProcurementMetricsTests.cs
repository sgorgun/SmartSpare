using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using SmartSpare.Modules.Procurement.Domain.PurchaseOrders;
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

    [Theory]
    [InlineData("submit", false, "submitted")]
    [InlineData("submit", true, "released")]
    [InlineData("approve", false, "approved")]
    [InlineData("returnToDraft", false, "returned_to_draft")]
    [InlineData("export", false, "exported")]
    [InlineData("cancel", false, "cancelled")]
    public void A_saved_action_records_its_step(string action, bool releasedAtSubmit, string step) =>
        OrderActions.MetricStep(action, releasedAtSubmit).ShouldBe(step);

    [Fact]
    public void An_action_that_is_not_a_step_is_a_programming_error() =>
        Should.Throw<ArgumentOutOfRangeException>(() => OrderActions.MetricStep(OrderActions.EditLines));
}
