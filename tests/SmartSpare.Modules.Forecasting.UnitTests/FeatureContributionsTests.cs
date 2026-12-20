using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// The local explanation of the model (ML_REPORT 8): ML.NET's feature contributions read from a trained model, on a small
/// synthetic slice (the E1 figures come from the evaluation job).
/// </summary>
public sealed class FeatureContributionsTests
{
    private static readonly SeriesContext Context = new("VLN", "OIL_FILTER", "JD", DemandClass.Intermittent, 0);

    [Fact]
    public void Each_forecast_is_explained_by_every_feature_the_model_reads_with_the_forecast_the_model_gives()
    {
        var (model, rows) = TrainedSlice();

        var explained = FeatureContributions.Explain(model, rows);

        var predicted = FastTreeModel.Predict(model, rows);
        explained.Count.ShouldBe(rows.Count);
        for (var k = 0; k < rows.Count; k++)
        {
            explained[k].Forecast.ShouldBe(predicted[k], 1e-6, "the explanation is of the model's own forecast");
            explained[k].RawScore.ShouldBe(Math.Log(predicted[k]), 1e-5, "the Tweedie model's forecast is the exponential of its raw score");
            explained[k].Horizon.ShouldBe(rows[k].Horizon);
            explained[k].Contributions.Select(c => c.Feature).Order(StringComparer.Ordinal)
                .ShouldBe(FeatureImportance.Features.Select(f => f.Name).Order(StringComparer.Ordinal), "the same feature names as the permutation importance");
            explained[k].Contributions.Select(c => Math.Abs(c.Contribution)).ShouldBeInOrder(SortDirection.Descending);
        }
    }

    [Fact]
    public void A_feature_the_training_never_varied_contributes_nothing_and_the_same_model_gives_the_same_contributions()
    {
        var (model, rows) = TrainedSlice();

        var first = FeatureContributions.Explain(model, rows);
        var second = FeatureContributions.Explain(model, rows);

        foreach (var row in first)
        {
            row.Contributions.Single(c => c.Feature == "Brand").Contribution.ShouldBe(0, "every training row has the same brand, so no tree splits on it");
            row.Contributions.Single(c => c.Feature == "Category").Contribution.ShouldBe(0);
        }

        second.SelectMany(r => r.Contributions).ShouldBe(first.SelectMany(r => r.Contributions), "deterministic, so the CI job can reproduce it exactly");
        first.Any(r => r.Contributions.Any(c => c.Feature == "Hub" && c.Contribution != 0)).ShouldBeTrue("the two hubs differ, so the hub can matter");
    }

    [Theory]
    [InlineData("HubEncoded.VLN", "Hub")]
    [InlineData("DemandClassEncoded.LUMPY", "DemandClass")]
    [InlineData("SeasonSin", "SeasonPosition")]
    [InlineData("SeasonCos", "SeasonPosition")]
    [InlineData("Lag13", "Lag13")]
    public void A_slot_of_the_feature_vector_belongs_to_the_feature_the_planner_knows(string slot, string feature) =>
        FeatureContributions.Feature(slot).ShouldBe(feature);

    [Fact]
    public void The_summary_ranks_the_features_of_each_group_by_the_mean_size_of_their_contributions()
    {
        RowExplanation Row(double hub, double lag) => new(0, 1, 1, 0, [new("Hub", hub), new("Lag1", lag)]);
        IReadOnlyList<RowExplanation> rows = [Row(0.5, -0.1), Row(-0.3, 0.1), Row(0.1, 2.0)];

        var summary = FeatureContributions.Summarise(rows, k => k < 2 ? "A" : "B");

        summary["A"].Select(s => s.Feature).ShouldBe(["Hub", "Lag1"]);
        summary["A"][0].MeanAbsolute.ShouldBe(0.4, 1e-12);
        summary["A"][0].Mean.ShouldBe(0.1, 1e-12, "the sign is kept in the mean: it raises the forecasts on average");
        summary["A"][1].Mean.ShouldBe(0, 1e-12);
        summary["A"][0].Rows.ShouldBe(2);
        summary["B"].Select(s => s.Feature).ShouldBe(["Lag1", "Hub"]);
    }

    [Fact]
    public void The_showcase_is_the_busiest_series_of_each_class_with_ties_to_the_lower_hub_and_key()
    {
        SeriesResult Series(short hub, long key, DemandClass demandClass) =>
            new(hub, key, demandClass, new SeriesBacktest([], null, false, null, null, null, null));
        IReadOnlyList<SeriesResult> series =
        [
            Series(2, 10, DemandClass.Lumpy), Series(1, 11, DemandClass.Lumpy), Series(1, 12, DemandClass.Intermittent),
            Series(1, 13, DemandClass.Intermittent), Series(3, 14, DemandClass.Lumpy),
        ];
        IReadOnlyList<IReadOnlyList<double>> values = [[5, 5], [0, 10], [1, 0], [0, 3], [1, 1]];

        var showcase = FeatureContributions.Showcase(series, values);

        showcase.ShouldBe([3, 1], "one per class in the class order; lumpy's tie of 10 goes to hub 1");
    }

    private static (byte[] Model, List<FeatureVector> Rows) TrainedSlice()
    {
        var random = new Random(42);
        var series = Enumerable.Range(0, 30).Select(_ => (IReadOnlyList<double>)Enumerable.Range(0, 80)
            .Select(_ => random.NextDouble() < 0.35 ? random.Next(1, 7) : 0.0).ToArray()).ToList();
        var contexts = series.Select((_, i) => Context with { Hub = i % 2 == 0 ? "VLN" : "KLP" }).ToList();
        var model = FastTreeModel.Train(FeatureBuilder.TrainingRows(series, contexts, 68, 12, 52, 2026), FastTreeSettings.Default with { Trees = 40 });
        var rows = Enumerable.Range(0, 4).SelectMany(s => FeatureBuilder.ForecastRows(s, series[s], contexts[s], 68, 12, 52)).ToList();
        return (model.Content, rows);
    }
}
