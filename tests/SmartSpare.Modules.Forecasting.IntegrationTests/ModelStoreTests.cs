using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// Trained models in the database (ADR 0034 amendment 4, STAGE_8_PLAN 15.8): a stored model loads byte for byte; one that is
/// missing or fails its hash check is never loaded. PostgreSQL 17 migrated by the runner; the model is trained on a tiny slice.
/// </summary>
[Trait("Category", "Integration")]
[Collection(ForecastingDatabaseGroup.Name)]
public sealed class ModelStoreTests(ForecastingDatabaseFixture database)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_stored_model_loads_and_a_missing_or_altered_one_is_refused()
    {
        var version = await database.ScalarAsync<int>(
            """
            INSERT INTO forecast.ml_model_version (algorithm, version_label, status, training_from, training_to, holdout_from, holdout_to)
            VALUES ('fasttree', 'v9.9', 'training', DATE '2024-01-01', DATE '2025-06-30', DATE '2025-07-01', DATE '2025-09-30')
            RETURNING id
            """);
        var model = TinyModel(seed: 1);

        await using (var context = database.CreateContext())
        {
            (await Should.ThrowAsync<ModelArtifactException>(() => new DatabaseModelStore(context).LoadAsync(version, Ct))).Message.ShouldContain("no stored model");
            new DatabaseModelStore(context).Add(version, model);
            await context.SaveChangesAsync(Ct);
        }

        await using (var context = database.CreateContext())
        {
            (await new DatabaseModelStore(context).LoadAsync(version, Ct)).ShouldBe(model.Content, "byte for byte");
            (await database.ScalarAsync<int>($"SELECT size_bytes FROM forecast.ml_model_artifact WHERE model_version_id = {version}")).ShouldBe(model.Content.Length);
        }

        var other = TinyModel(seed: 3);
        await database.ExecuteAsync("UPDATE forecast.ml_model_artifact SET content = @content, size_bytes = @size WHERE model_version_id = @id",
            ("id", version), ("content", other.Content), ("size", other.Content.Length));

        await using (var context = database.CreateContext())
        {
            (await Should.ThrowAsync<ModelArtifactException>(() => new DatabaseModelStore(context).LoadAsync(version, Ct))).Message.ShouldContain("fails its hash check");
        }

        await database.ExecuteAsync("DELETE FROM forecast.ml_model_version WHERE id = @id", ("id", version));
        (await database.ScalarAsync<long>($"SELECT count(*) FROM forecast.ml_model_artifact WHERE model_version_id = {version}")).ShouldBe(0, "the file goes with its version");
    }

    private static TrainedModel TinyModel(int seed)
    {
        var random = new Random(seed);
        var series = Enumerable.Range(0, 6)
            .Select(_ => (IReadOnlyList<double>)Enumerable.Range(0, 40).Select(_ => random.NextDouble() < 0.4 ? random.Next(1, 5) : 0.0).ToArray())
            .ToList();
        var contexts = series.Select(_ => new SeriesContext("VLN", "OIL_FILTER", "JD", DemandClass.Intermittent, 0)).ToList();
        return FastTreeModel.Train(FeatureBuilder.TrainingRows(series, contexts, 36, 4, 12, seed),
            FastTreeSettings.Default with { Trees = 10, MinExamplesPerLeaf = 2, Seed = seed });
    }
}
