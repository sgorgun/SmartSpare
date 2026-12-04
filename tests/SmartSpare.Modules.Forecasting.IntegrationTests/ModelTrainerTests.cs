using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;
using SmartSpare.Modules.Forecasting.Infrastructure.Tracking;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// The training job end to end on a small slice (STAGE_8_PLAN 3.2, 4; ADR 0034 amendment 4): series from Forecasting's demand
/// copy, the backtest of the baselines and the model, one version per class with its model file, the benchmark rows of
/// validation and test, the series' choices, promotion on validation and reproducibility. The 2,000-SKU backtest runs only in
/// its own CI job.
/// </summary>
[Trait("Category", "Integration")]
[Collection(ForecastingDatabaseGroup.Name)]
public sealed class ModelTrainerTests(ForecastingDatabaseFixture database) : IAsyncLifetime
{
    /// <summary>Monday 7 December 2026: the training window is the 104 weeks before it.</summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 6, 0, 0, TimeSpan.Zero);

    private static readonly FastTreeSettings Small = FastTreeSettings.Default with { Trees = 20, MinExamplesPerLeaf = 5 };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var window = TrainingWindow.EndingBefore(Now);
        await database.ExecuteAsync(
            """
            DELETE FROM forecast.ml_model_version;
            DELETE FROM forecast.demand_week_copy; DELETE FROM forecast.demand_week_revision;
            INSERT INTO forecast.warehouse_copy (warehouse_id, code, name, is_central_hub, is_archived, source_occurred_at)
            VALUES (91, 'TA', 'Test hub A', false, false, now()), (92, 'TB', 'Test hub B', false, false, now())
            ON CONFLICT (warehouse_id) DO NOTHING;
            """);

