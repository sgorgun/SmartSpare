using System.Globalization;
using System.Net.Http.Json;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Web.Client.Http;

namespace SmartSpare.Web.Client.Features.Forecasting;

/// <summary>The Forecasting API, <c>/api/v1/forecasting</c> (STAGE_8_PLAN 9: the overview, models, series and recommendations).</summary>
public class ForecastingClient(HttpClient http) : ApiClientBase(http)
{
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

    public virtual Task<ApiResult<List<RecommendationSummary>>> ListRecommendationsAsync(
        string? status, string? kind, short? warehouseId, short? brandId, string? hub = null, string? search = null,
        CancellationToken cancellationToken = default)
    {
        var query = new List<string> { "take=200" };
        if (!string.IsNullOrEmpty(status))
        {
            query.Add("status=" + Uri.EscapeDataString(status));
        }

        if (!string.IsNullOrEmpty(kind))
        {
            query.Add("kind=" + Uri.EscapeDataString(kind));
        }

        if (warehouseId is { } hubId)
        {
            query.Add(string.Create(CultureInfo.InvariantCulture, $"warehouseId={hubId}"));
        }

        if (brandId is { } brand)
        {
            query.Add(string.Create(CultureInfo.InvariantCulture, $"brandId={brand}"));
        }

        if (!string.IsNullOrWhiteSpace(hub))
        {
            query.Add("hub=" + Uri.EscapeDataString(hub.Trim()));
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            query.Add("search=" + Uri.EscapeDataString(search.Trim()));
        }

        return SendAsync<List<RecommendationSummary>>(Get("recommendations?" + string.Join("&", query)), cancellationToken);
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
