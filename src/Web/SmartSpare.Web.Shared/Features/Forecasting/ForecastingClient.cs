using System.Globalization;
using System.Net.Http.Json;
using SmartSpare.ApiContracts;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Web.Client.Http;

namespace SmartSpare.Web.Client.Features.Forecasting;

/// <summary>What the recommendations page filters by; an empty value matches everything.</summary>
public sealed record RecommendationQuery(
    string? Status = null, string? Kind = null, long? BrandId = null, long? SupplierId = null, string? Hub = null, string? Search = null);

/// <summary>The loaded recommendations and the number of all that match.</summary>
public sealed record RecommendationList(IReadOnlyList<RecommendationSummary> Items, int Total);

/// <summary>The Forecasting API, <c>/api/v1/forecasting</c> (STAGE_8_PLAN 9: the overview, models, series and recommendations).</summary>
public class ForecastingClient(HttpClient http) : ApiClientBase(http)
{
    /// <summary>The most recommendations the page loads.</summary>
    public const int ListSize = 200;

    private const string Base = "api/v1/forecasting/";

    public virtual Task<ApiResult<List<ForecastRunSummary>>> ListRunsAsync(int take = 10, CancellationToken cancellationToken = default) =>
        SendAsync<List<ForecastRunSummary>>(Get(string.Create(CultureInfo.InvariantCulture, $"runs?take={take}")), cancellationToken);

    /// <summary>Requests a run; the answer is the pending or already active run (ADR 0035).</summary>
    public virtual Task<ApiResult<ForecastRunDto>> StartRunAsync(CancellationToken cancellationToken = default) =>
        SendAsync<ForecastRunDto>(new HttpRequestMessage(HttpMethod.Post, Base + "runs"), cancellationToken);

    public virtual Task<ApiResult<PlanningPolicyDto>> GetPolicyAsync(CancellationToken cancellationToken = default) =>
        SendAsync<PlanningPolicyDto>(Get("policy"), cancellationToken);

    public virtual Task<ApiResult<PlanningPolicyDto>> SetPolicyAsync(PlanningPolicyWrite request, string version, CancellationToken cancellationToken = default) =>
        SendAsync<PlanningPolicyDto>(Write(HttpMethod.Put, "policy", request, version), cancellationToken);

    public virtual Task<ApiResult<List<ModelVersionSummary>>> ListModelsAsync(CancellationToken cancellationToken = default) =>
        SendAsync<List<ModelVersionSummary>>(Get("models"), cancellationToken);

    public virtual Task<ApiResult<ModelVersionDetails>> GetModelAsync(int id, CancellationToken cancellationToken = default) =>
        SendAsync<ModelVersionDetails>(Get(string.Create(CultureInfo.InvariantCulture, $"models/{id}")), cancellationToken);

    public virtual Task<ApiResult<List<ModelSeriesChoice>>> ListModelSeriesAsync(int id, string? search, CancellationToken cancellationToken = default) =>
        SendAsync<List<ModelSeriesChoice>>(Get(string.Create(CultureInfo.InvariantCulture, $"models/{id}/series?take=50")
            + (string.IsNullOrWhiteSpace(search) ? string.Empty : "&search=" + Uri.EscapeDataString(search.Trim()))), cancellationToken);

