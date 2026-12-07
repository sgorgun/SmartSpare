using Microsoft.EntityFrameworkCore;
using SmartSpare.Infrastructure.Messaging.Outbox;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Contracts;
using SmartSpare.Modules.Inventory.Contracts;
using SmartSpare.Modules.Inventory.Domain.Transfers;
using SmartSpare.Modules.Inventory.Infrastructure.Persistence;

namespace SmartSpare.Modules.Inventory.Features.Transfers;

/// <summary>
/// Fulfils <see cref="TransferRequested"/> (UC01 steps 10-11, #14, STAGE_8_PLAN 6): creates and approves the transfer of the
/// recommendation as the deciding user, for attribution only (ADR 0024: the decision, its permission and brand scope were
/// checked when it was made), and answers in the inbox's transaction: <see cref="TransferApproved"/> with the order, or
/// <see cref="TransferRejected"/> when the database refuses it (SS200, SS201: the donor's stock or safety buffer; an archived
/// hub, route or part), so Forecasting returns the recommendation to open. A redelivered request finds the order it created.
/// </summary>
[IntegrationEventConsumer(Name)]
internal sealed class TransferRequestedConsumer(
    TransferFunctions functions, InventoryDbContext db, IUnitOfWork<InventoryDbContext> unitOfWork, TimeProvider time)
    : IIntegrationEventConsumer<TransferRequested>
{
    public const string Name = "inventory.transfer-request";

    public async Task Handle(TransferRequested integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var outcome = await functions.FulfilRequestAsync(
            integrationEvent.RecommendationId, integrationEvent.FromWarehouseId, integrationEvent.ToWarehouseId, integrationEvent.PartId,
            integrationEvent.Quantity, integrationEvent.ProposedQuantity, integrationEvent.OverrideReason, cancellationToken).ConfigureAwait(false);
        if (outcome.TransferOrderId is not { } id)
        {
            unitOfWork.AddIntegrationEvent(new TransferRejected(integrationEvent.RecommendationId, outcome.ErrorCode ?? "SS200", outcome.Message ?? "The transfer was refused."));
            return;
        }

        var order = await db.Set<TransferOrder>().AsNoTracking().Include(o => o.Lines).SingleAsync(o => o.Id == id, cancellationToken).ConfigureAwait(false);
        unitOfWork.AddIntegrationEvent(new TransferApproved(
            order.Id, order.Number, order.FromWarehouseId, order.ToWarehouseId, order.IsUrgent, order.RecommendationId,
            [.. order.Lines.OrderBy(l => l.PartId).Select(l => new TransferredPart(l.PartId, l.Quantity))],
            integrationEvent.ActorId, order.ApprovedAt ?? time.GetUtcNow()));
    }
}
