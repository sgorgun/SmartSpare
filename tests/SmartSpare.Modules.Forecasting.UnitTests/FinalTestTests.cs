using SmartSpare.Modules.Forecasting.Domain.Forecasting;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// The pre-registered final test (ML_REPORT 3.1, ADR 0034 amendments 7 and 9) on synthetic series: the best single method per
/// class, the class that gives it (origin 7, or origin 1 as the sensitivity), the "no history" group, the scoring masks, the
/// verdicts and the seeded paired bootstrap.
/// </summary>
public sealed class FinalTestTests
{
    // Origins 8, 10 (validation) and 12, 14 (test), horizon 2, season 2; 16 periods.
    private static readonly BacktestDesign Design = new([8, 10, 12, 14], 2, 2, 2);

    private static readonly List<ForecastMethodKind> Methods = [ForecastMethodKind.Naive, ForecastMethodKind.SeasonalNaive];

    // 1, 3, 1, 3, ...: the seasonal naive forecast is exact (RMSSE 0); the naive one scores sqrt(4 / 2 / 4) = 0.707.
    private static readonly double[] Seasonal = [.. Enumerable.Range(0, 16).Select(t => t % 2 == 0 ? 1.0 : 3.0)];

    // 1, 2, ..., 16: the naive forecast scores sqrt((1 + 4) / 2) = 1.581, the seasonal naive one 2.
    private static readonly double[] Ramp = [.. Enumerable.Range(1, 16).Select(t => (double)t)];

    private static (List<SeriesResult> Series, List<IReadOnlyList<double>> Values) Build(params (double[] Values, DemandClass?[] Classes)[] rows)
    {
        var series = rows.Select((r, i) => new SeriesResult(1, i, DemandClass.Intermittent, RollingOrigin.Run(r.Values, Design, Methods), r.Classes)).ToList();
        return (series, rows.Select(r => (IReadOnlyList<double>)r.Values).ToList());
    }

    private static DemandClass?[] Always(DemandClass? demandClass) => [demandClass, demandClass, demandClass, demandClass];

    [Fact]
    public void The_best_single_method_is_chosen_per_class_on_validation_and_over_all_classes()
    {
        // Intermittent: three ramps and one seasonal series, naive 1.36 against seasonal naive 1.5; lumpy: seasonal only.
        var (series, _) = Build(
            (Ramp, Always(DemandClass.Intermittent)), (Ramp, Always(DemandClass.Intermittent)), (Ramp, Always(DemandClass.Intermittent)),
            (Seasonal, Always(DemandClass.Intermittent)), (Seasonal, Always(DemandClass.Lumpy)), (Seasonal, Always(DemandClass.Lumpy)));

        var (perClass, overall) = FinalTest.SingleMethods(series, Methods);

        perClass[DemandClass.Intermittent].ShouldBe(ForecastMethodKind.Naive);
        perClass[DemandClass.Lumpy].ShouldBe(ForecastMethodKind.SeasonalNaive);
        overall.ShouldBe(ForecastMethodKind.SeasonalNaive, "over all six series: seasonal naive (1.00) beats naive (1.14)");
    }

    [Fact]
    public void Each_series_is_compared_with_the_method_of_its_class_at_the_first_test_origin_and_the_sensitivity_uses_origin_1()
    {
        // The last series was intermittent at origins 1-2 and is lumpy from origin 7 (the first test origin) on. On validation
        // intermittent holds four ramps and two seasonal series: naive 1.29 against seasonal naive 1.33.
        var (series, values) = Build(
            (Ramp, Always(DemandClass.Intermittent)), (Ramp, Always(DemandClass.Intermittent)), (Ramp, Always(DemandClass.Intermittent)),
            (Ramp, Always(DemandClass.Intermittent)),
            (Seasonal, Always(DemandClass.Intermittent)), (Seasonal, Always(DemandClass.Lumpy)), (Seasonal, Always(DemandClass.Lumpy)),
            (Seasonal, [DemandClass.Intermittent, DemandClass.Intermittent, DemandClass.Lumpy, DemandClass.Lumpy]));

        var primary = FinalTest.Evaluate(series, values, Design, Methods, TestWeeks.Primary, SingleMethodBy.ClassAtTest);
        var sensitivity = FinalTest.Evaluate(series, values, Design, Methods, TestWeeks.Primary, SingleMethodBy.ClassAtValidation);

        // Primary: the changed series takes lumpy's seasonal naive, which it also chose: no difference for it.
        var lumpy = primary.Selection.Single(s => s.Group == "LUMPY");
        lumpy.Series.ShouldBe(3);
        lumpy.Delta.Estimate.ShouldBe(0, 1e-12);
        // Sensitivity: by its origin-1 class it takes intermittent's naive, so its choice beats the single method by 0.707.
        var lumpyByOrigin1 = sensitivity.Selection.Single(s => s.Group == "LUMPY");
        lumpyByOrigin1.SingleRmsse.ShouldBeGreaterThan(lumpy.SingleRmsse);
        lumpyByOrigin1.Delta.Estimate.ShouldBe(-Math.Sqrt(0.5) / 3, 1e-9);
        // Intermittent in both: the seasonal series chose its own method and beats naive; the ramps chose naive.
        primary.Selection.Single(s => s.Group == "INTERMITTENT").Delta.Estimate.ShouldBe(-Math.Sqrt(0.5) / 5, 1e-9);
        primary.SeriesPerClass[DemandClass.Lumpy].ShouldBe(3);
    }

