using System.ComponentModel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;

namespace SmartSpare.Modules.Forecasting.Features.Recommendations;

/// <summary>The recommendation endpoints under <c>/api/v1/forecasting/recommendations</c> (PR 8h; the decisions follow in 8i, #14).</summary>
internal static class RecommendationEndpoints
{
    private static readonly RecommendationExplanation Example = new(
        512, "Transfer", "Open", new DateTimeOffset(2026, 12, 7, 5, 4, 0, TimeSpan.Zero), 41, "v7.2", "PNV", 4821, "CP-4821", "Hydraulic filter", "CLAAS",
        [
            new("a", "Base demand over the review period", 3.4m, 15.5m),
            new("b", "Maintenance reserve over review period and lead time", 8m, 36.4m),
            new("c", "Lead-time buffer: base demand during the lead time", 6.8m, 30.9m),
            new("d", "Safety stock", 3.8m, 17.3m),
        ],
        22m, 6m, 5m, -11m, 11m, 11m,
        new RecommendationMethod("tsb", "Intermittent", false, 0.71m, 0.74m, "tsb_fasttree", 0.76m, "ma3", 0.81m),
        new RecommendationPolicy(2m, "supplier", 1.645m, 1, 1.3m, "computed"),
        [new(new DateOnly(2026, 12, 7), 3.4m, 4m, 7.4m, 4.1m, 11.2m)],
        [new(new DateOnly(2026, 11, 30), 2m)],
        [new(new DateOnly(2026, 12, 7), "projected", 4m, 3)],
        new RecommendationSource("KLP", 6m, null, false, null, null, null, 45m, 280m, 235m));

    public static void Map(IEndpointRouteBuilder v1)
    {
        v1.MapGet("/recommendations/{id:long}/explanation", async (
                [Description("Recommendation id.")] long id,
                IQueryHandler<GetRecommendationExplanationQuery, RecommendationExplanation> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new GetRecommendationExplanationQuery(id), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Forecasting.Forecast.View)
            .WithName("ExplainRecommendation")
            .WithSummary("Explains a recommendation (NFR08).")
            .WithDescription(
                "Why the forecast run proposed this transfer or purchase: the requirement's four drivers with their shares, (a) base demand "
                + "over the review period, (b) the maintenance reserve over review period and lead time, (c) the lead-time buffer and (d) "
                + "safety stock; available and in transit; net = available + in transit - (a + b + c + d); the method that forecast the "
                + "hub and part with its validation RMSSE against the runner-up and the best of the BA's five, and whether the gate "
                + "promoted the class's choice; lead time and its source, z, the review period and sigma; the weekly forecast with its 80 % "
                + "interval, the 26 weeks of demand before it and the maintenance lines; the donor hub and route (at most 24 h) or the "
                + "supplier's terms (MOQ, pack, price; a part without a primary supplier is flagged), with the cost and, for a transfer, the "
                + "purchase it saves. Everything as of the run, from Forecasting's own data. A recommendation that does not exist is 404 "
                + "Forecasting.RecommendationNotFound. Needs Forecasting.Forecast.View.")
            .Produces<RecommendationExplanation>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithResponseExample(StatusCodes.Status200OK, Example)
            .WithResponseExample(StatusCodes.Status404NotFound, OpenApiConventions.Problem(RecommendationExplanationQueryHandler.NotFound));
    }
}
