using Microsoft.EntityFrameworkCore;
using SmartSpare.Infrastructure.Messaging.Outbox;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Contracts;
using SmartSpare.Modules.Procurement.Contracts;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;

namespace SmartSpare.Modules.Procurement.Infrastructure.Messaging;

/// <summary>
/// Fulfils <see cref="PurchaseRequested"/> (US13, UC01 A1, #14, STAGE_8_PLAN 6): adds the recommendation's line to the
/// consolidated draft order of the supplier and hub as the deciding user, for attribution only (ADR 0024), and answers
/// <see cref="PurchaseRequestAnswered"/> in the inbox's transaction: accepted with the order, or refused with the database's
/// code and message (an archived supplier or hub, a part the supplier does not offer, terms or a price that do not fit).
/// A redelivered request finds the order its line went into (<c>procurement.purchase_request</c>).
/// </summary>
[IntegrationEventConsumer(Name)]
internal sealed class PurchaseRequestedConsumer(ProcurementDbContext db, IUnitOfWork<ProcurementDbContext> unitOfWork)
    : IIntegrationEventConsumer<PurchaseRequested>
{
    public const string Name = "procurement.purchase-request";

    public async Task Handle(PurchaseRequested integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var e = integrationEvent;
        var outcome = (await db.Database.SqlQuery<PurchaseRequestOutcome>(
                $"SELECT purchase_order_id, purchase_order_number, error_code, message FROM procurement.fulfil_purchase_request({e.RecommendationId}, {e.SupplierId}, {e.WarehouseId}, {e.PartId}, {e.Quantity}, {e.ProposedQuantity}, {e.OverrideReason})")
            .ToListAsync(cancellationToken).ConfigureAwait(false)).Single();
        unitOfWork.AddIntegrationEvent(outcome.PurchaseOrderId is { } id
            ? new PurchaseRequestAnswered(e.RecommendationId, true, id, outcome.PurchaseOrderNumber, null, null)
            : new PurchaseRequestAnswered(e.RecommendationId, false, null, null, outcome.ErrorCode ?? "SS400", outcome.Message ?? "The purchase was refused."));
    }

    /// <summary>The order the line went into, or the refusal (<c>procurement.fulfil_purchase_request</c>).</summary>
    internal sealed record PurchaseRequestOutcome(long? PurchaseOrderId, string? PurchaseOrderNumber, string? ErrorCode, string? Message);
}
