using System.Globalization;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Infrastructure.Security;
using SmartSpare.Modules.Forecasting.Contracts;
using SmartSpare.Modules.Forecasting.Domain.Recommendations;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;
using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Forecasting.Features.Recommendations;

/// <summary>
/// The rules of a decision on a recommendation, the same for a single decision and for an item of a batch (#14, #657). The
/// endpoint's policy checked <c>Forecasting.Recommendation.Decide</c>; here the version read and the brand scope of the part
/// (unless <c>DecideAnyBrand</c>) are checked, then <c>forecast.record_recommendation_decision</c> records the decision,
/// checking both again in the database. An accepted or overridden transfer writes <see cref="TransferRequested"/>, a purchase
/// <see cref="PurchaseRequested"/>, to the outbox in the same transaction (the caller's command); Inventory or Procurement
/// answers, and the recommendation then names its document or returns to open. Until then it is accepted and "awaiting
/// fulfilment". A batch also refuses transfers and purchases without a known EUR price (<see cref="BatchAcceptance"/>).
/// </summary>
internal sealed class RecommendationDecider(
    RecommendationDecisions decisions, IUnitOfWork<ForecastingDbContext> unitOfWork, DecisionScope scope, ICurrentUser user, TimeProvider time)
{
    public static readonly Error OutOfBrandScope = Error.Forbidden(
        "Forecasting.OutOfBrandScope", "Every part of the recommendation must belong to one of your brands.");

    public static readonly Error SameQuantity = Error.Validation(
        "Forecasting.OverrideSameQuantity", "Overriding needs another quantity than the proposed one; to keep the proposal, accept it.");

    public static readonly Error NoSupplier = Error.Conflict(
        "Forecasting.NoSupplier", "The part has no primary supplier, so the purchase cannot be ordered; give the part a primary supplier, or reject the recommendation.");

    public static readonly Error Stale = Error.Conflict("Database.ConcurrencyConflict", "The record was changed by someone else. Reload it and try again.");

    public static readonly Error NotAPurchase = Error.Conflict(
        "Forecasting.NotAPurchase", "Only purchases can be accepted in a batch; decide the transfer on its own.");

    public static readonly Error NoEurPrice = Error.Conflict(
        "Forecasting.NoEurPrice", "The purchase has no known price in EUR, so it cannot be accepted in a batch; decide it on its own.");

    public async Task<Result> DecideAsync(DecideRecommendationCommand command, bool inBatch, CancellationToken cancellationToken)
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

        if (!string.Equals(target.Version, version.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal))
        {
            return Stale;
        }

        var inScope = await scope.AllowsAsync(target.BrandId).ConfigureAwait(false);
        if (Refusal(command, target, inScope, inBatch) is { } refusal)
        {
            return refusal;
        }

        var quantity = command.Decision == DecideRecommendationCommand.Override ? command.Quantity : null;
        var reason = command.Decision == DecideRecommendationCommand.Accept ? null : command.Reason?.Trim();
        await decisions.RecordAsync(target.Id, command.Decision, quantity, reason, inBatch, cancellationToken).ConfigureAwait(false);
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
        return Result.Success();
    }

    /// <summary>
    /// The first rule the decision breaks, or <see langword="null"/>. That only an open recommendation can be decided is the
    /// database's check (SS300), under its row lock.
    /// </summary>
    internal static Error? Refusal(DecideRecommendationCommand command, DecisionTarget target, bool inScope, bool inBatch)
    {
        if (!inScope)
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

        return inBatch
            ? BatchAcceptance.Refusal(new BatchCandidate(
                target.Id, target.Version, target.Status, target.Kind, inScope, target.NoSupplier, target.SupplierId, target.EstimatedCostEur)) switch
            {
                BatchRefusal.Transfer => NotAPurchase,
                BatchRefusal.NoEurPrice => NoEurPrice,
                _ => null,
            }
            : null;
    }
}
