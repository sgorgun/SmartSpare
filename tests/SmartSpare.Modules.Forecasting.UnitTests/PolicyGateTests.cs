using SmartSpare.Modules.Forecasting.Domain.Forecasting;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// The gate on the served policy (ADR 0034 amendment 6): each series chooses on the validation origins but the last two, the
/// choice is scored on those two, and the class passes only at least 10 % below the best of the BA's five there.
/// </summary>
public sealed class PolicyGateTests
{
    // Six origins, four of them validation: the policy chooses on origins 0-1 and is scored on 2-3; 4-5 are test origins.
    private static readonly BacktestDesign Design = new([8, 10, 12, 14, 16, 18], 2, 2, 4);

    // Alternating 1, 3 (period 2): seasonal naive is exact everywhere; zero and MA(3) are not.
    private static readonly double[] Alternating = [.. Enumerable.Range(0, 20).Select(t => t % 2 == 0 ? 1.0 : 3.0)];

    [Fact]
    public void The_nested_split_chooses_on_all_validation_origins_but_the_last_two_and_never_touches_the_test_origins()
    {
        var (choose, score) = PolicyGate.Split(BacktestDesign.Weekly);
        choose.ShouldBe([0, 1, 2, 3], "origins 1-4 choose");
        score.ShouldBe([4, 5], "origins 5-6 score; 7-8 stay unopened");
        PolicyGate.Split(Design).Score.ShouldAllBe(o => o < Design.ValidationOrigins);
        Should.Throw<ArgumentException>(() => PolicyGate.Split(new BacktestDesign([8, 10, 12], 2, 2, 2)));
    }

    [Fact]
    public void A_policy_that_beats_the_best_benchmark_by_ten_percent_passes()
    {
        ForecastMethodKind[] methods = [ForecastMethodKind.Zero, ForecastMethodKind.Ma3, ForecastMethodKind.SeasonalNaive];
        var series = Results(methods, (DemandClass.Smooth, Alternating), (DemandClass.Smooth, Alternating));

        var evaluation = PolicyGate.Evaluate(series, [Alternating, Alternating], Design, methods);

        var smooth = evaluation.Classes.ShouldHaveSingleItem();
        smooth.Rmsse.ShouldBe(0, "seasonal naive, chosen on origins 0-1, is exact on 2-3");
        smooth.SeriesCount.ShouldBe(2);
        var bestBenchmark = evaluation.Nested.Where(n => PolicyGate.Benchmarks.Contains(n.Method)).MinBy(n => n.Rmsse)!;
        (smooth.Benchmark, smooth.BenchmarkRmsse).ShouldBe((bestBenchmark.Method, bestBenchmark.Rmsse));
        smooth.BenchmarkRmsse.ShouldBeGreaterThan(0);
        smooth.Passed.ShouldBeTrue();
        smooth.ServedShare.ShouldBe(0, "no series chose a method that uses the model");
        evaluation.Fallbacks.ShouldAllBe(m => m == ForecastMethodKind.SeasonalNaive, "the best of the baselines on all validation origins");
    }

    [Fact]
    public void A_policy_of_benchmarks_only_never_passes_because_it_cannot_be_ten_percent_below_itself()
    {
        ForecastMethodKind[] methods = [ForecastMethodKind.Zero, ForecastMethodKind.Ma3];
        var series = Results(methods, (DemandClass.Lumpy, Alternating));

        var lumpy = PolicyGate.Evaluate(series, [Alternating], Design, methods).Classes.ShouldHaveSingleItem();

        lumpy.Rmsse.ShouldBeGreaterThanOrEqualTo(lumpy.BenchmarkRmsse, "the policy serves one of the benchmarks");
        lumpy.Passed.ShouldBeFalse();
        PolicyGate.Passes(0.90, 1.0).ShouldBeTrue("exactly 10 % below passes");
        PolicyGate.Passes(0.901, 1.0).ShouldBeFalse();
    }

    [Fact]
    public void The_served_share_counts_the_choices_on_all_validation_origins_that_use_the_model_and_the_fallback_is_always_a_baseline()
    {
        ForecastMethodKind[] methods = [ForecastMethodKind.Zero, ForecastMethodKind.Naive, ForecastMethodKind.FastTree];
        var exact = new Dictionary<ForecastMethodKind, Func<IReadOnlyList<double>, int, double[]>>
        {
            [ForecastMethodKind.FastTree] = (history, horizon) => [.. Enumerable.Range(0, horizon).Select(h => (history.Count + h) % 2 == 0 ? 1.0 : 3.0)],
        };
        var withModel = new SeriesResult(1, 1, DemandClass.Intermittent, RollingOrigin.Run(Alternating, Design, methods, extra: exact));
        var withoutModel = new SeriesResult(2, 2, DemandClass.Intermittent, RollingOrigin.Run(Alternating, Design, [ForecastMethodKind.Zero, ForecastMethodKind.Naive]));
        withModel.Backtest.Selected.ShouldBe(ForecastMethodKind.FastTree);

        var evaluation = PolicyGate.Evaluate([withModel, withoutModel], [Alternating, Alternating], Design, methods);

        evaluation.Classes.ShouldHaveSingleItem().ServedShare.ShouldBe(0.5);
        evaluation.Fallbacks.ShouldAllBe(m => ForecastMethods.Baselines.Contains(m), "a failed class never serves the model");
    }

    [Fact]
    public void A_series_too_short_to_choose_takes_its_class_s_best_in_the_nested_choice_and_in_the_fallback()
    {
        ForecastMethodKind[] methods = [ForecastMethodKind.Zero, ForecastMethodKind.SeasonalNaive];
        double[] sparse = [0, 0, 0, 0, 0, 0, 0, 2, 0, 0, 0, 1, 0, 0, 0, 0, 0, 3, 0, 0];
        var series = Results(methods, (DemandClass.Erratic, Alternating), (DemandClass.Erratic, sparse));

        var evaluation = PolicyGate.Evaluate(series, [Alternating, sparse], Design, methods);

        evaluation.Fallbacks[1].ShouldBe(ForecastMethodKind.SeasonalNaive, "the class's best baseline, from the series that can choose");
    }

    private static SeriesResult[] Results(IReadOnlyList<ForecastMethodKind> methods, params (DemandClass Class, double[] Values)[] series) =>
        [.. series.Select((s, i) => new SeriesResult((short)(i + 1), i + 1, s.Class, RollingOrigin.Run(s.Values, Design, methods)))];
}
