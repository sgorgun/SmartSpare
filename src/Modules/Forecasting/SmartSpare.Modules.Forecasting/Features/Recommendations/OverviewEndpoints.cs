using System.ComponentModel;
using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartSpare.ApiContracts;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;

namespace SmartSpare.Modules.Forecasting.Features.Recommendations;

/// <summary>The lists behind the forecasting screens (STAGE_8_PLAN 9, PR 8j): recent runs, recommendations and one series.</summary>
internal static class OverviewEndpoints
{
    private static readonly ForecastRunSummary RunExample = new(
        41, "Succeeded", "scheduler", new DateTimeOffset(2026, 12, 7, 5, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 7, 5, 0, 9, TimeSpan.Zero),
        new DateOnly(2026, 12, 7), 7219, new DateTimeOffset(2026, 12, 7, 5, 0, 2, TimeSpan.Zero), 186, 1020, 0, 0, 60, 970, null);

    private static readonly RecommendationSummary RecommendationExample = new(
        512, "Transfer", "Open", new DateTimeOffset(2026, 12, 7, 5, 0, 9, TimeSpan.Zero), 2, "PNV", 4821, "CP-4821", "Hydraulic filter", "CLAAS",
        3.4m, 8m, 6.8m, 3.8m, -11m, 11m, "KLP", null, false, 45m, 235m, false, "9311");

    public static void Map(IEndpointRouteBuilder v1)
    {
        v1.MapGet("/runs", async (
                IQueryHandler<ListForecastRunsQuery, IReadOnlyList<ForecastRunSummary>> handler, CancellationToken cancellationToken,
                [Description("How many of the latest runs, 1 to 100.")] int take = 10) =>
                (await handler.Handle(new ListForecastRunsQuery(take), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Forecasting.Forecast.View)
            .WithName("ListForecastRuns")
            .WithSummary("Lists the latest forecast runs.")
            .WithDescription("Newest first: the state, the series forecast, the moment the inputs describe (the planning snapshot), the proposals made and the duration of each phase (NFR02). Needs Forecasting.Forecast.View.")
            .Produces<IReadOnlyList<ForecastRunSummary>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithResponseExample(StatusCodes.Status200OK, new[] { RunExample });

        v1.MapGet("/recommendations", async (
                IQueryHandler<ListRecommendationsQuery, RecommendationList> handler, HttpContext http, CancellationToken cancellationToken,
                [Description("open, accepted, overridden, rejected or expired; all when empty.")] string? status = null,
                [Description("transfer or purchase; both when empty.")] string? kind = null,
                [Description("Only the hub that is short.")] short? warehouseId = null,
                [Description("Only parts of this brand.")] short? brandId = null,
                [Description("Only the hub that is short, by code (for example PNV).")] string? hub = null,
                [Description("Part number or description fragment, case-insensitive.")] string? search = null,
                [Description("At most this many, 1 to 500.")] int take = 100,
                [Description("Only purchases from this supplier.")] int? supplierId = null) =>
            {
                var list = await handler.Handle(
                    new ListRecommendationsQuery(new RecommendationFilter(status, kind, warehouseId, brandId, supplierId, hub, search), take), cancellationToken).ConfigureAwait(false);
                if (list.IsFailure)
                {
                    return list.Error.ToProblem();
                }

                http.Response.Headers[HttpHeaderNames.TotalCount] = list.Value.Total.ToString(CultureInfo.InvariantCulture);
                return Results.Ok(list.Value.Items);
            })
            .RequireAuthorization(Permissions.Forecasting.Forecast.View)
            .WithName("ListRecommendations")
            .WithSummary("Lists recommendations.")
            .WithDescription("Newest first, by status, kind, hub (id or code), brand, supplier and a part number or description fragment: the position with its four drivers (a)-(d), the proposal, the donor or supplier, the cost and saving, whether it is awaiting fulfilment, the version for deciding and why the caller cannot accept it in a batch (BatchRefusal). The header X-Total-Count has the number of all matches, also above take. Reads are not brand-scoped; deciding is. Needs Forecasting.Forecast.View.")
            .Produces<IReadOnlyList<RecommendationSummary>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithResponseExample(StatusCodes.Status200OK, new[] { RecommendationExample });

        v1.MapGet("/models/{id:int}/series", async (
                [Description("Model version id.")] int id,
                IQueryHandler<ListModelSeriesQuery, IReadOnlyList<ModelSeriesChoice>> handler, CancellationToken cancellationToken,
                [Description("Part number fragment or hub code.")] string? search = null,
                [Description("At most this many, 1 to 200.")] int take = 50) =>
                (await handler.Handle(new ListModelSeriesQuery(id, search, take), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Forecasting.Model.View)
            .WithName("ListModelSeries")
            .WithSummary("Lists the series of a model version's class with the method each chose.")
            .WithDescription("Searchable by part number fragment or hub code (STAGE_8_PLAN 15.5): the method chosen on validation, the best baseline served while the class fails the gate, and the series' validation RMSSE. A version that does not exist is 404 Forecasting.ModelNotFound. Needs Forecasting.Model.View.")
            .Produces<IReadOnlyList<ModelSeriesChoice>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithResponseExample(StatusCodes.Status200OK, new[] { new ModelSeriesChoice("KLP", 4821, "CP-4821", "INTERMITTENT", "tsb", "tsb", 0.71m) });

        v1.MapGet("/series", async (
                [Description("Hub id.")] short warehouseId, [Description("Part id.")] long partId,
                IQueryHandler<GetSeriesQuery, SeriesView> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new GetSeriesQuery(warehouseId, partId), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Forecasting.Forecast.View)
            .WithName("GetSeries")
            .WithSummary("Reads one part's series at one hub.")
            .WithDescription("Up to 52 finished weeks of demand (sales and repairs, and the planned service kits apart) from the first week with demand on, a week without demand as 0; the latest succeeded run's weekly forecast with its 80 % band and maintenance, the method, class, sigma, pooling group, safety stock and reorder point. A part the hub never had demand or a forecast for is 404 Forecasting.SeriesNotFound. Needs Forecasting.Forecast.View.")
            .Produces<SeriesView>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithResponseExample(StatusCodes.Status404NotFound, OpenApiConventions.Problem(OverviewQueryHandler.UnknownSeries));
    }
}
