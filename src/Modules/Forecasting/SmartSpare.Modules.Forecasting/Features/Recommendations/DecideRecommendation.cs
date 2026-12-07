using System.ComponentModel;
using FluentValidation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Infrastructure.Security;
using SmartSpare.Modules.Forecasting.Contracts;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;
using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;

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

/// <summary>The brands of a recommendation's part, for the brand scope of the decision (STAGE_3_PLAN 3.3).</summary>
internal sealed record RecommendationBrands(IReadOnlySet<short> BrandIds) : IBrandScoped;

/// <summary>
/// Decides a recommendation (UC01 steps 10-11, US13, KPI-04, #14, STAGE_8_PLAN 6). The endpoint's policy checked
/// <c>Forecasting.Recommendation.Decide</c>; here the version read (If-Match) and the brand scope of the part (unless
/// <c>DecideAnyBrand</c>) are checked, then <c>forecast.record_recommendation_decision</c> records it, checking both again in the
/// database. An accepted or overridden transfer writes <see cref="TransferRequested"/>, a purchase <see cref="PurchaseRequested"/>,
/// to the outbox in the same transaction; Inventory or Procurement answers, and the recommendation then names its document or
/// returns to open. Until then it is accepted and "awaiting fulfilment".
/// </summary>
internal sealed class DecideRecommendationHandler(
    RecommendationDecisions decisions, IUnitOfWork<ForecastingDbContext> unitOfWork, IAuthorizationService authorization, IHttpContextAccessor http,
    ICurrentUser user, TimeProvider time, IQueryHandler<GetRecommendationExplanationQuery, RecommendationExplanation> explain)
    : ICommandHandler<DecideRecommendationCommand, RecommendationExplanation>
{
    public static readonly Error OutOfBrandScope = Error.Forbidden(
        "Forecasting.OutOfBrandScope", "Every part of the recommendation must belong to one of your brands.");

    public static readonly Error SameQuantity = Error.Validation(
        "Forecasting.OverrideSameQuantity", "Overriding needs another quantity than the proposed one; to keep the proposal, accept it.");

    public static readonly Error NoSupplier = Error.Conflict(
        "Forecasting.NoSupplier", "The part has no primary supplier, so the purchase cannot be ordered; give the part a primary supplier, or reject the recommendation.");

    public static readonly Error Stale = Error.Conflict("Database.ConcurrencyConflict", "The record was changed by someone else. Reload it and try again.");

    public async Task<Result<RecommendationExplanation>> Handle(DecideRecommendationCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.Version is not { } version)
        {
            return CatalogErrors.VersionRequired;
        }

        var target = await decisions.FindAsync(command.Id, cancellationToken).ConfigureAwait(false);
        if (target is null)
        {
            return RecommendationExplanationQueryHandler.NotFound;
        }

        if (!string.Equals(target.Version, version.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal))
        {
            return Stale;
        }

        var principal = http.HttpContext?.User;
        var brands = new RecommendationBrands(target.BrandId is { } brand ? new HashSet<short> { brand } : []);
        if (principal is null || !(await authorization.AuthorizeAsync(principal, brands, BrandScopeRequirements.DecideRecommendationScope).ConfigureAwait(false)).Succeeded)
        {
            return OutOfBrandScope;
        }

        if (command.Decision == DecideRecommendationCommand.Override && command.Quantity == target.RecommendedQty)
        {
            return SameQuantity;
        }

        if (command.Decision != DecideRecommendationCommand.Reject && target.NoSupplier)
        {
            return NoSupplier;
        }

        var quantity = command.Decision == DecideRecommendationCommand.Override ? command.Quantity : null;
        var reason = command.Decision == DecideRecommendationCommand.Accept ? null : command.Reason?.Trim();
        await decisions.RecordAsync(target.Id, command.Decision, quantity, reason, cancellationToken).ConfigureAwait(false);
        if (command.Decision != DecideRecommendationCommand.Reject)
        {
            var actor = user.UserId ?? throw new InvalidOperationException("A decision needs a signed-in user.");
            var qty = quantity ?? target.RecommendedQty;
            var overrideReason = command.Decision == DecideRecommendationCommand.Override ? reason : null;
            var now = time.GetUtcNow();
            unitOfWork.AddIntegrationEvent(target.Kind == "transfer"
                ? new TransferRequested(target.Id, target.DonorWarehouseId!.Value, target.WarehouseId, target.PartId, qty, target.RecommendedQty, overrideReason, actor, now)
                : new PurchaseRequested(target.Id, target.SupplierId!.Value, target.WarehouseId, target.PartId, qty, target.RecommendedQty, overrideReason, actor, now));
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await explain.Handle(new GetRecommendationExplanationQuery(target.Id), cancellationToken).ConfigureAwait(false);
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
            .WithResponseExample(StatusCodes.Status403Forbidden, OpenApiConventions.Problem(DecideRecommendationHandler.OutOfBrandScope))
            .WithResponseExample(StatusCodes.Status409Conflict, OpenApiConventions.Problem(DecideRecommendationHandler.NoSupplier));
}
