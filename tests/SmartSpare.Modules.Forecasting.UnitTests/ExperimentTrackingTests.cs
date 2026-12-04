using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;
using SmartSpare.Modules.Forecasting.Infrastructure.Tracking;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// The MLflow tracker (STAGE_8_PLAN 15.2) against an exchange recorded from MLflow 3.18.0 (<c>ghcr.io/mlflow/mlflow:v3.18.0</c>,
/// <c>mlflow server</c> with the AppHost's arguments, 4 December 2026): the responses below are the server's own, so the tracker is held to
/// what MLflow really answers, including its error format.
/// </summary>
public sealed partial class ExperimentTrackingTests
{
    private const string ExperimentId = "1";
    private const string RunId = "4b893b751bec42079bcaffadef56324c";

    private const string GetMissing = """{"error_code": "RESOURCE_DOES_NOT_EXIST", "message": "Could not find experiment with name 'smartspare-forecasting'", "sqlstate": "KAM00", "error_class": "RESOURCE_NOT_FOUND"}""";

    private const string Created = """
        {
          "experiment_id": "1"
        }
        """;

    private const string GetExisting = """
        {
          "experiment": {
            "experiment_id": "1",
            "name": "smartspare-forecasting",
            "artifact_location": "mlflow-artifacts:/1",
            "lifecycle_stage": "active",
            "last_update_time": 1796374486047,
            "creation_time": 1796374486047,
            "workspace": "default"
          }
        }
        """;

    private const string RunCreated = """
        {
          "run": {
            "info": {
              "run_uuid": "4b893b751bec42079bcaffadef56324c",
              "experiment_id": "1",
              "run_name": "training 2026-12-04",
              "user_id": "",
              "status": "RUNNING",
              "start_time": 1796357999000,
              "artifact_uri": "mlflow-artifacts:/1/4b893b751bec42079bcaffadef56324c/artifacts",
              "lifecycle_stage": "active",
              "run_id": "4b893b751bec42079bcaffadef56324c"
            },
            "data": {
              "tags": [
                {
                  "key": "mlflow.runName",
                  "value": "training 2026-12-04"
                }
              ]
            },
            "inputs": {}
          }
        }
        """;

    private const string RunFinished = """
        {
          "run_info": {
            "run_uuid": "4b893b751bec42079bcaffadef56324c",
            "experiment_id": "1",
            "run_name": "training 2026-12-04",
            "user_id": "",
            "status": "FINISHED",
            "start_time": 1796357999000,
            "end_time": 1796358060000,
            "artifact_uri": "mlflow-artifacts:/1/4b893b751bec42079bcaffadef56324c/artifacts",
            "lifecycle_stage": "active",
            "run_id": "4b893b751bec42079bcaffadef56324c"
          }
        }
        """;

    private const string BadKey = """{"error_code": "INVALID_PARAMETER_VALUE", "message": "Invalid value \"bad key!\" for parameter 'metrics[0].name' supplied: Names may only contain alphanumerics, underscores (_), dashes (-), periods (.), spaces ( ), colon(:) and slashes (/).", "sqlstate": "KAM00", "error_class": "INVALID_PARAMETER_VALUE"}""";

