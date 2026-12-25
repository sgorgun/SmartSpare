using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Web.Client.Http;

namespace SmartSpare.Web.Client.Features.Forecasting;

/// <summary>What the planner confirms: exactly these purchases and versions are sent, whatever changes meanwhile (#657).</summary>
public sealed record BatchPlan(IReadOnlyList<BatchPurchase> Purchases, int Suppliers, decimal TotalEur, IReadOnlyList<LeftOutRecommendation> LeftOut)
{
    public static BatchPlan From(AcceptBatchPreview preview)
    {
        ArgumentNullException.ThrowIfNull(preview);
        return new BatchPlan(preview.Items, preview.Suppliers, preview.TotalEur, preview.LeftOut);
    }

    /// <summary>The plan of the chosen cards; <paramref name="leftOut"/> are the open ones "select all shown" passed over.</summary>
    public static BatchPlan From(IReadOnlyCollection<RecommendationSummary> chosen, IEnumerable<RecommendationSummary> leftOut)
    {
        ArgumentNullException.ThrowIfNull(chosen);
        return new BatchPlan(
            [.. chosen.Select(c => new BatchPurchase(c.Id, c.Version, c.OemPartNumber, c.Hub))],
            chosen.Select(c => c.SupplierId).Distinct().Count(), chosen.Sum(c => c.EstimatedCostEur ?? 0),
            [.. leftOut.Select(c => new LeftOutRecommendation(c.Id, c.OemPartNumber, c.Hub, c.BatchRefusal!))]);
    }
}

/// <summary>A purchase that was not accepted, and why.</summary>
public sealed record BatchRefusalLine(BatchPurchase Purchase, string Message);

/// <summary>
/// Sends a plan in requests of at most <see cref="BatchLimits.MaxItems"/>, one after the other, and collects the results.
/// When a request itself fails it stops: the purchases of that request may or may not be accepted, the later ones were not sent.
/// </summary>
public sealed class BatchRun(ForecastingClient client, BatchPlan plan)
{
    private readonly List<BatchRefusalLine> _refused = [];

    public int Total => plan.Purchases.Count;

    /// <summary>Purchases whose result is known.</summary>
    public int Done { get; private set; }

    public int Accepted { get; private set; }

    public IReadOnlyList<BatchRefusalLine> Refused => _refused;

    /// <summary>The purchases of a request that failed as a whole; their state is unknown until the list is reloaded.</summary>
    public int Unknown { get; private set; }

    /// <summary>The purchases that were not sent because an earlier request failed.</summary>
    public int NotSent { get; private set; }

    /// <summary>The problem of the failed request; null when the connection failed before an answer came.</summary>
    public ProblemInfo? Problem { get; private set; }

    public async Task RunAsync(Action progress, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(progress);
        foreach (var chunk in plan.Purchases.Chunk(BatchLimits.MaxItems))
        {
            var result = await SendAsync(chunk, cancellationToken);
            if (result?.Value is not { } answer)
            {
                Problem = result?.Problem;
                Unknown = chunk.Length;
                NotSent = Total - Done - chunk.Length;
                return;
            }

            var byId = chunk.ToDictionary(p => p.Id);
            Accepted += answer.Accepted;
            _refused.AddRange(answer.Results.Where(r => !r.Accepted).Select(r => new BatchRefusalLine(byId[r.Id], r.Message ?? r.Code ?? string.Empty)));
            Done += chunk.Length;
            progress();
        }
    }

    private async Task<ApiResult<AcceptBatchResult>?> SendAsync(BatchPurchase[] chunk, CancellationToken cancellationToken)
    {
        try
        {
            return await client.AcceptBatchAsync([.. chunk.Select(p => new AcceptBatchItem(p.Id, p.Version))], cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            return null;
        }
    }
}