    [Fact]
    public void Series_without_a_class_at_the_first_test_origin_are_reported_apart_and_left_out_of_the_primary_delta()
    {
        // Over the classified series seasonal naive is best (0.67 against naive 1.00).
        var (series, values) = Build(
            (Ramp, Always(DemandClass.Intermittent)), (Seasonal, Always(DemandClass.Lumpy)), (Seasonal, Always(DemandClass.Lumpy)),
            (Seasonal, Always(null)));

        var tables = FinalTest.Evaluate(series, values, Design, Methods, TestWeeks.Primary, SingleMethodBy.ClassAtTest);

        tables.NoHistory.ShouldBe(1);
        tables.Selection.Single(s => s.Group == FinalTest.AllClasses).Series.ShouldBe(3);
        var noHistory = tables.Selection.Single(s => s.Group == FinalTest.NoHistory);
        noHistory.Series.ShouldBe(1);
        noHistory.Delta.Estimate.ShouldBe(0, 1e-12, "it takes the best method over all classes, seasonal naive, which it also chose");
        tables.Bias.ShouldBeEmpty("the bias comparison needs the mean, TSB and SES, which these series did not run");
    }

    [Fact]
    public void The_model_served_group_holds_the_series_whose_chosen_method_uses_the_model()
    {
        var model = new Dictionary<ForecastMethodKind, Func<IReadOnlyList<double>, int, double[]>>
        {
            // A "model" that repeats the season exactly, so the seasonal series choose it.
            [ForecastMethodKind.FastTree] = (history, horizon) => [.. Enumerable.Range(0, horizon).Select(h => history[history.Count - 2 + (h % 2)])],
        };
        List<ForecastMethodKind> methods = [ForecastMethodKind.Naive, ForecastMethodKind.FastTree];
        var series = new List<SeriesResult>
        {
            new(1, 1, DemandClass.Lumpy, RollingOrigin.Run(Seasonal, Design, methods, extra: model), Always(DemandClass.Lumpy)),
            new(1, 2, DemandClass.Lumpy, RollingOrigin.Run(Ramp, Design, methods, extra: model), Always(DemandClass.Lumpy)),
        };

        var tables = FinalTest.Evaluate(series, [Seasonal, Ramp], Design, methods, TestWeeks.Primary, SingleMethodBy.ClassAtTest);

        tables.Selection.Single(s => s.Group == FinalTest.ModelServed).Series.ShouldBe(1);
    }

    [Fact]
    public void The_masks_score_the_same_forecasts_on_different_test_weeks()
    {
        // The ramp's last period jumps; leaving it unscored changes only the second test origin's score.
        var jump = Ramp.ToArray();
        jump[15] = 40;
        var design = Design with { Unscored = [15] };
        var series = new List<SeriesResult> { new(1, 1, DemandClass.Lumpy, RollingOrigin.Run(jump, design, Methods), Always(DemandClass.Lumpy)) };
        List<IReadOnlyList<double>> values = [jump];

        var primary = FinalTest.Rescored(series, values, design, TestWeeks.Primary)[0];
        var all = FinalTest.Rescored(series, values, design, TestWeeks.AllWeeks)[0];
        var clean = FinalTest.Rescored(series, values, design, TestWeeks.CleanWeeks)[0];

        primary.TestRmsse.ShouldBe(series[0].Backtest.TestRmsse);
        all.TestRmsse!.Value.ShouldBeGreaterThan(primary.TestRmsse!.Value);
        // Clean weeks: 12-14 (after the last validation target, 11, without the unscored 15): origin 12 in full, origin 14 on 14.
        Enumerable.Range(0, 16).Where(design.IsCleanTestPeriod).ToList().ShouldBe([12, 13, 14]);
        clean.Selected.ShouldBe(primary.Selected, "a mask never changes the choice");
    }