    private static readonly DateTimeOffset Started = new(2026, 12, 4, 3, 0, 0, TimeSpan.Zero);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_run_creates_the_missing_experiment_logs_in_batches_uploads_its_files_and_finishes()
    {
        var server = new RecordedServer()
            .On("GET", "/api/2.0/mlflow/experiments/get-by-name?experiment_name=smartspare-forecasting", HttpStatusCode.NotFound, GetMissing)
            .On("POST", "/api/2.0/mlflow/experiments/create", HttpStatusCode.OK, Created)
            .On("POST", "/api/2.0/mlflow/runs/create", HttpStatusCode.OK, RunCreated)
            .On("POST", "/api/2.0/mlflow/runs/log-batch", HttpStatusCode.OK, "{}")
            .On("PUT", $"/api/2.0/mlflow-artifacts/artifacts/{ExperimentId}/{RunId}/artifacts/scores.json", HttpStatusCode.OK, "{}")
            .On("POST", "/api/2.0/mlflow/runs/update", HttpStatusCode.OK, RunFinished);
        var run = Run(metrics: 2_500, parameters: 150) with { Artifacts = [new("scores.json", "application/json", "{\"a\":1}"u8.ToArray())] };

        var runId = await Tracker(server).TrackAsync(run, Ct);

        runId.ShouldBe(RunId);
        server.Requests.Select(r => r.Path).ShouldBe(
        [
            "/api/2.0/mlflow/experiments/get-by-name?experiment_name=smartspare-forecasting",
            "/api/2.0/mlflow/experiments/create",
            "/api/2.0/mlflow/runs/create",
            .. Enumerable.Repeat("/api/2.0/mlflow/runs/log-batch", 2 + 1 + 3),
            $"/api/2.0/mlflow-artifacts/artifacts/{ExperimentId}/{RunId}/artifacts/scores.json",
            "/api/2.0/mlflow/runs/update",
        ], "2 parameter batches (100 + 50), 1 tag batch, 3 metric batches (1,000 + 1,000 + 500)");

        using var create = JsonDocument.Parse(server.Requests[2].Body);
        create.RootElement.GetProperty("experiment_id").GetString().ShouldBe(ExperimentId);
        create.RootElement.GetProperty("run_name").GetString().ShouldBe(run.Name);
        create.RootElement.GetProperty("start_time").GetInt64().ShouldBe(Started.ToUnixTimeMilliseconds());

        var batches = server.Requests.Where(r => r.Path.EndsWith("log-batch", StringComparison.Ordinal)).Select(r => JsonDocument.Parse(r.Body).RootElement).ToList();
        batches.ShouldAllBe(b => b.GetProperty("run_id").GetString() == RunId);
        batches.Sum(b => b.GetProperty("params").GetArrayLength()).ShouldBe(150);
        batches.Max(b => b.GetProperty("params").GetArrayLength()).ShouldBe(MlflowExperimentTracker.MaxParameters);
        batches.Sum(b => b.GetProperty("metrics").GetArrayLength()).ShouldBe(2_500);
        batches.Max(b => b.GetProperty("metrics").GetArrayLength()).ShouldBe(MlflowExperimentTracker.MaxMetrics);
        var metric = batches.First(b => b.GetProperty("metrics").GetArrayLength() > 0).GetProperty("metrics")[7];
        metric.GetProperty("key").GetString().ShouldBe("origin/rmsse/intermittent/tsb");
        metric.GetProperty("step").GetInt64().ShouldBe(7);
        metric.GetProperty("timestamp").GetInt64().ShouldBe(run.Ended.ToUnixTimeMilliseconds());

        server.Requests[^2].Body.ShouldBe("{\"a\":1}");
        server.Requests[^2].ContentType.ShouldBe("application/json");
        using var update = JsonDocument.Parse(server.Requests[^1].Body);
        update.RootElement.GetProperty("status").GetString().ShouldBe("FINISHED");
        update.RootElement.GetProperty("end_time").GetInt64().ShouldBe(run.Ended.ToUnixTimeMilliseconds());
    }

