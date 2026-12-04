using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;
using SmartSpare.Modules.Forecasting.Infrastructure.Tracking;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// The MLflow tracker against a real tracking server (STAGE_8_PLAN 15.2): runs where <c>MLFLOW_TRACKING_URL</c> is set (the
/// evaluation job of 8l1 with an MLflow service container; locally against the AppHost's container), and reads the run back
/// through MLflow's own API.
/// </summary>
[Trait("Category", "Integration")]
public sealed class MlflowTrackingTests
{
    [Fact]
    public async Task A_training_run_is_recorded_and_reads_back_with_its_metrics_tags_and_files()
    {
        var url = Environment.GetEnvironmentVariable("MLFLOW_TRACKING_URL");
        Assert.SkipWhen(string.IsNullOrEmpty(url), "Runs where MLFLOW_TRACKING_URL points at an MLflow server.");
        var ct = TestContext.Current.CancellationToken;
        using var http = new HttpClient { BaseAddress = new Uri(url!.TrimEnd('/') + "/") };
        var experiment = "smartspare-tests-" + Guid.NewGuid().ToString("N")[..8];
        var log = new CapturingLogger();
        var tracker = new MlflowExperimentTracker(http, Options.Create(new ExperimentTrackingOptions { Experiment = experiment }), log);
        var started = DateTimeOffset.UtcNow.AddMinutes(-3);
        var run = TrainingRun.Build(new TrainingRunInput(
            FastTreeSettings.Chosen, new TrainingWindow(new DateOnly(2024, 12, 2), 104), BacktestDesign.Weekly, new TrainingRecord("0123abc", "5ef7e393", 2026),
            "d96bbe91", 3, [new ClassTraining(DemandClass.Lumpy, 7, 3, 0.7, false)],
            [new MethodScore(DemandClass.Lumpy, ForecastMethodKind.Tsb, OriginSet.Validation, 3, 0.7, 0.8, -0.1)],
            [.. Enumerable.Range(0, 8).Select(o => new OriginScore(DemandClass.Lumpy, ForecastMethodKind.Tsb, o, o < 6 ? OriginSet.Validation : OriginSet.Test, 3, 0.6 + (o * 0.01)))],
            [new MlShare(DemandClass.Lumpy, 3, 1, 0, 1 / 3.0, true)],
            new Dictionary<DemandClass, List<FeatureScore>>(), new Dictionary<DemandClass, List<FeatureScore>>(), started, started.AddMinutes(3)));

        var runId = (await tracker.TrackAsync(run, ct)).ShouldNotBeNull($"the server accepted the run: {string.Join(" | ", log.Messages)}");

        using var stored = await http.GetFromJsonAsync<JsonDocument>($"api/2.0/mlflow/runs/get?run_id={runId}", ct);
        var root = stored.ShouldNotBeNull().RootElement.GetProperty("run");
        root.GetProperty("info").GetProperty("status").GetString().ShouldBe("FINISHED");
        var tags = root.GetProperty("data").GetProperty("tags").EnumerateArray().ToDictionary(t => t.GetProperty("key").GetString()!, t => t.GetProperty("value").GetString());
        tags["model_version/lumpy"].ShouldBe("7");
        tags["data_sha256"].ShouldBe("5ef7e393");
        root.GetProperty("data").GetProperty("params").GetArrayLength().ShouldBe(run.Parameters.Count);

        using var history = await http.GetFromJsonAsync<JsonDocument>($"api/2.0/mlflow/metrics/get-history?run_id={runId}&metric_key={Uri.EscapeDataString("origin/rmsse/lumpy/tsb")}", ct);
        history.ShouldNotBeNull().RootElement.GetProperty("metrics").EnumerateArray().Select(m => m.GetProperty("step").GetInt32()).Order()
            .ShouldBe(Enumerable.Range(1, 8), "one step per origin");

        using var files = await http.GetFromJsonAsync<JsonDocument>($"api/2.0/mlflow/artifacts/list?run_id={runId}", ct);
        files.ShouldNotBeNull().RootElement.GetProperty("files").EnumerateArray().Select(f => f.GetProperty("path").GetString()).Order()
            .ShouldBe(["importance.json", "scores.json"]);
    }

    private sealed class CapturingLogger : ILogger<MlflowExperimentTracker>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Messages.Add(formatter(state, exception));
    }
}
