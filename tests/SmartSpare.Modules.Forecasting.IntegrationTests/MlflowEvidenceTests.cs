using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Infrastructure.Tracking;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// The MLflow evidence of the ML criteria (Max 3): ADR 0034's starting set (trial 0) and the final configuration (trial 21) trained
/// on E1 by the real training and mirrored to a real MLflow server by the real tracker, so the two runs can be compared in MLflow's
/// own UI. Run only by the manual workflow <c>mlflow-evidence.yml</c> through <c>tools/ml_backtest.sh</c> (CATEGORY=MlflowEvidence),
/// against its own database and MLflow container; never a recorded figure. Writes the experiment and the run ids to
/// <c>mlflow-runs.json</c> for the screenshots.
/// </summary>
[Trait("Category", "MlflowEvidence")]
public sealed class MlflowEvidenceTests
{
    public const string Experiment = "smartspare-forecasting-e1";

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    [Fact]
    public async Task Trial_0_and_the_final_configuration_are_tracked_side_by_side_in_MLflow()
    {
        var connection = Environment.GetEnvironmentVariable("FULL_BACKTEST_CONNECTION");
        var url = Environment.GetEnvironmentVariable("MLFLOW_TRACKING_URL");
        Assert.SkipWhen(string.IsNullOrEmpty(connection) || string.IsNullOrEmpty(url), "Runs only in the mlflow-evidence workflow.");
        var output = Environment.GetEnvironmentVariable("FULL_BACKTEST_OUTPUT") ?? ".";
        var ct = TestContext.Current.CancellationToken;
        using var http = new HttpClient { BaseAddress = new Uri(url!.TrimEnd('/') + "/") };
        var mlflow = new MlflowExperimentTracker(http, Options.Create(new ExperimentTrackingOptions { Experiment = Experiment }), NullLogger<MlflowExperimentTracker>.Instance);

        var runs = new List<object>();
        foreach (var (name, settings) in new[] { ("trial 0: ADR 0034's starting set", FastTreeSettings.Default), ("trial 21: the final configuration", FastTreeSettings.Chosen) })
        {
            var tracker = new NamedTracker(mlflow, name);
            await using var context = ForecastingDatabase.Instance.CreateContext(connection!);
            var trainer = new ModelTrainer(context, new EfUnitOfWork<ForecastingDbContext>(context), new DatabaseModelStore(context), tracker,
                EvaluationRun.Clock(), NullLogger<ModelTrainer>.Instance);
            var outcome = await trainer.TrainAsync(settings, ct, EvaluationRun.UnscoredWeeks());
            var runId = tracker.RunId.ShouldNotBeNull($"MLflow recorded the run of {name}");
            runs.Add(new { name, runId, settings.Trees, settings.Leaves, settings.MinExamplesPerLeaf, settings.LearningRate, settings.TweediePower, outcome.ModelSha256 });
        }

        using var experiment = await http.GetFromJsonAsync<JsonDocument>($"api/2.0/mlflow/experiments/get-by-name?experiment_name={Experiment}", ct);
        var experimentId = experiment!.RootElement.GetProperty("experiment").GetProperty("experiment_id").GetString();
        Directory.CreateDirectory(output);
        await File.WriteAllTextAsync(Path.Combine(output, "mlflow-runs.json"),
            JsonSerializer.Serialize(new { experiment = Experiment, experimentId, runs }, Indented), ct);
    }

    /// <summary>Names the tracked run so the two trainings are told apart in MLflow, and keeps the id MLflow gave it.</summary>
    private sealed class NamedTracker(IExperimentTracker inner, string name) : IExperimentTracker
    {
        public string? RunId { get; private set; }

        public async Task<string?> TrackAsync(TrackedRun run, CancellationToken cancellationToken)
        {
            RunId = await inner.TrackAsync(run with { Name = name }, cancellationToken);
            return RunId;
        }
    }
}