    [Fact]
    public async Task An_existing_experiment_is_reused()
    {
        var server = new RecordedServer()
            .On("GET", "/api/2.0/mlflow/experiments/get-by-name?experiment_name=smartspare-forecasting", HttpStatusCode.OK, GetExisting)
            .On("POST", "/api/2.0/mlflow/runs/create", HttpStatusCode.OK, RunCreated)
            .On("POST", "/api/2.0/mlflow/runs/log-batch", HttpStatusCode.OK, "{}")
            .On("POST", "/api/2.0/mlflow/runs/update", HttpStatusCode.OK, RunFinished);

        (await Tracker(server).TrackAsync(Run(metrics: 3, parameters: 2), Ct)).ShouldBe(RunId);

        server.Requests.ShouldNotContain(r => r.Path.EndsWith("experiments/create", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_refused_value_or_an_unreachable_server_never_fails_the_training()
    {
        var refusing = new RecordedServer()
            .On("GET", "/api/2.0/mlflow/experiments/get-by-name?experiment_name=smartspare-forecasting", HttpStatusCode.OK, GetExisting)
            .On("POST", "/api/2.0/mlflow/runs/create", HttpStatusCode.OK, RunCreated)
            .On("POST", "/api/2.0/mlflow/runs/log-batch", HttpStatusCode.BadRequest, BadKey);
        (await Tracker(refusing).TrackAsync(Run(metrics: 1, parameters: 0), Ct)).ShouldBeNull("MLflow's 400 is logged, not thrown");

        var down = new RecordedServer { Unreachable = true };
        (await Tracker(down).TrackAsync(Run(metrics: 1, parameters: 0), Ct)).ShouldBeNull("a connection failure is logged, not thrown");

        var proxyPage = new RecordedServer().On("GET", "/api/2.0/mlflow/experiments/get-by-name?experiment_name=smartspare-forecasting", HttpStatusCode.BadGateway, "<html>Bad gateway</html>");
        (await Tracker(proxyPage).TrackAsync(Run(metrics: 1, parameters: 0), Ct)).ShouldBeNull("an error page that is not MLflow's is reported by its status");
    }

    [Fact]
    public async Task The_caller_s_cancellation_is_not_swallowed()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var server = new RecordedServer().On("GET", "/api/2.0/mlflow/experiments/get-by-name?experiment_name=smartspare-forecasting", HttpStatusCode.OK, GetExisting);

        await Should.ThrowAsync<OperationCanceledException>(() => Tracker(server).TrackAsync(Run(metrics: 1, parameters: 0), cancelled.Token));
    }

    [Fact]
    public async Task Files_are_skipped_when_the_server_does_not_proxy_artefacts_and_the_run_still_finishes()
    {
        var localStore = RunCreated.Replace($"mlflow-artifacts:/{ExperimentId}/{RunId}/artifacts", "/mlruns/1/abc/artifacts", StringComparison.Ordinal);
        var server = new RecordedServer()
            .On("GET", "/api/2.0/mlflow/experiments/get-by-name?experiment_name=smartspare-forecasting", HttpStatusCode.OK, GetExisting)
            .On("POST", "/api/2.0/mlflow/runs/create", HttpStatusCode.OK, localStore)
            .On("POST", "/api/2.0/mlflow/runs/log-batch", HttpStatusCode.OK, "{}")
            .On("POST", "/api/2.0/mlflow/runs/update", HttpStatusCode.OK, RunFinished);
        var run = Run(metrics: 1, parameters: 0) with { Artifacts = [new("scores.json", "application/json", [1])] };

        (await Tracker(server).TrackAsync(run, Ct)).ShouldBe(RunId);

        server.Requests.ShouldNotContain(r => r.Method == "PUT");
        server.Requests[^1].Path.ShouldEndWith("runs/update");
    }

    [Fact]
    public void Values_json_cannot_carry_are_left_out()
    {
        var run = Run(metrics: 0, parameters: 0) with { Metrics = [new("a", double.NaN, 0), new("b", double.PositiveInfinity, 0), new("c", 1, 0)] };

        MlflowExperimentTracker.Batches(RunId, run, 0).SelectMany(b => b.Metrics).Select(m => m.Key).ShouldBe(["c"]);
    }

    [Fact]
    public void A_training_becomes_a_run_with_its_record_its_scores_per_set_and_origin_and_keys_mlflow_accepts()
    {
        var window = new TrainingWindow(new DateOnly(2024, 12, 2), 104);
        var record = new TrainingRecord("0123abc", "5ef7e393", 2026);
        ClassTraining[] classes = [new(DemandClass.Intermittent, 41, 120, 0.61, false), new(DemandClass.Lumpy, 42, 30, 0.78, true)];
        MethodScore[] scores =
        [
            new(DemandClass.Intermittent, ForecastMethodKind.TsbFastTree, OriginSet.Validation, 120, 0.585, 0.7, -0.095),
            new(DemandClass.Intermittent, ForecastMethodKind.SeasonalNaive, OriginSet.Test, 120, 0.9, 1.1, null),
        ];
        OriginScore[] origins = [new(DemandClass.Lumpy, ForecastMethodKind.Tsb, 0, OriginSet.Validation, 30, 0.8), new(DemandClass.Lumpy, ForecastMethodKind.Tsb, 7, OriginSet.Test, 30, 0.7)];
        MlShare[] shares = [new(DemandClass.Lumpy, 30, 5, 10, 0.5, false), new(null, 150, 40, 49, 0.594, false)];
        var groups = new Dictionary<DemandClass, List<FeatureScore>> { [DemandClass.Lumpy] = [new("Recent history", 0.2, 0.01), new("Peer demand (hub/brand)", 0.1, 0.02)] };
        var input = new TrainingRunInput(new FastTreeSettings(150, 24, 47, 0.197, 1.83, 2026), window, BacktestDesign.Weekly, record, "d96bbe91", 150, classes, scores, origins, shares,
            new Dictionary<DemandClass, List<FeatureScore>>(), groups, Started, Started.AddMinutes(4));

        var run = TrainingRun.Build(input);

        run.Name.ShouldBe("training 2026-12-04 03:04 UTC");
        var parameters = run.Parameters.ToDictionary(p => p.Key, p => p.Value);
        parameters["trees"].ShouldBe("150");
        parameters["learning_rate"].ShouldBe("0.197");
        parameters["window_first_week"].ShouldBe("2024-12-02");
        parameters["validation_origins"].ShouldBe("6");
        run.Tags.ShouldBe(
        [
            new("data_sha256", "5ef7e393"), new("model_sha256", "d96bbe91"), new("git_commit", "0123abc"),
            new("model_version/intermittent", "41"), new("model_version/lumpy", "42"),
        ]);

        var metrics = run.Metrics.ToDictionary(m => (m.Key, m.Step), m => m.Value);
        metrics[("validation/rmsse/intermittent/tsb_fast_tree", 0)].ShouldBe(0.585);
        metrics[("validation/bias/intermittent/tsb_fast_tree", 0)].ShouldBe(-0.095);
        metrics.ShouldNotContainKey(("test/bias/intermittent/seasonal_naive", 0), "a score without bias logs none");
        metrics[("origin/rmsse/lumpy/tsb", 1)].ShouldBe(0.8, "the first origin is step 1");
        metrics[("origin/rmsse/lumpy/tsb", 8)].ShouldBe(0.7, "the last origin is step 8");
        metrics[("ml_share/all", 0)].ShouldBe(0.594);
        metrics[("promoted/lumpy", 0)].ShouldBe(1);
        metrics[("training/seconds", 0)].ShouldBe(240);
        metrics[("group_importance/lumpy/Peer demand _hub_brand_", 0)].ShouldBe(0.1);
        run.Metrics.Concat(run.Parameters.Select(p => new TrackedMetric(p.Key, 0, 0))).Concat(run.Tags.Select(t => new TrackedMetric(t.Key, 0, 0)))
            .ShouldAllBe(m => MlflowName().IsMatch(m.Key));

        run.Artifacts.Select(a => a.Path).ShouldBe(["scores.json", "importance.json"]);
        using var stored = JsonDocument.Parse(run.Artifacts[0].Content);
        stored.RootElement.GetProperty("scores")[0].GetProperty("method").GetString().ShouldBe("tsb_fast_tree");
        stored.RootElement.GetProperty("origins").GetArrayLength().ShouldBe(2);
        using var importance = JsonDocument.Parse(run.Artifacts[1].Content);
        importance.RootElement.GetProperty("groups").GetProperty("lumpy").GetArrayLength().ShouldBe(2);
    }

    [Fact]
    public async Task Without_a_tracking_server_nothing_is_recorded()
    {
        (await new NullExperimentTracker().TrackAsync(Run(metrics: 1, parameters: 1), Ct)).ShouldBeNull();
    }

    private static MlflowExperimentTracker Tracker(RecordedServer server) =>
        new(new HttpClient(server) { BaseAddress = new Uri("http://mlflow.test/") }, Options.Create(new ExperimentTrackingOptions()), NullLogger<MlflowExperimentTracker>.Instance);

    private static TrackedRun Run(int metrics, int parameters) => new(
        "training 2026-12-04 03:04 UTC",
        Started,
        Started.AddMinutes(4),
        [.. Enumerable.Range(0, parameters).Select(i => new KeyValuePair<string, string>($"p{i}", "1"))],
        [new("data_sha256", "5ef7e393")],
        [.. Enumerable.Range(0, metrics).Select(i => new TrackedMetric("origin/rmsse/intermittent/tsb", i * 0.001, i % 8))],
        []);

    // MLflow's rule for names, from its own refusal above.
    [GeneratedRegex(@"^[A-Za-z0-9_\-. :/]+$")]
    private static partial Regex MlflowName();

    private sealed record Recorded(string Method, string Path, string Body, string? ContentType);

    /// <summary>Answers each request with the recorded response for its method and path, and keeps what was sent.</summary>
    private sealed class RecordedServer : HttpMessageHandler
    {
        private readonly Dictionary<(string, string), (HttpStatusCode Status, string Body)> _responses = [];

        public List<Recorded> Requests { get; } = [];

        public bool Unreachable { get; init; }

        public RecordedServer On(string method, string path, HttpStatusCode status, string body)
        {
            _responses[(method, path)] = (status, body);
            return this;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Unreachable)
            {
                throw new HttpRequestException("Connection refused (mlflow.test:80)");
            }

            var path = request.RequestUri!.PathAndQuery;
            if (request.Content is not null && request.Content.Headers.ContentLength is null)
            {
                // MLflow 3 ignores a chunked body (recorded on 3.18.0): every body states its length.
                throw new InvalidOperationException($"{request.Method} {path} sends a body without a Content-Length.");
            }

            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new Recorded(request.Method.Method, path, body, request.Content?.Headers.ContentType?.MediaType));
            var (status, text) = _responses.TryGetValue((request.Method.Method, path), out var response)
                ? response
                : throw new InvalidOperationException($"No recorded response for {request.Method} {path}.");
            return new HttpResponseMessage(status) { Content = new StringContent(text, Encoding.UTF8, "application/json") };
        }
    }
}