    [Fact]
    public void H2_compares_absolute_class_biases_and_H2a_checks_the_frozen_reference()
    {
        // The mean's biases average to 0, TSB's to +0.5: |0| - |0.5| = -0.5; a resample is at most |0.2| - |0.5| = -0.3.
        var interval = FinalTest.AbsoluteBiasInterval([0.2, -0.2], [0.5, 0.5]);
        interval.Estimate.ShouldBe(-0.5, 1e-12);
        interval.Upper.ShouldBeLessThan(0.0);

        var stability = new BiasStability(DemandClass.Intermittent, 2, -0.30, 0.5, 0.4, interval, interval, -0.259, true);
        stability.H2.ShouldBe(Verdict.Supported);
        stability.H2a.ShouldBe(Verdict.Supported);
        (stability with { VersusSes = new Interval(-0.1, -0.2, 0.05) }).H2.ShouldBe(Verdict.Inconclusive);
        (stability with { VersusSes = new Interval(0.1, 0.05, 0.2) }).H2.ShouldBe(Verdict.Contradicted);
        var lumpy = stability with { Class = DemandClass.Lumpy };
        FinalTest.H2Overall([stability, lumpy]).ShouldBe(Verdict.Supported);
        FinalTest.H2Overall([stability, lumpy with { VersusTsb = new Interval(-0.1, -0.2, 0.05) }]).ShouldBe(Verdict.Inconclusive);
        FinalTest.H2Overall([stability, lumpy with { VersusTsb = new Interval(0.1, 0.05, 0.2) }]).ShouldBe(Verdict.Contradicted);
        FinalTest.H2Overall([stability]).ShouldBe(Verdict.Inconclusive, "a judged class without series cannot support H2");
        (stability with { WithinReference = false }).H2a.ShouldBe(Verdict.NotSupported);
        FinalTest.H2aReference[DemandClass.Intermittent].ShouldBe(-0.259);
        FinalTest.H2aReference[DemandClass.Lumpy].ShouldBe(-0.018);
    }

    [Fact]
    public void H1_counts_as_supported_only_if_it_also_holds_on_the_clean_weeks()
    {
        var below = new Interval(-0.1, -0.2, -0.01);
        var across = new Interval(-0.05, -0.2, 0.1);
        var above = new Interval(0.1, 0.02, 0.2);

        FinalTest.H1Verdict(below, below).ShouldBe(Verdict.Supported);
        FinalTest.H1Verdict(below, across).ShouldBe(Verdict.NotRobustToOverlap);
        FinalTest.H1Verdict(across, below).ShouldBe(Verdict.Inconclusive);
        FinalTest.H1Verdict(above, below).ShouldBe(Verdict.Contradicted, "a result against the per-series choice stands as it is");
    }

    [Fact]
    public void The_bootstrap_is_seeded_paired_and_uses_percentiles_between_order_statistics()
    {
        double[] differences = [-0.3, -0.1, 0.0, 0.2, -0.4, -0.2, 0.1, -0.5];

        var first = FinalTest.MeanInterval(differences);
        var again = FinalTest.MeanInterval(differences);
        var otherSeed = FinalTest.MeanInterval(differences, seed: 7);

        again.ShouldBe(first, "the same seed draws the same resamples");
        otherSeed.ShouldNotBe(first);
        first.Estimate.ShouldBe(differences.Average(), 1e-12);
        first.Lower.ShouldBeLessThan(first.Estimate);
        first.Upper.ShouldBeGreaterThan(first.Estimate);
        FinalTest.MeanInterval([0.25, 0.25, 0.25]).ShouldBe(new Interval(0.25, 0.25, 0.25));
        FinalTest.Percentile([1, 2, 3, 4, 5], 0.25).ShouldBe(2);
        FinalTest.Percentile([1, 2, 3, 4, 5], 0.1).ShouldBe(1.4, 1e-12);
        new Interval(-0.1, -0.2, 0.0).BelowZero.ShouldBe(Verdict.Inconclusive, "an interval that reaches 0 contains it");
    }
}
