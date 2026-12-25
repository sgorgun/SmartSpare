using System.ComponentModel;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Forecasting.Features.Recommendations;

/// <summary>A planner's decision on a recommendation: accept, override (another quantity, with a reason) or reject (with a reason).</summary>
internal sealed record DecideRecommendationCommand(long Id, string Decision, decimal? Quantity, string? Reason, uint? Version) : ICommand<RecommendationExplanation>
{
    public const string Accept = "accept";
    public const string Override = "override";
    public const string Reject = "reject";
}

internal sealed class DecideRecommendationCommandValidator : AbstractValidator<DecideRecommendationCommand>
{
    public DecideRecommendationCommandValidator()
    {
        When(c => c.Decision == DecideRecommendationCommand.Override, () =>
            RuleFor(c => new RecommendationOverride(c.Quantity ?? 0, c.Reason ?? string.Empty)).SetValidator(new RecommendationOverrideValidator()).OverridePropertyName(string.Empty));
        When(c => c.Decision == DecideRecommendationCommand.Reject, () =>
            RuleFor(c => new RecommendationRejection(c.Reason ?? string.Empty)).SetValidator(new RecommendationRejectionValidator()).OverridePropertyName(string.Empty));
    }
}

/// <summary>
/// Decides a recommendation (UC01 steps 10-11, US13, KPI-04, #14, STAGE_8_PLAN 6) and answers with its explanation. The rules
/// are <see cref="RecommendationDecider"/>'s.
/// </summary>
internal sealed class DecideRecommendationHandler(
    RecommendationDecider decider, IQueryHandler<GetRecommendationExplanationQuery, RecommendationExplanation> explain)
    : ICommandHandler<DecideRecommendationCommand, RecommendationExplanation>
{
    public async Task<Result<RecommendationExplanation>> Handle(DecideRecommendationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var decided = await decider.DecideAsync(command, inBatch: false, cancellationToken).ConfigureAwait(false);
        return decided.IsFailure
            ? decided.Error
            : await explain.Handle(new GetRecommendationExplanationQuery(command.Id), cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>The decide endpoints under <c>/api/v1/forecasting/recommendations/{id}</c> (PR 8i, #14).</summary>
internal static class DecideRecommendationEndpoints
{
    private const string Rules =
        " Needs If-Match with the version of the explanation (missing: 400 Catalog.VersionRequired; stale: 409 "
        + "Database.ConcurrencyConflict), Forecasting.Recommendation.Decide and the part's brand among the user's brands unless "
        + "Forecasting.Recommendation.DecideAnyBrand (403 Forecasting.OutOfBrandScope); the database checks both again (SS301). Only an "
        + "open recommendation can be decided (409 SS300). Accepting or overriding a transfer asks Inventory to create and approve it "
        + "(TransferRequested), a purchase asks Procurement to add the line to the draft order of the supplier and hub "
        + "(PurchaseRequested): the answer arrives asynchronously, and until then the recommendation is accepted and awaiting "
        + "fulfilment. When Inventory or Procurement refuses (the donor's stock or safety buffer, the supplier's terms), the "
        + "recommendation returns to open with the reason in its history. A purchase without a supplier cannot be accepted "
        + "(409 Forecasting.NoSupplier).";

    public static void Map(IEndpointRouteBuilder v1)
    {
        Decision(v1, "accept", DecideRecommendationCommand.Accept, "Accepts a recommendation as proposed.", (id, ifMatch, _) =>
            new DecideRecommendationCommand(id, DecideRecommendationCommand.Accept, null, null, Versions.Parse(ifMatch)));

        v1.MapPost("/recommendations/{id:long}/override", async (
                [Description("Recommendation id.")] long id, RecommendationOverride request,
                [Description("The version read, as its ETag.")][FromHeader(Name = "If-Match")] string? ifMatch,
                ICommandHandler<DecideRecommendationCommand, RecommendationExplanation> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new DecideRecommendationCommand(id, DecideRecommendationCommand.Override, request.Quantity, request.Reason, Versions.Parse(ifMatch)), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .Decide("OverrideRecommendation", "Overrides a recommendation with another quantity and a reason.",
                "Records the quantity the planner chose instead of the proposal (KPI-04), with the reason; the quantity is above zero, not the proposed one (400 Forecasting.OverrideSameQuantity), at most three decimals." + Rules)
            .Accepts<RecommendationOverride>("application/json")
            .WithRequestExample(new RecommendationOverride(8m, "Two units are already on a truck from Vilnius."));

        v1.MapPost("/recommendations/{id:long}/reject", async (
                [Description("Recommendation id.")] long id, RecommendationRejection request,
                [Description("The version read, as its ETag.")][FromHeader(Name = "If-Match")] string? ifMatch,
                ICommandHandler<DecideRecommendationCommand, RecommendationExplanation> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new DecideRecommendationCommand(id, DecideRecommendationCommand.Reject, null, request.Reason, Versions.Parse(ifMatch)), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .Decide("RejectRecommendation", "Rejects a recommendation with a reason.", "Nothing is transferred or ordered; the reason is kept (KPI-04)." + Rules)
            .Accepts<RecommendationRejection>("application/json")
            .WithRequestExample(new RecommendationRejection("The customer cancelled the service order behind this demand."));
    }

    private static void Decision(
        IEndpointRouteBuilder v1, string path, string decision, string summary, Func<long, string?, string, DecideRecommendationCommand> command) =>
        v1.MapPost($"/recommendations/{{id:long}}/{path}", async (
                [Description("Recommendation id.")] long id,
                [Description("The version read, as its ETag.")][FromHeader(Name = "If-Match")] string? ifMatch,
                ICommandHandler<DecideRecommendationCommand, RecommendationExplanation> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(command(id, ifMatch, decision), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .Decide("AcceptRecommendation", summary, "Accepts the proposed quantity; no body is needed." + Rules);

    private static RouteHandlerBuilder Decide(this RouteHandlerBuilder builder, string name, string summary, string description) =>
        builder
            .RequireAuthorization(Permissions.Forecasting.Recommendation.Decide)
            .WithName(name)
            .WithSummary(summary)
            .WithDescription(description)
            .Produces<RecommendationExplanation>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithResponseExample(StatusCodes.Status403Forbidden, OpenApiConventions.Problem(RecommendationDecider.OutOfBrandScope))
            .WithResponseExample(StatusCodes.Status409Conflict, OpenApiConventions.Problem(RecommendationDecider.NoSupplier));
}
