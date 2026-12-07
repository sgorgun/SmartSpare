using SmartSpare.Infrastructure.Messaging.Outbox;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.Modules.Inventory.Contracts;
using SmartSpare.Modules.Procurement.Contracts;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Messaging;

/// <summary>
/// An approved transfer that fulfils a recommendation (#14): the recommendation names its transfer order. Transfers created by
/// hand (no recommendation) are ignored.
/// </summary>
[IntegrationEventConsumer(Name)]
internal sealed class TransferApprovedConsumer(RecommendationDecisions decisions) : IIntegrationEventConsumer<TransferApproved>
{
    public const string Name = "forecasting.transfer-approved";

    public Task Handle(TransferApproved integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        return integrationEvent.RecommendationId is { } id
            ? decisions.LinkAsync(id, integrationEvent.TransferOrderId, null, cancellationToken)
            : Task.CompletedTask;
    }
}

/// <summary>
/// Inventory could not fulfil the transfer (SS200/SS201: the donor's stock or safety buffer, or an archived hub, route or part):
/// the recommendation returns to open with Inventory's message in the audit trail (UC01, compensating action).
/// </summary>
[IntegrationEventConsumer(Name)]
internal sealed class TransferRejectedConsumer(RecommendationDecisions decisions) : IIntegrationEventConsumer<TransferRejected>
{
    public const string Name = "forecasting.transfer-rejected";

    public Task Handle(TransferRejected integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        return decisions.ReopenAsync(integrationEvent.RecommendationId, $"Transfer refused by Inventory ({integrationEvent.ErrorCode}): {integrationEvent.Message}", cancellationToken);
    }
}

/// <summary>
/// The transfer of a recommendation was cancelled in Inventory: the shortage is not covered any more, so the recommendation
/// returns to open, with the cancellation's reason in the audit trail; the next run supersedes it if it is out of date.
/// </summary>
[IntegrationEventConsumer(Name)]
internal sealed class TransferCancelledConsumer(RecommendationDecisions decisions) : IIntegrationEventConsumer<TransferCancelled>
{
    public const string Name = "forecasting.transfer-cancelled";

    public Task Handle(TransferCancelled integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        return integrationEvent.RecommendationId is { } id
            ? decisions.ReopenAsync(id, $"Transfer {integrationEvent.Number} cancelled in Inventory: {integrationEvent.Reason}", cancellationToken)
            : Task.CompletedTask;
    }
}

/// <summary>
/// Procurement's answer to a purchase request (#14): accepted, the recommendation names the draft order; refused, it returns
/// to open with Procurement's message in the audit trail.
/// </summary>
[IntegrationEventConsumer(Name)]
internal sealed class PurchaseRequestAnsweredConsumer(RecommendationDecisions decisions) : IIntegrationEventConsumer<PurchaseRequestAnswered>
{
    public const string Name = "forecasting.purchase-request-answered";

    public Task Handle(PurchaseRequestAnswered integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        return integrationEvent.Accepted && integrationEvent.PurchaseOrderId is { } order
            ? decisions.LinkAsync(integrationEvent.RecommendationId, null, order, cancellationToken)
            : decisions.ReopenAsync(integrationEvent.RecommendationId, $"Purchase refused by Procurement ({integrationEvent.ErrorCode}): {integrationEvent.Message}", cancellationToken);
    }
}
