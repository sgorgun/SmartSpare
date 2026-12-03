using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;

namespace SmartSpare.Modules.Forecasting;

/// <summary>The reproducibility record (STAGE_8_PLAN 15.7) and permutation feature importance (15.3), on small synthetic data.</summary>
public sealed class ReproducibilityTests
{
    private static readonly TrainingWindow Window = new(new DateOnly(2024, 12, 2), 4);

    private static List<TrainingSeries> Data() =>
    [
        new(1, 10, "VLN", "JD", "OIL_FILTER", [0, 2, 0, 1]),
        new(1, 11, "VLN", "JD", "BELTS", [3, 0, 0, 0.5]),
    ];

    [Fact]
    public void The_commit_is_read_from_the_informational_version_and_only_when_it_is_a_hash()
    {
        Reproducibility.CommitOf("1.0.0+1c7905715ac51ec91075a71303a1f24d2c7db14c").ShouldBe("1c7905715ac51ec91075a71303a1f24d2c7db14c");
        Reproducibility.CommitOf("1.0.0+abc1234").ShouldBe("abc1234");
        Reproducibility.CommitOf("1.0.0").ShouldBeNull("a build without git history");
        Reproducibility.CommitOf("1.0.0+local-build").ShouldBeNull();
        Reproducibility.CommitOf((string?)null).ShouldBeNull();
        Reproducibility.CommitOf(typeof(Reproducibility).Assembly).ShouldBe(Reproducibility.GitCommit);
    }

    [Fact]
    public void The_data_hash_changes_with_any_value_the_window_or_the_demand_keys_and_only_then()
    {
        var hash = Reproducibility.DataHash(Data(), Window, 7);

        hash.Length.ShouldBe(64);
        Reproducibility.DataHash(Data(), Window, 7).ShouldBe(hash, "the same snapshot, the same hash");
        var changed = Data();
        changed[1].Weekly[3] = 0.25;
        Reproducibility.DataHash(changed, Window, 7).ShouldNotBe(hash, "one changed week");
        Reproducibility.DataHash(Data(), Window, 8).ShouldNotBe(hash, "another revision of the demand keys");
        Reproducibility.DataHash(Data(), Window with { FirstWeek = Window.FirstWeek.AddDays(7) }, 7).ShouldNotBe(hash);
        Reproducibility.DataHash([.. Data().Select(s => s with { Category = "UNKNOWN" })], Window, 7).ShouldNotBe(hash, "a descriptor");
    }

    [Fact]
    public void Shuffling_the_feature_the_target_follows_raises_the_error_most_and_the_same_seed_gives_the_same_scores()
    {
        var random = new Random(3);
        var context = new SeriesContext("VLN", "OIL_FILTER", "JD", DemandClass.Smooth, 0);
        var rows = Enumerable.Range(0, 400).Select(k =>
        {
            var lag1 = (float)random.Next(0, 10);
            return FeatureBuilder.Row(k, [.. Enumerable.Repeat(1.0, 20)], context, 14, 1, 52, 0) with
            {
                Lag1 = lag1,
                Mean13 = (float)random.NextDouble(),
                Label = lag1 * 2,
            };
        }).ToList();
        var model = FastTreeModel.Train(rows, FastTreeSettings.Default with { Trees = 100, MinExamplesPerLeaf = 5, LearningRate = 0.2 });
        var actual = rows.Select(r => (double)r.Label).ToList();

        var scores = FeatureImportance.Compute(model.Content, rows, actual, k => k % 2 == 0 ? "even" : "odd", seed: 9);

        scores.Keys.Order().ShouldBe(["even", "odd"]);
        scores["even"][0].Feature.ShouldBe("Lag1", "the target is twice Lag1");
        scores["even"][0].RmseIncrease.ShouldBeGreaterThan(1);
        scores["even"].Single(s => s.Feature == "Hub").RmseIncrease.ShouldBe(0, 1e-9, "a constant feature cannot matter");
        scores["even"].Count.ShouldBe(FeatureImportance.Features.Count);
        FeatureImportance.Compute(model.Content, rows, actual, k => k % 2 == 0 ? "even" : "odd", seed: 9)["odd"]
            .ShouldBe(scores["odd"], "the same model, rows and seed give the same importance");
    }

    [Fact]
    public void A_group_is_shuffled_as_a_whole_and_the_group_holding_the_target_feature_ranks_first()
    {
        var random = new Random(4);
        var context = new SeriesContext("VLN", "OIL_FILTER", "JD", DemandClass.Smooth, 0);
        var rows = Enumerable.Range(0, 400).Select(k =>
        {
            var lag1 = (float)random.Next(0, 10);
            return FeatureBuilder.Row(k, [.. Enumerable.Repeat(1.0, 20)], context, 14, 1, 52, 0) with { Lag1 = lag1, Mean4 = lag1, Label = lag1 * 2 };
        }).ToList();
        var model = FastTreeModel.Train(rows, FastTreeSettings.Default with { Trees = 100, MinExamplesPerLeaf = 5, LearningRate = 0.2 });
        var actual = rows.Select(r => (double)r.Label).ToList();

        var groups = FeatureImportance.ComputeGroups(model.Content, rows, actual, _ => "all", seed: 9)["all"];

        groups.Select(g => g.Feature).Order(StringComparer.Ordinal)
            .ShouldBe(FeatureImportance.Groups.Select(g => g.Name).Order(StringComparer.Ordinal));
        groups[0].Feature.ShouldBe("RecentHistory", "Lag1 and its copy Mean4 are shuffled together, so neither hides the other");
        groups.Single(g => g.Feature == "Category").RmseIncrease.ShouldBe(0, 1e-9, "a constant feature cannot matter");
        FeatureImportance.ComputeGroups(model.Content, rows, actual, _ => "all", seed: 9)["all"].ShouldBe(groups, "the same seed, the same scores");
    }

    [Fact]
    public void Every_group_names_features_the_model_reads()
    {
        var features = FeatureImportance.Features.Select(f => f.Name).ToHashSet(StringComparer.Ordinal);

        FeatureImportance.Groups.SelectMany(g => g.Features).ShouldAllBe(f => features.Contains(f));
        FeatureImportance.Groups.SelectMany(g => g.Features).ShouldBeUnique("a feature belongs to one group at most");
    }
}
