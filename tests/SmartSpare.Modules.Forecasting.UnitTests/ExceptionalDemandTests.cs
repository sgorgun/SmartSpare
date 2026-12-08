using SmartSpare.Modules.Forecasting.Domain.Forecasting;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// The US08 rule on a series' periods (ADR 0034 amendment 10): the cleaning sensitivity of the Car Parts check, and the history
/// filter of the rolling-origin backtest it uses.
/// </summary>
public sealed class ExceptionalDemandTests
{
    [Fact]
    public void A_period_above_the_mean_plus_three_sample_deviations_of_the_periods_with_demand_is_removed()
    {
        // Twelve periods of 2 and one of 40: mean 4.92, sample deviation 10.54, threshold 36.5.
        double[] history = [.. Enumerable.Repeat(2.0, 12), 40, 0, 0];

        var (cleaned, removed) = ExceptionalDemand.Clean(history);

        removed.ShouldBe(1);
        cleaned[12].ShouldBe(0);
        cleaned.Take(12).ShouldAllBe(x => x == 2);
        history[12].ShouldBe(40, "the input is not changed");
    }

    [Fact]
    public void Fewer_than_eight_periods_with_demand_or_no_spread_remove_nothing()
    {
        double[] few = [2, 2, 2, 2, 2, 2, 40, 0, 0];
        ExceptionalDemand.Clean(few).Removed.ShouldBe(0, "seven periods with demand: too few to judge");

        double[] flat = [.. Enumerable.Repeat(5.0, 10)];
        ExceptionalDemand.Clean(flat).Removed.ShouldBe(0, "no deviation");
    }

    [Fact]
    public void The_history_filter_changes_what_the_methods_see_but_scores_against_the_raw_actuals()
    {
        // Origins 6 and 8, horizon 2: the naive forecast at origin 6 is the last history value.
        var design = new BacktestDesign([6, 8], 2, 2, 1);
        double[] series = [1, 1, 1, 1, 1, 9, 1, 1, 1, 1];
        List<ForecastMethodKind> methods = [ForecastMethodKind.Naive];

        var raw = RollingOrigin.Run(series, design, methods);
        var filtered = RollingOrigin.Run(series, design, methods, historyFilter: h => [.. h.Select(x => Math.Min(x, 1))]);

        raw.Results[0].Forecast.ShouldBe([9.0, 9.0]);
        filtered.Results[0].Forecast.ShouldBe([1.0, 1.0], "the filtered history ends in 1");
        filtered.Results[0].Actual.ShouldBe(raw.Results[0].Actual, "the actuals are the raw series");
        filtered.Results[0].Score.Rmsse.ShouldBe(0, "a perfect forecast of the raw actuals");
        raw.Results[0].Score.Rmsse!.Value.ShouldBeGreaterThan(0);
    }
}
