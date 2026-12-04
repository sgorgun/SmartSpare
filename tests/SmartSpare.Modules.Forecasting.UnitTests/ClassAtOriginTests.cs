using SmartSpare.Modules.Forecasting.Domain.Forecasting;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// The demand class at each origin (ADR 0034 amendment 7, finding F11): a class is computed only from the periods before the
/// origin it is used at (R1), what is scored is grouped by the class at its set's first origin (R2), and a series without demand
/// before that origin is in no class's figure.
/// </summary>
public sealed class ClassAtOriginTests
{
    // Six origins, four of them validation (0-3; the gate chooses on 0-1 and scores 2-3), two test (4-5); horizon 2, period 2.
    private static readonly BacktestDesign Design = new([8, 10, 12, 14, 16, 18], 2, 2, 4);

    private static readonly double[] Alternating = [.. Enumerable.Range(0, 20).Select(t => t % 2 == 0 ? 1.0 : 3.0)];

    // No demand before period 8, then one unit every other period: intermittent from origin 10 on.
    private static readonly double[] Late = [0, 0, 0, 0, 0, 0, 0, 0, 1, 0, 1, 0, 1, 0, 1, 0, 1, 0, 1, 0];

    [Fact]
    public void A_class_at_an_origin_reads_only_the_periods_before_it()
    {
        // The same history up to period 12, then large irregular sizes: lumpy by origin 18.
        double[] changed = [.. Late.Take(12), 9, 0, 1, 0, 7, 0, 1, 0];

        var before = DemandClassifier.ClassesAt(Late, Design.Origins);
        var after = DemandClassifier.ClassesAt(changed, Design.Origins);

        before[0].ShouldBeNull("no demand before origin 8: no class yet");
        before[1].ShouldBe(DemandClass.Intermittent);
        after.Take(3).ShouldBe(before.Take(3), "the periods from 12 on never reach the classes at origins 8, 10 and 12");
        after[5].ShouldBe(DemandClass.Lumpy, "the class at a later origin does see them");
        before[5].ShouldBe(DemandClass.Intermittent);
    }

    [Fact]
    public void The_features_at_an_origin_do_not_move_when_the_periods_after_it_change()
    {
        double[] changed = [.. Late.Take(12), 9, 0, 1, 0, 7, 0, 1, 0];
        const int origin = 12;
        var number = Design.Origins.ToList().IndexOf(origin);

        List<FeatureVector> Rows(double[] series)
        {
            var context = new SeriesContext("VLN", "OIL_FILTER", "JD", DemandClassifier.ClassesAt(series, Design.Origins)[number], 0);
            return FeatureBuilder.ForecastRows(0, series, context, origin, Design.Horizon, Design.SeasonalPeriod);
        }

        Rows(changed).ShouldBe(Rows(Late), "the class feature and every other feature come from the periods before the origin");
        Rows(Late)[0].DemandClass.ShouldBe("INTERMITTENT");
        FeatureBuilder.ForecastRows(0, Late, new SeriesContext("VLN", "OIL_FILTER", "JD", DemandClassifier.ClassesAt(Late, Design.Origins)[0], 0), 8, 2, 2)[0]
            .DemandClass.ShouldBe("NONE", "no demand yet at origin 8");
    }

    [Fact]
    public void The_choice_and_its_validation_class_do_not_move_when_the_test_periods_change()
    {
        // Validation targets end at period 15 (origin 14 + horizon 2); everything from 16 on is test only.
        double[] changed = [.. Alternating.Take(16), 9, 0, 9, 0];
        ForecastMethodKind[] methods = [ForecastMethodKind.Zero, ForecastMethodKind.Ma3, ForecastMethodKind.SeasonalNaive];

        SeriesResult Result(double[] series) => new(1, 1, DemandClass.Smooth, RollingOrigin.Run(series, Design, methods),
            DemandClassifier.ClassesAt(series, Design.Origins));

        var original = Result(Alternating);
        var moved = Result(changed);

        moved.Backtest.Selected.ShouldBe(original.Backtest.Selected);
        moved.Backtest.ValidationRmsse.ShouldBe(original.Backtest.ValidationRmsse);
        moved.ClassFor(OriginSet.Validation).ShouldBe(original.ClassFor(OriginSet.Validation));
        moved.ClassFor(OriginSet.Test).ShouldBe(original.ClassFor(OriginSet.Test), "the test class is as of origin 16, before the change");
    }

