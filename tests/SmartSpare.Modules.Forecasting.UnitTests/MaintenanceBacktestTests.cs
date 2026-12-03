using SmartSpare.Modules.Forecasting.Domain.Planning;

namespace SmartSpare.Modules.Forecasting;

/// <summary>The backtest of the maintenance projection with and without the attach rate (STAGE_8_PLAN 2.3, 14.3, PR 8g1b2).</summary>
public sealed class MaintenanceBacktestTests
{
    [Fact]
    public void The_series_at_an_origin_are_the_parts_with_a_planned_kit_or_a_projection_in_the_horizon()
    {
        var planned = new Dictionary<long, double[]>
        {
            [1042] = [0, 1, 0, 1, 1, 0],   // a kit before and in the horizon
            [1043] = [2, 0, 0, 0, 0, 0],   // nothing in the horizon and nothing projected: not a series
        };
        var projected = new Dictionary<long, (double[], double[])> { [2001] = ([0.5, 0], [1, 0]) };

        var series = MaintenanceBacktest.Series(planned, projected, origin: 4, horizon: 2);

        series.Select(s => s.PartId).ShouldBe([1042L, 2001L]);
        series[0].History.ShouldBe([0, 1, 0, 1]);
        series[0].Actual.ShouldBe([1, 0]);
        series[0].Calibrated.ShouldBe([0, 0], "no projection for the part: zero");
        series[1].History.ShouldBeEmpty("a part projected but never planned before has no history");
        series[1].Actual.ShouldBe([0, 0]);
    }

    [Fact]
    public void Both_variants_are_scored_by_the_base_measures_over_the_series_that_have_a_scale()
    {
        // Scale from the first non-zero week: differences −1, +1 → mean squared 1, mean absolute 1.
        var scored = new MaintenanceSeries(1042, [0, 1, 0, 1], [1, 0], Calibrated: [0.5, 0.5], Uncalibrated: [1, 1]);
        var unscaled = new MaintenanceSeries(2001, [], [0, 0], [0.5, 0], [1, 0]);

        var scores = MaintenanceBacktest.Score([scored, unscaled]);

        var rate = scores.Single(s => s.Variant == MaintenanceVariant.AttachRate);
        (rate.Rmsse!.Value, rate.Mase!.Value, rate.Bias!.Value).ShouldBe((0.5, 0.5, 0.0));
        (rate.SeriesScored, rate.WeeksScored).ShouldBe((1, 2), "a series without a scale is left out of the means");
        var plain = scores.Single(s => s.Variant == MaintenanceVariant.Uncalibrated);
        plain.Rmsse!.Value.ShouldBe(Math.Sqrt(0.5), 1e-12);
        (plain.Mase!.Value, plain.Bias!.Value).ShouldBe((0.5, 0.5), "every due service as an order over-forecasts");
    }

    [Fact]
    public void Without_a_scored_series_both_variants_are_still_stored_with_no_figures()
    {
        var scores = MaintenanceBacktest.Score([]);

        scores.Select(s => s.Variant).ShouldBe([MaintenanceVariant.Uncalibrated, MaintenanceVariant.AttachRate]);
        scores.ShouldAllBe(s => s.Rmsse == null && s.SeriesScored == 0 && s.WeeksScored == 0);
    }
}
