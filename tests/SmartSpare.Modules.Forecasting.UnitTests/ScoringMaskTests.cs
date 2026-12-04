using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// Weeks left out of scoring and H1's clean weeks (ADR 0034 amendment 7 points 3 and 4): the same forecasts, scored only on the
/// periods a mask keeps, for every method and at every origin.
/// </summary>
public sealed class ScoringMaskTests
{
    // Six origins, four validation (targets up to period 15), two test (16-17 and 18-19); horizon 2, period 2.
    private static readonly BacktestDesign Design = new([8, 10, 12, 14, 16, 18], 2, 2, 4);

    private static readonly double[] Alternating = [.. Enumerable.Range(0, 20).Select(t => t % 2 == 0 ? 1.0 : 3.0)];

    private static readonly ForecastMethodKind[] Methods = [ForecastMethodKind.Zero, ForecastMethodKind.Naive, ForecastMethodKind.SeasonalNaive];

    [Fact]
    public void Unscored_periods_are_left_out_for_every_method_and_the_rest_of_the_horizon_is_scored()
    {
        // A spike in the last period: scored, it dominates the last origin's errors; unscored, it is gone.
        double[] spiked = [.. Alternating.Take(19), 40];
        var masked = Design with { Unscored = [19] };

        var all = RollingOrigin.Run(spiked, Design, Methods);
        var without = RollingOrigin.Run(spiked, masked, Methods);

        foreach (var method in Methods)
        {
            var last = without.Results.Single(r => r.Method == method && r.OriginNumber == 5);
            last.Score.ShouldBe(Accuracy.Score(spiked.Take(18).ToList(), [spiked[18]], [last.Forecast[0]]),
                $"{method}: origin 5 is scored on its first step only");
            all.Results.Single(r => r.Method == method && r.OriginNumber == 5).Score.ShouldNotBe(last.Score);
        }

        without.Results.Where(r => r.OriginNumber < 5).Select(r => r.Score)
            .ShouldBe(all.Results.Where(r => r.OriginNumber < 5).Select(r => r.Score), "no other origin forecasts period 19");
        without.Selected.ShouldBe(all.Selected, "the choice is made on validation, which the mask does not touch");
        without.ValidationRmsse.ShouldBe(all.ValidationRmsse);
    }

    [Fact]
    public void The_clean_test_periods_are_those_no_validation_origin_forecast_and_the_mask_keeps()
    {
        var weekly = BacktestDesign.Weekly with { Unscored = [102, 103] };

        Enumerable.Range(0, 104).Where(weekly.IsCleanTestPeriod).ShouldBe([96, 97, 98, 99, 100, 101],
            "validation targets end at week 95 (origin 84 + 11); weeks 102-103 are not scored");
        Enumerable.Range(0, 20).Where(Design.IsCleanTestPeriod).ShouldBe([16, 17, 18, 19]);
        weekly.IsScored(101).ShouldBeTrue();
        weekly.IsScored(102).ShouldBeFalse();
    }

    [Fact]
    public void Rescoring_on_the_clean_weeks_keeps_the_choice_and_scores_the_test_origins_on_those_weeks_only()
    {
        double[] series = [.. Alternating.Take(16), 9, 0, 9, 0];
        var design = Design with { Unscored = [19] };
        var backtest = RollingOrigin.Run(series, design, Methods);

        var clean = RollingOrigin.Rescore(backtest, series, p => design.IsCleanTestPeriod(p) && p < 18);

        clean.Selected.ShouldBe(backtest.Selected);
        clean.ValidationRmsse.ShouldBeNull("no validation origin forecasts a clean week");
        var origin4 = clean.Results.Single(r => r.Method == clean.Selected && r.OriginNumber == 4);
        origin4.Score.ShouldBe(Accuracy.Score(series.Take(16).ToList(), series.Skip(16).Take(2).ToList(), origin4.Forecast));
        clean.Results.Where(r => r.OriginNumber == 5).ShouldAllBe(r => r.Score.Rmsse == null, "periods 18-19 are left out here");
        clean.TestRmsse.ShouldBe(origin4.Score.Rmsse);
        BacktestSummary.ByClass([new SeriesResult(1, 1, DemandClass.Smooth, clean)], Methods)
            .Where(s => s.Set == OriginSet.Test).ShouldAllBe(s => s.SeriesCount == 1, "the clean-weeks counts per class come from the same summary");
    }

    [Fact]
    public void A_score_with_no_kept_step_is_no_score()
    {
        var score = RollingOrigin.ScoreOn(Alternating.Take(10).ToList(), [1, 3], [1, 3], origin: 10, _ => false);

        score.Rmsse.ShouldBeNull();
        score.Mase.ShouldBeNull();
        score.Bias.ShouldBeNull();
    }

    [Fact]
    public void Unscored_weeks_must_be_week_starts_inside_the_training_window()
    {
        var window = new TrainingWindow(new DateOnly(2024, 12, 2), 104);

        ModelTrainer.UnscoredPeriods(window, [new DateOnly(2026, 11, 16), new DateOnly(2026, 11, 23)]).ShouldBe([102, 103]);
        ModelTrainer.UnscoredPeriods(window, null).ShouldBeEmpty();
        Should.Throw<ArgumentException>(() => ModelTrainer.UnscoredPeriods(window, [new DateOnly(2026, 11, 17)]));
        Should.Throw<ArgumentException>(() => ModelTrainer.UnscoredPeriods(window, [new DateOnly(2026, 11, 30)]));
    }
}
