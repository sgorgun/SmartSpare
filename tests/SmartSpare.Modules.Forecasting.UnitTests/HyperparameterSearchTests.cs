using SmartSpare.Modules.Forecasting.Domain.Forecasting;

namespace SmartSpare.Modules.Forecasting;

/// <summary>The seeded random search of STAGE_8_PLAN 15.1.</summary>
public sealed class HyperparameterSearchTests
{
    private static readonly HyperparameterSet Start = new(300, 31, 20, 0.05, 1.5);

    [Fact]
    public void Trial_zero_is_the_starting_set_and_the_others_lie_in_their_ranges()
    {
        var trials = HyperparameterSearch.Trials(Start, 24, seed: 2026);

        trials.Count.ShouldBe(24);
        trials[0].ShouldBe(Start);
        trials.Skip(1).ShouldAllBe(t => t.Trees >= 100 && t.Trees <= 600 && t.Trees % 50 == 0
                                        && t.Leaves >= 8 && t.Leaves <= 64 && t.MinExamplesPerLeaf >= 5 && t.MinExamplesPerLeaf <= 50
                                        && t.LearningRate >= 0.02 && t.LearningRate <= 0.2 && t.TweediePower >= 1.1 && t.TweediePower <= 1.9);
        trials.Skip(1).Count(t => t.LearningRate < 0.0632).ShouldBeGreaterThan(5, "a log scale draws about half the rates below the geometric mean 0.063");
    }

    [Fact]
    public void The_same_seed_draws_the_same_trials_and_another_seed_others()
    {
        HyperparameterSearch.Trials(Start, 10, 7).ShouldBe(HyperparameterSearch.Trials(Start, 10, 7));
        HyperparameterSearch.Trials(Start, 10, 8).Skip(1).ShouldNotBe(HyperparameterSearch.Trials(Start, 10, 7).Skip(1));
        HyperparameterSearch.Trials(Start, 1, 7).ShouldHaveSingleItem().ShouldBe(Start);
        Should.Throw<ArgumentOutOfRangeException>(() => HyperparameterSearch.Trials(Start, 0, 7));
    }

    [Fact]
    public void The_chosen_trial_has_the_lowest_validation_rmsse_and_ties_go_to_fewer_trees()
    {
        TrialScore[] scores =
        [
            new(0, Start, 0.62, 1.1),
            new(1, Start with { Trees = 500 }, 0.60, 1.0),
            new(2, Start with { Trees = 150 }, 0.60, 1.2),
            new(3, Start with { Trees = 150 }, 0.60, 1.2),
        ];

        HyperparameterSearch.Choose(scores).Trial.ShouldBe(2, "fewer trees, then the earlier trial");
        HyperparameterSearch.Choose([scores[0]]).Trial.ShouldBe(0);
        Should.Throw<ArgumentException>(() => HyperparameterSearch.Choose([]));
    }

    [Fact]
    public void The_overall_score_weights_each_class_by_its_series()
    {
        MethodScore[] classes =
        [
            new(DemandClass.Intermittent, ForecastMethodKind.FastTree, OriginSet.Validation, 3, 0.6, 1.0, 0.1),
            new(DemandClass.Lumpy, ForecastMethodKind.FastTree, OriginSet.Validation, 1, 1.0, 2.0, 0.0),
        ];

        HyperparameterSearch.Overall(classes).ShouldBe((0.7, 1.25));
        double.IsNaN(HyperparameterSearch.Overall([]).Rmsse).ShouldBeTrue();
    }
}
