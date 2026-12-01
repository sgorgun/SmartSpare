using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using SmartSpare.Infrastructure.MasterData;

namespace SmartSpare.Infrastructure.UnitTests;

/// <summary>Catalogue CSV imports are counted by catalogue and outcome for the business dashboard (7v).</summary>
public sealed class MasterDataMetricsTests
{
    [Theory]
    [InlineData(true, true, true, "dry_run")]
    [InlineData(true, true, false, "dry_run")]
    [InlineData(true, false, true, "applied")]
    [InlineData(true, false, false, "refused")]
    [InlineData(false, false, false, "refused")]
    public void An_import_is_applied_a_dry_run_or_refused(bool succeeded, bool dryRun, bool applied, string outcome) =>
        MasterDataMetrics.Outcome(succeeded, dryRun, applied).ShouldBe(outcome);

    [Fact]
    public void Each_import_counts_once_with_its_catalogue_and_outcome()
    {
        var metrics = new MasterDataMetrics(new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<IMeterFactory>());
        var counted = new List<(string Name, long Value, string Tags)>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, l) =>
        {
            if (instrument.Meter.Name == MasterDataMetrics.MeterName)
            {
                l.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((i, v, tags, _) =>
            counted.Add((i.Name, v, string.Join(",", tags.ToArray().Select(t => $"{t.Key}={t.Value}")))));
        listener.Start();

        metrics.Imported("warehouse", "applied");
        metrics.Imported("part", "dry_run");

        counted.ShouldBe(
        [
            ("smartspare.masterdata.imports", 1, "catalog=warehouse,outcome=applied"),
            ("smartspare.masterdata.imports", 1, "catalog=part,outcome=dry_run"),
        ]);
    }
}