        // 2 hubs x 8 parts x 104 weeks: four intermittent parts (about one week in three) and four steadier ones, seeded.
        var random = new Random(11);
        for (var week = 0; week < window.Weeks; week++)
        {
            var parts = new List<long>();
            var sale = new List<decimal>();
            foreach (var part in Enumerable.Range(1, 8))
            {
                var p = part <= 4 ? 0.3 : 0.8;
                if (random.NextDouble() < p)
                {
                    parts.Add(-9000 - part);
                    sale.Add(random.Next(1, part <= 4 ? 4 : 9));
                }
            }

            foreach (var hub in new short[] { 91, 92 })
            {
                await database.ExecuteAsync(
                    "SELECT forecast.apply_demand_week(@hub, @week, 1, @parts, @sale, @zero, @zero)",
                    ("hub", hub), ("week", window.WeekStart(week)), ("parts", parts.ToArray()), ("sale", sale.ToArray()),
                    ("zero", parts.Select(_ => 0m).ToArray()));
            }
        }
    }

    public async ValueTask DisposeAsync() =>
        await database.ExecuteAsync(
            """
            DELETE FROM forecast.ml_model_version; DELETE FROM forecast.hyperparameter_search;
            DELETE FROM forecast.demand_week_copy; DELETE FROM forecast.demand_week_revision;
            DELETE FROM forecast.warehouse_copy WHERE warehouse_id IN (91, 92);
            """);

    [Fact]
    public async Task A_training_backtests_every_method_stores_a_version_per_class_and_promotes_on_validation()
    {
        var tracker = new RecordingTracker();
        var first = await TrainAsync(tracker);

        first.SeriesCount.ShouldBe(16);
        first.Classes.ShouldNotBeEmpty();
        await using var context = database.CreateContext();
        var versions = await context.Set<MlModelVersion>().AsNoTracking().OrderBy(v => v.Id).ToListAsync(Ct);
        versions.ShouldAllBe(v => v.Algorithm == ForecastMethod.Fasttree && v.ArtifactSha256 == first.ModelSha256 && v.HoldoutFrom > v.TrainingTo);
        versions.Where(v => v.Status != ModelStatus.Rejected).ShouldAllBe(v => v.Rmsse != null);
        versions.Select(v => v.Status).ShouldAllBe(s => s == ModelStatus.Active || s == ModelStatus.Rejected, "every candidate went through the gate");
        (await context.Set<MlModelArtifact>().AsNoTracking().CountAsync(Ct)).ShouldBe(versions.Count);

        var benchmarks = await context.Set<BenchmarkResult>().AsNoTracking().ToListAsync(Ct);
        benchmarks.Select(b => b.OriginSet).Distinct().Order().ShouldBe(["nested", "test", "validation"]);

        // ADR 0034 amendment 6: the gate judged each class's served policy on the nested origins, and the decision is the class's status.
        var gates = await context.Set<PolicyGateRow>().AsNoTracking().ToListAsync(Ct);
        gates.Select(g => g.ModelVersionId).Order().ShouldBe(first.Classes.Select(c => c.ModelVersionId).Order(), "one gate per class the training decided");
        foreach (var gate in gates)
        {
            var decided = versions.Single(v => v.Id == gate.ModelVersionId);
            gate.Passed.ShouldNotBeNull("promote_policy decided the class");
            (decided.Status == ModelStatus.Active).ShouldBe(gate.Passed!.Value);
            gate.Passed!.Value.ShouldBe(PolicyGate.Passes((double)gate.PolicyRmsse, (double)gate.BenchmarkRmsse!.Value), "the database applies the domain's rule");
            first.Classes.Single(c => c.ModelVersionId == gate.ModelVersionId).Promoted.ShouldBe(gate.Passed!.Value);
            PolicyGate.Benchmarks.ShouldContain(ModelTrainer.Kind(gate.BenchmarkMethod!.Value));
        }

        var fallbacks = await context.Set<BacktestSeries>().AsNoTracking().Select(s => s.FallbackMethod).ToListAsync(Ct);
        fallbacks.ShouldAllBe(f => f != null && f != ForecastMethod.Fasttree && f != ForecastMethod.TsbFasttree, "every series has a baseline to fall back to");

        // What a forecast run reads instead of backtesting again (STAGE_8_PLAN 5.1): σ of both policies and the interval calibration.
        (await context.Set<BacktestSeries>().AsNoTracking().CountAsync(s => s.SigmaChoice == null || s.SigmaFallback == null, Ct)).ShouldBe(0);
        var calibration = await context.Set<IntervalCalibrationRow>().AsNoTracking().ToListAsync(Ct);
        calibration.Select(c => c.Policy).Distinct().Order().ShouldBe(["choice", "fallback"]);
        calibration.Select(c => c.ModelVersionId).Distinct().Order().ShouldBe(first.Classes.Select(c => c.ModelVersionId).Order(), "every class version is calibrated");
        calibration.ShouldAllBe(c => c.Band >= 1 && c.Band <= 3 && c.LowerError <= c.UpperError);
        benchmarks.Select(b => b.Method).Distinct().Count().ShouldBe(10, "the eight baselines, the model and the TSB + model combination");
        (await context.Set<BacktestSeries>().AsNoTracking().CountAsync(Ct)).ShouldBe(16);

        var second = await TrainAsync();
        second.ModelSha256.ShouldBe(first.ModelSha256, "the same copy and seed train the same model (ADR 0034 amendment 4)");

        // STAGE_8_PLAN 15.16: the API counts the methods the series chose, and the model's share of them.
        var handler = new ModelQueryHandler(context);
        var version = first.Classes[0];
        var details = (await handler.Handle(new GetModelQuery(version.ModelVersionId), Ct)).Value;
        details.MethodChoices.ShouldNotBeNull().Sum(c => c.Series).ShouldBe(version.SeriesCount);
        details.Version.SeriesCount.ShouldBe(version.SeriesCount);
        details.Version.MlShare.ShouldNotBeNull().ShouldBe(details.MethodChoices.Where(c => c.UsesModel).Sum(c => c.Share), 0.001m);
        details.Version.SmallSample.ShouldBe(version.SeriesCount < 30);
        (await handler.Handle(new ListModelsQuery(), Ct)).Value.ShouldContain(v => v.Id == version.ModelVersionId && v.MlShare == details.Version.MlShare);

        // STAGE_8_PLAN 15.7 and 15.3: the reproducibility record and the permutation importance of every feature.
        second.DataSha256.ShouldBe(first.DataSha256, "the same copy is the same training snapshot");
        details.Reproducibility.ShouldNotBeNull().DataSha256.ShouldBe(first.DataSha256);
        details.Reproducibility.Seed.ShouldBe(Small.Seed);
        details.Reproducibility.GitCommit.ShouldBe(Reproducibility.GitCommit);
        details.FeatureImportance.ShouldNotBeNull().Count.ShouldBe(FeatureImportance.Features.Count);
        details.FeatureImportance.Select(f => f.Rank).ShouldBe(Enumerable.Range(1, FeatureImportance.Features.Count));
        details.FeatureImportance.Select(f => f.RmseIncrease).ShouldBeInOrder(SortDirection.Descending);

        // STAGE_8_PLAN 15.2: the tracked run mirrors what the training stored, read back from the database.
        var run = tracker.Runs.ShouldHaveSingleItem();
        var tags = run.Tags.ToDictionary(t => t.Key, t => t.Value);
        tags["data_sha256"].ShouldBe(first.DataSha256);
        tags["model_sha256"].ShouldBe(first.ModelSha256);
        foreach (var stored in versions)
        {
            var classKey = TrainingRun.Key(DemandClassifier.Parse(stored.DemandClassCode!));
            tags[$"model_version/{classKey}"].ShouldBe(stored.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        var metrics = run.Metrics.Where(m => m.Step == 0).ToDictionary(m => m.Key, m => m.Value);
        foreach (var row in benchmarks.Where(b => b.Method == ForecastMethod.Fasttree && b.OriginSet != "nested"))
        {
            var key = $"{row.OriginSet}/rmsse/{TrainingRun.Key(DemandClassifier.Parse(row.DemandClassCode))}/fast_tree";
            metrics[key].ShouldBe((double)row.Rmsse, 0.00006, key);
        }

        run.Metrics.Where(m => m.Key.StartsWith("origin/", StringComparison.Ordinal)).Select(m => m.Step).Distinct().Order()
            .ShouldBe(Enumerable.Range(1, BacktestDesign.Weekly.Origins.Count), "one step per origin, numbered 1-8");
        run.Parameters.ShouldContain(new KeyValuePair<string, string>("seed", Small.Seed.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        run.Artifacts.Select(a => a.Path).ShouldBe(["scores.json", "importance.json"]);
    }

    [Fact]
    public async Task The_ablation_scores_the_model_per_class_on_validation_for_every_feature_set_and_stores_nothing()
    {
        await using var context = database.CreateContext();
        var trainer = new ModelTrainer(context, new EfUnitOfWork<ForecastingDbContext>(context), new DatabaseModelStore(context),
            new NullExperimentTracker(), new FakeTimeProvider(Now), NullLogger<ModelTrainer>.Instance);

        var scores = await trainer.AblateAsync(Small, [FeatureGroups.All, FeatureGroups.None], Ct);

        scores.Select(s => s.Features).Distinct().ShouldBe([FeatureGroups.All, FeatureGroups.None]);
        scores.GroupBy(s => s.Features).Select(g => g.Sum(s => s.SeriesCount)).Distinct().ShouldHaveSingleItem()
            .ShouldBe(16, "every set scores the same series");
        scores.ShouldAllBe(s => s.Rmsse > 0);
        (await context.Set<MlModelVersion>().AsNoTracking().CountAsync(Ct)).ShouldBe(0, "the ablation stores no version");
    }

    [Fact]
    public async Task The_search_scores_its_trials_on_validation_stores_them_and_repeats_exactly()
    {
        await using var context = database.CreateContext();
        var tuner = new ModelTuner(context, new FakeTimeProvider(Now), NullLogger<ModelTuner>.Instance);

        var first = await tuner.SearchAsync(trials: 2, seed: 5, Ct);
        var second = await tuner.SearchAsync(trials: 2, seed: 5, Ct);

        first.Trials.Count.ShouldBe(2);
        first.Trials[0].Set.Trees.ShouldBe(FastTreeSettings.Default.Trees, "trial 0 is ADR 0034's set");
        first.Chosen.ShouldBe(HyperparameterSearch.Choose(first.Trials));
        first.Curve.Select(c => c.Trees).ShouldBe(HyperparameterSearch.CurveTrees);
        first.Curve.ShouldAllBe(c => c.ValidationRmsse > 0 && c.TrainingRmse >= 0);
        second.Trials.Select(t => t.ValidationRmsse).ShouldBe(first.Trials.Select(t => t.ValidationRmsse),
            "the same data and seed give the same scores, whatever the parallelism");
        (await context.Set<HyperparameterTrial>().AsNoTracking().CountAsync(t => t.SearchId == first.SearchId, Ct)).ShouldBe(2);
        (await context.Set<LearningCurvePoint>().AsNoTracking().CountAsync(p => p.SearchId == first.SearchId, Ct)).ShouldBe(HyperparameterSearch.CurveTrees.Count);
        (await context.Set<HyperparameterSearchRun>().AsNoTracking().SingleAsync(r => r.Id == first.SearchId, Ct)).ChosenTrial.ShouldBe(first.Chosen.Trial);
    }

    [Fact]
    public async Task Without_demand_in_the_window_training_refuses_to_run()
    {
        await database.ExecuteAsync("DELETE FROM forecast.demand_week_copy");

        (await Should.ThrowAsync<InvalidOperationException>(() => TrainAsync())).Message.ShouldContain("nothing to train on");
    }

    private async Task<TrainingOutcome> TrainAsync(IExperimentTracker? tracker = null)
    {
        await using var context = database.CreateContext();
        var trainer = new ModelTrainer(context, new EfUnitOfWork<ForecastingDbContext>(context), new DatabaseModelStore(context),
            tracker ?? new NullExperimentTracker(), new FakeTimeProvider(Now), NullLogger<ModelTrainer>.Instance);
        return await trainer.TrainAsync(Small, Ct);
    }

    private sealed class RecordingTracker : IExperimentTracker
    {
        public List<TrackedRun> Runs { get; } = [];

        public Task<string?> TrackAsync(TrackedRun run, CancellationToken cancellationToken)
        {
            Runs.Add(run);
            return Task.FromResult<string?>("run");
        }
    }
}