    /// <summary>"Try a series" (15.11): the forecast of a typed-in history, with the model's for comparison.</summary>
    public virtual Task<ApiResult<PredictionResult>> TrySeriesAsync(PredictionRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<PredictionResult>(Write(HttpMethod.Post, "predictions", request, null), cancellationToken);

    /// <summary>The newest recommendations a filter matches, at most <see cref="ListSize"/>, and the number of all matches.</summary>
    public virtual async Task<ApiResult<RecommendationList>> ListRecommendationsAsync(RecommendationQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        int? total = null;
        var status = string.IsNullOrEmpty(query.Status) ? string.Empty : "&status=" + Uri.EscapeDataString(query.Status);
        var result = await SendAsync<List<RecommendationSummary>>(
            Get(string.Create(CultureInfo.InvariantCulture, $"recommendations?take={ListSize}{status}{Filter(query)}")),
            response => total = response.Headers.TryGetValues(HttpHeaderNames.TotalCount, out var values)
                && int.TryParse(values.FirstOrDefault(), NumberStyles.None, CultureInfo.InvariantCulture, out var count) ? count : null,
            cancellationToken).ConfigureAwait(false);
        return result.Problem is { } problem
            ? ApiResult.Failure<RecommendationList>(problem)
            : ApiResult.Success(new RecommendationList(result.Value!, total ?? result.Value!.Count));
    }

    /// <summary>What accepting every open purchase the filter matches would do (#657); changes nothing.</summary>
    public virtual Task<ApiResult<AcceptBatchPreview>> PreviewBatchAsync(RecommendationQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var filter = Filter(query);
        return SendAsync<AcceptBatchPreview>(Get("recommendations/accept-batch/preview" + (filter.Length == 0 ? string.Empty : "?" + filter[1..])), cancellationToken);
    }

    /// <summary>Accepts at most <see cref="BatchLimits.MaxItems"/> purchases, each on its own (#657).</summary>
    public virtual Task<ApiResult<AcceptBatchResult>> AcceptBatchAsync(IReadOnlyList<AcceptBatchItem> items, CancellationToken cancellationToken = default) =>
        SendAsync<AcceptBatchResult>(Write(HttpMethod.Post, "recommendations/accept-batch", new AcceptBatchRequest(items), null), cancellationToken);

    /// <summary>The filter without the status, as "&amp;name=value" pairs.</summary>
    private static string Filter(RecommendationQuery query)
    {
        var pairs = new (string Name, string? Value)[]
        {
            ("kind", query.Kind),
            ("brandId", query.BrandId?.ToString(CultureInfo.InvariantCulture)),
            ("supplierId", query.SupplierId?.ToString(CultureInfo.InvariantCulture)),
            ("hub", query.Hub?.Trim()),
            ("search", query.Search?.Trim()),
        };
        return string.Concat(pairs.Where(p => !string.IsNullOrEmpty(p.Value)).Select(p => $"&{p.Name}={Uri.EscapeDataString(p.Value!)}"));
    }

    public virtual Task<ApiResult<RecommendationExplanation>> ExplainAsync(long id, CancellationToken cancellationToken = default) =>
        SendAsync<RecommendationExplanation>(Get(string.Create(CultureInfo.InvariantCulture, $"recommendations/{id}/explanation")), cancellationToken);

    public virtual Task<ApiResult<RecommendationExplanation>> AcceptAsync(long id, string version, CancellationToken cancellationToken = default) =>
        SendAsync<RecommendationExplanation>(Write(HttpMethod.Post, string.Create(CultureInfo.InvariantCulture, $"recommendations/{id}/accept"), null, version), cancellationToken);

    public virtual Task<ApiResult<RecommendationExplanation>> OverrideAsync(long id, RecommendationOverride request, string version, CancellationToken cancellationToken = default) =>
        SendAsync<RecommendationExplanation>(Write(HttpMethod.Post, string.Create(CultureInfo.InvariantCulture, $"recommendations/{id}/override"), request, version), cancellationToken);

    public virtual Task<ApiResult<RecommendationExplanation>> RejectAsync(long id, RecommendationRejection request, string version, CancellationToken cancellationToken = default) =>
        SendAsync<RecommendationExplanation>(Write(HttpMethod.Post, string.Create(CultureInfo.InvariantCulture, $"recommendations/{id}/reject"), request, version), cancellationToken);

    public virtual Task<ApiResult<SeriesView>> GetSeriesAsync(short warehouseId, long partId, CancellationToken cancellationToken = default) =>
        SendAsync<SeriesView>(Get(string.Create(CultureInfo.InvariantCulture, $"series?warehouseId={warehouseId}&partId={partId}")), cancellationToken);

    private static HttpRequestMessage Get(string path) => new(HttpMethod.Get, Base + path);

    private static HttpRequestMessage Write(HttpMethod method, string path, object? body, string? version)
    {
        var message = new HttpRequestMessage(method, Base + path);
        if (body is not null)
        {
            message.Content = JsonContent.Create(body, body.GetType());
        }

        if (version is not null)
        {
            message.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        }

        return message;
    }
}
