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

    [Fact]
    public void The_summary_averages_each_series_mean_per_class_method_and_set()
    {
        var series = Enumerable.Range(0, 20).Select(t => t % 2 == 0 ? 1.0 : 3.0).ToArray();
        var design = new BacktestDesign([8, 10, 12, 14], 2, 2, 3);
        var backtest = RollingOrigin.Run(series, design, [ForecastMethodKind.Naive, ForecastMethodKind.SeasonalNaive]);
        SeriesResult[] results = [new(1, 10, DemandClass.Smooth, backtest), new(2, 10, DemandClass.Smooth, backtest), new(1, 11, DemandClass.Lumpy, backtest)];

        var scores = BacktestSummary.ByClass(results, [ForecastMethodKind.Naive, ForecastMethodKind.SeasonalNaive]);

        scores.Count.ShouldBe(8, "2 classes x 2 methods x validation and test");
        var smoothNaive = scores.Single(s => s.Class == DemandClass.Smooth && s.Method == ForecastMethodKind.Naive && s.Set == OriginSet.Validation);
        smoothNaive.SeriesCount.ShouldBe(2);
        smoothNaive.Rmsse.ShouldBe(backtest.ValidationRmsseOf(ForecastMethodKind.Naive)!.Value, 1e-12);
        scores.Single(s => s.Class == DemandClass.Lumpy && s.Method == ForecastMethodKind.SeasonalNaive && s.Set == OriginSet.Test).Rmsse.ShouldBe(0);
        BacktestSummary.BestOnValidation(scores, DemandClass.Smooth, [ForecastMethodKind.Naive, ForecastMethodKind.SeasonalNaive])
            .ShouldBe(ForecastMethodKind.SeasonalNaive);
        BacktestSummary.BestOnValidation(scores, DemandClass.Erratic, [ForecastMethodKind.Naive]).ShouldBeNull();
    }

    [Fact]
    public void The_scores_per_origin_average_the_series_that_origin_could_score()
    {
        // Alternating 1, 3 with period 2: seasonal naive is exact at every origin. Naive repeats the last value (3) over the
        // 2-period horizon (1, 3): errors 2 and 0, mean square 2; the in-sample naive differences are all 2 (mean square 4), so
        // naive's RMSSE is sqrt(2 / 4) at each origin and seasonal naive's is 0.
        var series = Enumerable.Range(0, 20).Select(t => t % 2 == 0 ? 1.0 : 3.0).ToArray();
        var design = new BacktestDesign([8, 10, 12, 14], 2, 2, 3);
        var backtest = RollingOrigin.Run(series, design, [ForecastMethodKind.Naive, ForecastMethodKind.SeasonalNaive]);
        // A constant series has no scale: no RMSSE, so it never enters an origin's mean or count.
        var flat = RollingOrigin.Run(Enumerable.Repeat(2.0, 20).ToArray(), design, [ForecastMethodKind.Naive, ForecastMethodKind.SeasonalNaive]);
        SeriesResult[] results = [new(1, 10, DemandClass.Smooth, backtest), new(2, 10, DemandClass.Smooth, backtest), new(3, 12, DemandClass.Smooth, flat)];

        var scores = BacktestSummary.ByOrigin(results, [ForecastMethodKind.Naive, ForecastMethodKind.SeasonalNaive]);

        scores.Count.ShouldBe(8, "1 class x 2 methods x 4 origins");
        scores.Select(s => s.OriginNumber).Take(4).ShouldBe([0, 1, 2, 3], "origin numbers count from 0, as the backtest numbers them");
        scores.Where(s => s.Method == ForecastMethodKind.Naive).ShouldAllBe(s => Math.Abs(s.Rmsse - Math.Sqrt(0.5)) < 1e-12 && s.SeriesCount == 2);
        scores.Where(s => s.Method == ForecastMethodKind.SeasonalNaive).ShouldAllBe(s => s.Rmsse == 0);
        scores.Where(s => s.Set == OriginSet.Test).Select(s => s.OriginNumber).Distinct().ShouldBe([3], "the fourth origin is the only test origin");
        BacktestSummary.ByOrigin(results, [ForecastMethodKind.Zero]).ShouldBeEmpty("a method the backtest did not run has no score");
    }

    [Fact]
    public void A_short_series_takes_the_best_method_of_its_class_on_validation()
    {
        var design = new BacktestDesign([8, 10, 12, 14], 2, 2, 3);
        var rich = Enumerable.Range(0, 20).Select(t => t % 2 == 0 ? 1.0 : 3.0).ToArray();
        double[] sparse = [0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 0, 1, 0, 0, 0, 0, 0, 3, 0, 0];
        ForecastMethodKind[] methods = [ForecastMethodKind.Naive, ForecastMethodKind.SeasonalNaive];
        SeriesResult[] results =
        [
            new(1, 1, DemandClass.Lumpy, RollingOrigin.Run(rich, design, methods)),
            new(1, 2, DemandClass.Lumpy, RollingOrigin.Run(sparse, design, methods)),
        ];

        var adjusted = BacktestSummary.WithClassFallback(results, [rich, sparse], design, methods);

        adjusted[0].ShouldBe(results[0], "a series with enough history keeps its own choice");
        adjusted[1].Backtest.Selected.ShouldBe(ForecastMethodKind.SeasonalNaive);
        adjusted[1].Backtest.SelectedByClassFallback.ShouldBeTrue();
        RollingOrigin.HasEnoughHistory(sparse, design).ShouldBeFalse();
    }
}