    [Fact]
    public void Scores_are_grouped_by_the_class_at_the_first_origin_of_their_set_and_a_series_without_one_is_left_out()
    {
        ForecastMethodKind[] methods = [ForecastMethodKind.Zero, ForecastMethodKind.SeasonalNaive];
        var noHistoryAtFirst = new SeriesResult(1, 1, DemandClass.Lumpy, RollingOrigin.Run(Alternating, Design, methods),
            [null, DemandClass.Intermittent, DemandClass.Intermittent, DemandClass.Intermittent, DemandClass.Lumpy, DemandClass.Lumpy]);
        var changesClass = new SeriesResult(2, 2, DemandClass.Smooth, RollingOrigin.Run(Alternating, Design, methods),
            [DemandClass.Smooth, DemandClass.Smooth, DemandClass.Smooth, DemandClass.Smooth, DemandClass.Erratic, DemandClass.Erratic]);

        var scores = BacktestSummary.ByClass([noHistoryAtFirst, changesClass], methods);

        scores.Where(s => s.Set == OriginSet.Validation).Select(s => s.Class).Distinct().ToList().ShouldBe([DemandClass.Smooth],
            "validation groups by the class at origin 0; the series without one there is in no class");
        scores.Where(s => s.Set == OriginSet.Test).Select(s => s.Class).Distinct().Order().ToList().ShouldBe([DemandClass.Erratic, DemandClass.Lumpy],
            "test groups by the class at the first test origin");
        scores.ShouldAllBe(s => s.SeriesCount == 1);
        BacktestSummary.ByOrigin([noHistoryAtFirst, changesClass], methods)
            .Where(o => o.Set == OriginSet.Validation).ShouldAllBe(o => o.Class == DemandClass.Smooth);
    }

    [Fact]
    public void The_gate_groups_by_the_class_at_its_first_scoring_origin_and_counts_the_series_without_history()
    {
        ForecastMethodKind[] methods = [ForecastMethodKind.Zero, ForecastMethodKind.Ma3, ForecastMethodKind.SeasonalNaive];
        var noHistory = new SeriesResult(1, 1, DemandClass.Smooth, RollingOrigin.Run(Alternating, Design, methods),
            [null, null, null, null, DemandClass.Smooth, DemandClass.Smooth]);
        var becomesSmooth = new SeriesResult(2, 2, DemandClass.Lumpy, RollingOrigin.Run(Alternating, Design, methods),
            [DemandClass.Lumpy, DemandClass.Lumpy, DemandClass.Smooth, DemandClass.Smooth, DemandClass.Smooth, DemandClass.Smooth]);

        var evaluation = PolicyGate.Evaluate([noHistory, becomesSmooth], [Alternating, Alternating], Design, methods);

        var smooth = evaluation.Classes.ShouldHaveSingleItem();
        smooth.Class.ShouldBe(DemandClass.Smooth, "the class at origin 2, the first scoring origin, not the serving class");
        smooth.SeriesCount.ShouldBe(1);
        evaluation.NoHistory.ShouldBe(1);
        evaluation.Nested.ShouldAllBe(n => n.Class == DemandClass.Smooth && n.SeriesCount == 1);
        evaluation.Fallbacks.Count.ShouldBe(2, "every series still gets a fallback to serve");
    }

    [Fact]
    public void A_short_series_without_a_class_at_the_first_validation_origin_takes_the_best_method_over_all_classes()
    {
        ForecastMethodKind[] methods = [ForecastMethodKind.Zero, ForecastMethodKind.SeasonalNaive];
        double[] shortHistory = [0, 0, 0, 0, 0, 0, 1, 3, .. Alternating.Skip(8)];
        RollingOrigin.HasEnoughHistory(shortHistory, Design).ShouldBeFalse();
        var chooser = new SeriesResult(1, 1, DemandClass.Smooth, RollingOrigin.Run(Alternating, Design, methods));
        var unclassified = new SeriesResult(2, 2, DemandClass.Smooth, RollingOrigin.Run(shortHistory, Design, methods),
            [null, DemandClass.Smooth, DemandClass.Smooth, DemandClass.Smooth, DemandClass.Smooth, DemandClass.Smooth]);

        var results = BacktestSummary.WithClassFallback([chooser, unclassified], [Alternating, shortHistory], Design, methods);

        results[1].Backtest.SelectedByClassFallback.ShouldBeTrue();
        results[1].Backtest.Selected.ShouldBe(ForecastMethodKind.SeasonalNaive, "the best on validation over every class");
        results[0].ShouldBe(chooser, "a series that can choose keeps its own choice");
    }
}
