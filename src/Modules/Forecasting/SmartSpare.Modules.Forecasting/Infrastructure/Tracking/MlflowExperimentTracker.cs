using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Tracking;

/// <summary>
/// The experiment tracker over MLflow 3's REST API (tested against 3.18.0) (STAGE_8_PLAN 15.2): .NET has no official client, and the five calls a run
/// needs are small and stable.
/// <list type="number">
/// <item>the experiment by name (<c>experiments/get-by-name</c>), created when missing (<c>experiments/create</c>);</item>
/// <item><c>runs/create</c>;</item>
/// <item><c>runs/log-batch</c>, within MLflow's limits per request (100 parameters, 100 tags, 1,000 metrics);</item>
/// <item>each file through the tracking server's proxied artefact endpoint (<c>mlflow-artifacts</c>);</item>
/// <item><c>runs/update</c> to FINISHED.</item>
/// </list>
/// Any failure (MLflow down, a refused value) is logged and the run id comes back null: tracking never fails a training.
/// </summary>
internal sealed partial class MlflowExperimentTracker(HttpClient http, IOptions<ExperimentTrackingOptions> options, ILogger<MlflowExperimentTracker> logger)
    : IExperimentTracker
{
    public const int MaxParameters = 100;
    public const int MaxTags = 100;
    public const int MaxMetrics = 1000;

    private const string Api = "api/2.0/mlflow/";
    private const string ArtifactScheme = "mlflow-artifacts:/";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    public async Task<string?> TrackAsync(TrackedRun run, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(run);
        try
        {
            var experimentId = await ExperimentIdAsync(options.Value.Experiment, cancellationToken).ConfigureAwait(false);
            var created = await SendAsync<CreateRunResponse>(HttpMethod.Post, "runs/create",
                new CreateRun(experimentId, run.Name, run.Started.ToUnixTimeMilliseconds(), []), cancellationToken).ConfigureAwait(false);
            var info = created.Run.Info;
            var timestamp = run.Ended.ToUnixTimeMilliseconds();
            foreach (var batch in Batches(info.RunId, run, timestamp))
            {
                await SendAsync<JsonElement>(HttpMethod.Post, "runs/log-batch", batch, cancellationToken).ConfigureAwait(false);
            }

            await UploadAsync(info.ArtifactUri, run.Artifacts, cancellationToken).ConfigureAwait(false);
            await SendAsync<JsonElement>(HttpMethod.Post, "runs/update", new UpdateRun(info.RunId, "FINISHED", timestamp), cancellationToken).ConfigureAwait(false);
            LogTracked(info.RunId, experimentId, run.Metrics.Count, run.Artifacts.Count);
            return info.RunId;
        }
        catch (Exception e) when (e is HttpRequestException or JsonException
                                      || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            LogFailed(e.GetType().Name, e.Message);
            return null;
        }
    }

    /// <summary>The requests of <c>runs/log-batch</c>: parameters, tags and metrics in chunks within MLflow's limits.</summary>
    public static IEnumerable<LogBatch> Batches(string runId, TrackedRun run, long timestamp)
    {
        ArgumentNullException.ThrowIfNull(run);
        return BatchesOf(runId, run, timestamp);
    }

    private static IEnumerable<LogBatch> BatchesOf(string runId, TrackedRun run, long timestamp)
    {
        foreach (var chunk in run.Parameters.Chunk(MaxParameters))
        {
            yield return new LogBatch(runId, [], [.. chunk.Select(p => new KeyValue(p.Key, p.Value))], []);
        }

        foreach (var chunk in run.Tags.Chunk(MaxTags))
        {
            yield return new LogBatch(runId, [], [], [.. chunk.Select(t => new KeyValue(t.Key, t.Value))]);
        }

        foreach (var chunk in run.Metrics.Where(m => double.IsFinite(m.Value)).Chunk(MaxMetrics))
        {
            yield return new LogBatch(runId, [.. chunk.Select(m => new Metric(m.Key, m.Value, timestamp, m.Step))], [], []);
        }
    }

    private async Task<string> ExperimentIdAsync(string name, CancellationToken cancellationToken)
    {
        if (await FindExperimentAsync(name, cancellationToken).ConfigureAwait(false) is { } existing)
        {
            return existing;
        }

        var created = await TrySendAsync<CreateExperimentResponse>(HttpMethod.Post, "experiments/create", new CreateExperiment(name), cancellationToken).ConfigureAwait(false);
        if (created.Ok)
        {
            return created.Value!.ExperimentId;
        }

        // Another training created it in between.
        return created.ErrorCode == "RESOURCE_ALREADY_EXISTS" && await FindExperimentAsync(name, cancellationToken).ConfigureAwait(false) is { } raced
            ? raced
            : throw created.Failure();
    }

    private async Task<string?> FindExperimentAsync(string name, CancellationToken cancellationToken)
    {
        var found = await TrySendAsync<GetExperimentResponse>(HttpMethod.Get, "experiments/get-by-name?experiment_name=" + Uri.EscapeDataString(name), null, cancellationToken)
            .ConfigureAwait(false);
        if (found.Ok)
        {
            return found.Value!.Experiment.ExperimentId;
        }

        return found.ErrorCode == "RESOURCE_DOES_NOT_EXIST" ? null : throw found.Failure();
    }

    private async Task UploadAsync(string artifactUri, IReadOnlyList<TrackedArtifact> artifacts, CancellationToken cancellationToken)
    {
        if (artifacts.Count == 0)
        {
            return;
        }

        if (!artifactUri.StartsWith(ArtifactScheme, StringComparison.Ordinal))
        {
            // The server stores artefacts somewhere it does not proxy (no --serve-artifacts): the metrics are still recorded.
            LogArtifactsSkipped(artifactUri, artifacts.Count);
            return;
        }

        var root = artifactUri[ArtifactScheme.Length..].TrimStart('/');
        foreach (var artifact in artifacts)
        {
            using var content = new ByteArrayContent(artifact.Content);
            content.Headers.ContentType = new MediaTypeHeaderValue(artifact.ContentType);
            using var response = await http.PutAsync(new Uri($"api/2.0/mlflow-artifacts/artifacts/{root}/{artifact.Path}", UriKind.Relative), content, cancellationToken)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw (await ErrorAsync<JsonElement>(response, "artifacts/" + artifact.Path, cancellationToken).ConfigureAwait(false)).Failure();
            }
        }
    }

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        var answer = await TrySendAsync<T>(method, path, body, cancellationToken).ConfigureAwait(false);
        return answer.Ok ? answer.Value! : throw answer.Failure();
    }

    /// <summary>
    /// MLflow's answer: the value on success (<see cref="Answer{T}.Ok"/>, not a null check: a value type's default is not null),
    /// otherwise the status and, in MLflow's own error format, its code and message.
    /// </summary>
    private async Task<Answer<T>> TrySendAsync<T>(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, new Uri(Api + path, UriKind.Relative));
        if (body is not null)
        {
            // Buffered, with a Content-Length: MLflow 3's server ignores a chunked body (JsonContent streams one) and then
            // reports the fields as missing.
            request.Content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(body, body.GetType(), Json));
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        }

        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            return await ErrorAsync<T>(response, path, cancellationToken).ConfigureAwait(false);
        }

        var value = await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken).ConfigureAwait(false);
        return value is null
            ? new Answer<T>(false, default, path, response.StatusCode, null, "empty response")
            : new Answer<T>(true, value, path, response.StatusCode, null, null);
    }

    private static async Task<Answer<T>> ErrorAsync<T>(HttpResponseMessage response, string path, CancellationToken cancellationToken)
    {
        var text = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var error = JsonSerializer.Deserialize<ErrorResponse>(text, Json);
            return new Answer<T>(false, default, path, response.StatusCode, error?.ErrorCode, error?.Message);
        }
        catch (JsonException)
        {
            // Not MLflow's error format (a proxy's page, for example): the status alone.
            return new Answer<T>(false, default, path, response.StatusCode, null, null);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Training recorded in MLflow: run {RunId} in experiment {ExperimentId}, {Metrics} metrics, {Artifacts} files.")]
    private partial void LogTracked(string runId, string experimentId, int metrics, int artifacts);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Training not recorded in MLflow ({Error}: {Message}); the database record is complete.")]
    private partial void LogFailed(string error, string message);

    [LoggerMessage(Level = LogLevel.Warning, Message = "MLflow stores artefacts at {ArtifactUri}, which it does not proxy: {Count} files not uploaded.")]
    private partial void LogArtifactsSkipped(string artifactUri, int count);

    internal sealed record KeyValue(string Key, string Value);

    internal sealed record Metric(string Key, double Value, long Timestamp, long Step);

    internal sealed record LogBatch(string RunId, IReadOnlyList<Metric> Metrics, IReadOnlyList<KeyValue> Params, IReadOnlyList<KeyValue> Tags);

    private sealed record CreateExperiment(string Name);

    private sealed record CreateExperimentResponse(string ExperimentId);

    private sealed record GetExperimentResponse(ExperimentInfo Experiment);

    private sealed record ExperimentInfo(string ExperimentId);

    private sealed record CreateRun(string ExperimentId, string RunName, long StartTime, IReadOnlyList<KeyValue> Tags);

    private sealed record CreateRunResponse(RunBody Run);

    private sealed record RunBody(RunInfo Info);

    private sealed record RunInfo(string RunId, string ArtifactUri);

    private sealed record UpdateRun(string RunId, string Status, long EndTime);

    private sealed record ErrorResponse(string? ErrorCode, string? Message);

    private sealed record Answer<T>(bool Ok, T? Value, string Path, HttpStatusCode Status, string? ErrorCode, string? Message)
    {
        public HttpRequestException Failure() =>
            new($"MLflow {Path}: {(int)Status} {ErrorCode} {Message}".TrimEnd(), inner: null, Status);
    }
}
