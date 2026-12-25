using System.ComponentModel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Forecasting.Features.Recommendations;

/// <summary>One item of a batch: accept a purchase as proposed. A command of its own, so it has its own transaction.</summary>
internal sealed record AcceptPurchaseInBatchCommand(long Id, uint? Version) : ICommand;

internal sealed class AcceptPurchaseInBatchHandler(RecommendationDecider decider) : ICommandHandler<AcceptPurchaseInBatchCommand>
{
    public Task<Result> Handle(AcceptPurchaseInBatchCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return decider.DecideAsync(
            new DecideRecommendationCommand(command.Id, DecideRecommendationCommand.Accept, null, null, command.Version), inBatch: true, cancellationToken);
    }
}

/// <summary>
/// Accepts purchases in a batch (#657). It is not a command itself: a command inside a command joins the outer transaction,
/// and here every item commits its decision and its <c>PurchaseRequested</c> message on its own, one after the other on one
/// connection. A refused item does not stop the others. An unexpected error does: what is committed stays, and the answer
/// still names every item, so nothing accepted is lost from sight.
/// </summary>
internal sealed partial class AcceptBatch(ICommandHandler<AcceptPurchaseInBatchCommand> accept, ILogger<AcceptBatch> logger)
{
    public static readonly Error Interrupted = Error.Failure(
        "Forecasting.BatchInterrupted", "An unexpected error stopped the batch at this purchase. Reload the list to see whether it was accepted.");

    public static readonly Error NotAttempted = Error.Failure(
        "Forecasting.BatchNotAttempted", "The batch stopped before this purchase; it is unchanged. Try it again.");

    private static readonly AcceptBatchRequestValidator Validator = new();

    public async Task<Result<AcceptBatchResult>> HandleAsync(AcceptBatchRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var validation = Validator.Validate(request);
        if (!validation.IsValid)
        {
            return new ValidationError(new Dictionary<string, string[]>(validation.ToDictionary()));
        }

        var results = new List<AcceptBatchItemResult>(request.Items.Count);
        var stopped = false;
        foreach (var item in request.Items)
        {
            if (stopped)
            {
                results.Add(Refused(item.Id, NotAttempted));
                continue;
            }

            try
            {
                var result = await accept.Handle(new AcceptPurchaseInBatchCommand(item.Id, Versions.Parse(item.Version)), cancellationToken).ConfigureAwait(false);
                results.Add(result.IsSuccess ? new AcceptBatchItemResult(item.Id, true, null, null) : Refused(item.Id, result.Error));
            }
#pragma warning disable CA1031 // The items before this one are committed: the caller must learn their results, whatever failed here.
            catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
#pragma warning restore CA1031
            {
                LogInterrupted(logger, exception, item.Id, results.Count, request.Items.Count);
                results.Add(Refused(item.Id, Interrupted));
                stopped = true;
            }
        }

        var accepted = results.Count(r => r.Accepted);
        return new AcceptBatchResult(accepted, results.Count - accepted, results);
    }

    private static AcceptBatchItemResult Refused(long id, Error error) => new(id, false, error.Code, error.Description);

    [LoggerMessage(EventId = 5310, Level = LogLevel.Error, Message = "A batch of {Total} purchases stopped at recommendation {RecommendationId} after {Done} items")]
    private static partial void LogInterrupted(ILogger logger, Exception exception, long recommendationId, int done, int total);
}

/// <summary><c>/api/v1/forecasting/recommendations/accept-batch</c> and its preview (#657).</summary>
internal static class AcceptBatchEndpoints
{
    public static void Map(IEndpointRouteBuilder v1)
    {
        v1.MapGet("/recommendations/accept-batch/preview", async (
                IQueryHandler<PreviewBatchQuery, AcceptBatchPreview> handler, CancellationToken cancellationToken,
                [Description("transfer or purchase; both when empty (transfers are then left out).")] string? kind = null,
                [Description("Only the hub that is short.")] short? warehouseId = null,
                [Description("Only parts of this brand.")] short? brandId = null,
                [Description("Only purchases from this supplier.")] int? supplierId = null,
                [Description("Only the hub that is short, by code (for example PNV).")] string? hub = null,
                [Description("Part number or description fragment, case-insensitive.")] string? search = null) =>
                (await handler.Handle(new PreviewBatchQuery(new RecommendationFilter("open", kind, warehouseId, brandId, supplierId, hub, search)), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Forecasting.Recommendation.Decide)
            .WithName("PreviewAcceptBatch")
            .WithSummary("Shows what accepting every matching purchase would do.")
            .WithDescription(
                "Reads the open recommendations that match the filter of the list at one moment and changes nothing: how many purchases can "
                + "be accepted, from how many suppliers and at what total in EUR, each with its version, and the ones a batch leaves out with "
                + "the reason: Transfer, OutOfBrandScope (not one of the caller's brands), NoSupplier or NoEurPrice (no known price in EUR). "
                + "Send exactly these items to POST /recommendations/accept-batch, at most 100 per request. More than 2,000 matches are 400 "
                + "Forecasting.BatchTooLarge: narrow the filter. Needs Forecasting.Recommendation.Decide.")
            .Produces<AcceptBatchPreview>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithResponseExample(StatusCodes.Status200OK, new AcceptBatchPreview(
                2, 1, 1240.50m, [new(513, "9312", "CP-4830", "KLP"), new(514, "9313", "CP-4831", "PNV")], [new(515, "CP-4822", "KLP", BatchRefusals.NoSupplier)]))
            .WithResponseExample(StatusCodes.Status400BadRequest, OpenApiConventions.Problem(PreviewBatchQueryHandler.TooMany));

        v1.MapPost("/recommendations/accept-batch", async (AcceptBatchRequest request, AcceptBatch batch, CancellationToken cancellationToken) =>
                (await batch.HandleAsync(request, cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Forecasting.Recommendation.Decide)
            .WithName("AcceptRecommendationBatch")
            .WithSummary("Accepts up to 100 purchase recommendations as proposed.")
            .WithDescription(
                "Decides every item on its own, in its own transaction with its PurchaseRequested message, by the rules of accepting one "
                + "recommendation; a refused item does not stop the others. The answer is 200 with every item's result in the order of the "
                + "request. Codes of a refusal: Database.ConcurrencyConflict (changed since it was read, also when the same request is sent "
                + "again: nothing is ordered twice), SS300 (not open), Forecasting.OutOfBrandScope, Forecasting.NoSupplier, "
                + "Forecasting.NoEurPrice (no known price in EUR), Forecasting.NotAPurchase (a transfer), Forecasting.RecommendationNotFound, "
                + "Catalog.VersionRequired (the version is not a number). After an unexpected error the item has Forecasting.BatchInterrupted "
                + "and the ones after it Forecasting.BatchNotAttempted. Accepted means recorded and awaiting fulfilment: Procurement adds the "
                + "line to the supplier's draft order of the hub afterwards, and when it refuses, the recommendation is open again with the "
                + "reason in its history. No item, more than 100, an item without a version or the same id twice is 400 and nothing is "
                + "decided. KPI-04 counts these decisions and shows the individual ones apart. Needs Forecasting.Recommendation.Decide.")
            .Accepts<AcceptBatchRequest>("application/json")
            .Produces<AcceptBatchResult>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithRequestExample(new AcceptBatchRequest([new(513, "9312"), new(515, "9314")]))
            .WithResponseExample(StatusCodes.Status200OK, new AcceptBatchResult(1, 1,
                [new(513, true, null, null), new(515, false, RecommendationDecider.NoSupplier.Code, RecommendationDecider.NoSupplier.Description)]));
    }
}
