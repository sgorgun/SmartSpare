using SmartSpare.Modules.Forecasting.Domain.Forecasting;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// RMSSE, MASE and scaled bias (STAGE_8_PLAN 4.3) and the rolling-origin backtest with its validation and test origins
/// (4.2, section 15), on hand-computed series.
/// </summary>
public sealed class EvaluationTests
{
    [Fact]
    public void The_scores_are_scaled_by_the_in_sample_naive_error_from_the_first_demand()
    {
        // From the first demand (period 1) the differences are +2 and -2: mean square 4, mean absolute 2.
        // Errors +1 and -1: RMSSE sqrt(1 / 4) = 0.5, MASE 1 / 2 = 0.5, bias 0.
        var score = Accuracy.Score([0, 2, 4, 2], [2, 2], [3, 1]);

        score.ShouldBe(new AccuracyScore(0.5, 0.5, 0.0, 1.0, 1.0));
    }

    [Fact]
    public void Bias_is_positive_for_over_forecasting()
    {
        Accuracy.Score([0, 2, 4, 2], [2, 2], [4, 4]).Bias.ShouldBe(1.0);
        Accuracy.Score([0, 2, 4, 2], [2, 2], [0, 0]).Bias.ShouldBe(-1.0);
    }

    [Fact]
    public void A_series_without_scale_gets_no_score_but_keeps_its_errors()
    {
        var constant = Accuracy.Score([5, 5, 5], [5, 6], [5, 5]);
        constant.Rmsse.ShouldBeNull();
        constant.Mase.ShouldBeNull();
        constant.Mae.ShouldBe(0.5);

        Accuracy.Score([0, 0, 0], [1], [0]).Rmsse.ShouldBeNull("no demand yet: no scale");
        Should.Throw<ArgumentException>(() => Accuracy.Score([1, 2], [1], [1, 2]));
    }

    [Fact]
    public void The_weekly_and_monthly_designs_end_with_the_data_and_keep_two_test_origins()
    {
        var weekly = BacktestDesign.Weekly;
        (weekly.Origins[^1] + weekly.Horizon).ShouldBe(104);
        weekly.Origins.Select((_, i) => weekly.SetOf(i)).Count(s => s == OriginSet.Test).ShouldBe(2);
        weekly.SetOf(5).ShouldBe(OriginSet.Validation);
        weekly.SetOf(6).ShouldBe(OriginSet.Test);

        var monthly = BacktestDesign.Monthly;
        (monthly.Origins[^1] + monthly.Horizon).ShouldBe(51, "Car Parts has 51 months");
        monthly.SeasonalPeriod.ShouldBe(12);
    }

    [Fact]
    public void The_method_is_chosen_on_validation_and_only_scored_on_test()
    {
        // A season of 2 (1, 3, 1, 3, ...): the seasonal naive forecast is exact, the naive one is always wrong.
        var series = Enumerable.Range(0, 20).Select(t => t % 2 == 0 ? 1.0 : 3.0).ToArray();
        var design = new BacktestDesign([8, 10, 12, 14], 2, 2, 3);

        var backtest = RollingOrigin.Run(series, design, [ForecastMethodKind.Naive, ForecastMethodKind.SeasonalNaive]);

        backtest.Results.Count.ShouldBe(8);
        backtest.Results.Count(r => r.Set == OriginSet.Test).ShouldBe(2);
        backtest.Selected.ShouldBe(ForecastMethodKind.SeasonalNaive);
        backtest.SelectedByClassFallback.ShouldBeFalse();
        backtest.ValidationRmsse.ShouldBe(0);
        backtest.TestRmsse.ShouldBe(0);
        backtest.ValidationRmsseOf(ForecastMethodKind.Naive)!.Value.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void The_test_origins_never_change_the_choice()
    {
        // Identical up to the last origin; afterwards the second series turns so that naive would win on test.
        var series = Enumerable.Range(0, 20).Select(t => t % 2 == 0 ? 1.0 : 3.0).ToArray();
        var changed = series.ToArray();
        for (var t = 14; t < 16; t++)
        {
            changed[t] = changed[13];
        }

        var design = new BacktestDesign([8, 10, 12, 14], 2, 2, 3);
        RollingOrigin.Run(changed, design, [ForecastMethodKind.Naive, ForecastMethodKind.SeasonalNaive]).Selected
            .ShouldBe(RollingOrigin.Run(series, design, [ForecastMethodKind.Naive, ForecastMethodKind.SeasonalNaive]).Selected);
    }

    [Fact]
    public void A_series_with_too_little_history_takes_its_class_s_best_method()
    {
        double[] series = [0, 0, 0, 2, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0];
        var design = new BacktestDesign([8, 10], 2, 2, 1);

        var backtest = RollingOrigin.Run(series, design, [ForecastMethodKind.Zero, ForecastMethodKind.Naive], ForecastMethodKind.Sba);

        backtest.Selected.ShouldBe(ForecastMethodKind.Sba);
        backtest.SelectedByClassFallback.ShouldBeTrue();
    }

    [Fact]
    public void Another_forecaster_such_as_the_ml_model_competes_on_the_same_origins()
    {
        var series = Enumerable.Range(0, 20).Select(t => (double)(t % 3)).ToArray();
        var design = new BacktestDesign([8, 10, 12, 14], 2, 3, 3);
        var exact = new Dictionary<ForecastMethodKind, Func<IReadOnlyList<double>, int, double[]>>
        {
            [ForecastMethodKind.FastTree] = (history, horizon) => [.. Enumerable.Range(0, horizon).Select(h => (double)((history.Count + h) % 3))],
        };

        RollingOrigin.Run(series, design, [ForecastMethodKind.Zero, ForecastMethodKind.FastTree], extra: exact).Selected
            .ShouldBe(ForecastMethodKind.FastTree);
        Should.Throw<ArgumentException>(() => RollingOrigin.Run(series, new BacktestDesign([19], 2, 3, 1), [ForecastMethodKind.Zero]));
    }
}
