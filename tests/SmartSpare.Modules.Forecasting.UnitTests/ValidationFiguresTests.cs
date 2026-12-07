using SmartSpare.Modules.Forecasting.Domain.Forecasting;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// The descriptive figures of ML_REPORT 6 and 7 (STAGE_8_PLAN 15.6, 15.12) on synthetic series: only the last two validation
/// origins, only each series' chosen method, only scored weeks.
/// </summary>
public sealed class ValidationFiguresTests
{
    // Origins 4, 6, 8 (validation) and 10 (test), horizon 2, season 2: the figures use origins 6 and 8 (numbers 1 and 2).
    private static readonly BacktestDesign Design = new([4, 6, 8, 10], 2, 2, 3);

    private static readonly List<ForecastMethodKind> Methods = [ForecastMethodKind.Naive, ForecastMethodKind.SeasonalNaive];

    // 0, 2, 0, 2, ...: the seasonal naive forecast is exact, so each week with demand is forecast and each without is not.
    private static readonly double[] Alternating = [.. Enumerable.Range(0, 12).Select(t => t % 2 == 0 ? 0.0 : 2.0)];

    // 1, 2, ..., 12: naive wins; at each origin it forecasts the last value, 1 and 2 below the two weeks that follow.
    private static readonly double[] Ramp = [.. Enumerable.Range(1, 12).Select(t => (double)t)];

    private static SeriesResult Series(double[] values, DemandClass? demandClass, BacktestDesign? design = null) =>
        new(1, 1, DemandClass.Intermittent, RollingOrigin.Run(values, design ?? Design, Methods), [demandClass, demandClass, demandClass, demandClass]);

    [Fact]
    public void The_figures_use_the_last_two_validation_origins()
    {
        ValidationFigures.OriginNumbers(Design).ShouldBe([1, 2]);
        ValidationFigures.OriginNumbers(BacktestDesign.Weekly).ShouldBe([4, 5], "origins 5 and 6 of the weekly design; 7 and 8 are the test");
    }

    [Fact]
    public void Demand_occurrence_is_counted_per_class_and_for_all_classes()
    {
        var series = new List<SeriesResult> { Series(Alternating, DemandClass.Lumpy), Series(Ramp, DemandClass.Intermittent) };

        var matrices = ValidationFigures.Occurrence(series, Design);

        // Alternating: two origins x two weeks, one with demand (forecast 2) and one without (forecast 0) each time.
        var lumpy = matrices.Single(m => m.Group == "LUMPY");
        (lumpy.TruePositive, lumpy.FalsePositive, lumpy.FalseNegative, lumpy.TrueNegative).ShouldBe((2, 0, 0, 2));
        lumpy.Precision.ShouldBe(1.0);
        lumpy.Recall.ShouldBe(1.0);
        lumpy.Accuracy.ShouldBe(1.0);

        // The ramp has demand every week and is always forecast to have it.
        var intermittent = matrices.Single(m => m.Group == "INTERMITTENT");
        (intermittent.TruePositive, intermittent.Weeks).ShouldBe((4, 4));

        var all = matrices.Single(m => m.Group == ValidationFigures.AllSeries);
        (all.TruePositive, all.FalsePositive, all.FalseNegative, all.TrueNegative).ShouldBe((6, 0, 0, 2));
    }

    [Fact]
    public void A_week_the_design_leaves_unscored_and_a_series_without_a_class_are_left_out()
    {
        var unscored = Design with { Unscored = [7] };
        var series = new List<SeriesResult> { Series(Alternating, DemandClass.Lumpy, unscored), Series(Ramp, null, unscored) };

        var all = ValidationFigures.Occurrence(series, unscored).Single(m => m.Group == ValidationFigures.AllSeries);

        all.Weeks.ShouldBe(3, "the alternating series without week 7; the ramp had no demand before the first validation origin");
        all.TruePositive.ShouldBe(1, "week 9 (week 7 had demand but is not scored)");
    }

    [Fact]
    public void Residuals_fall_into_unit_bins_with_open_ends()
    {
        var series = new List<SeriesResult> { Series(Ramp, DemandClass.Intermittent) };

        var bins = ValidationFigures.Residuals(series, Design);

        bins.Count.ShouldBe((2 * ValidationFigures.ResidualRange) + 2);
        bins[0].From.ShouldBe(double.NegativeInfinity);
        bins[^1].To.ShouldBe(double.PositiveInfinity);
        bins.Single(b => b.From == -1).Count.ShouldBe(2, "the first week of each origin: forecast 1 below");
        bins.Single(b => b.From == -2).Count.ShouldBe(2, "the second week of each origin: forecast 2 below");
        bins.Sum(b => b.Count).ShouldBe(4);
    }

    [Fact]
    public void Totals_sum_the_forecast_and_the_actual_of_each_target_week()
    {
        var series = new List<SeriesResult> { Series(Ramp, DemandClass.Intermittent), Series(Ramp, DemandClass.Lumpy) };

        var totals = ValidationFigures.Totals(series, Design);

        totals.Select(t => (t.OriginNumber, t.Period)).ShouldBe([(1, 6), (1, 7), (2, 8), (2, 9)]);
        var first = totals[0];
        first.Actual.ShouldBe(14, "two series with 7 in period 6");
        first.Forecast.ShouldBe(12, "each forecasts its last value, 6");
    }
}
