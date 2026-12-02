using SmartSpare.Infrastructure.Messaging.Outbox;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Fleet.Contracts;
using SmartSpare.Modules.Inventory.Contracts;
using SmartSpare.Modules.Inventory.Infrastructure.Persistence;

namespace SmartSpare.Modules.Inventory.Features.ServiceKits;

/// <summary>
/// Issues the kit of a completed service order (STAGE_6_PLAN 5.4, F7, MODULE_MAPPING X7, #12): consumes the holds and
/// posts ISSUE_SERVICE for the open quantities, the unreserved rest up to the available stock, then
/// <see cref="ServiceKitIssued"/> with issued and shortfall per line to Fleet through the outbox. Runs as the user who
/// completed the order (ADR 0024). Redelivery is skipped by the inbox; <c>inventory.issue_service_kit</c> is idempotent per
/// line as well and releases a late hold of a line it issued before. The part of each line that the plan's kit prescribes
/// is recorded first, so Forecasting's demand copy leaves planned kits out of the statistical series (ADR 0034 amendment).
/// </summary>
[IntegrationEventConsumer(Name)]
internal sealed class IssueServiceKitConsumer(ServiceKitStore store, DemandWeekStore demand, IUnitOfWork<InventoryDbContext> unitOfWork)
    : IIntegrationEventConsumer<ServiceOrderCompleted>
{
    public const string Name = "inventory.issue-service-kit";

    public async Task Handle(ServiceOrderCompleted integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);

        // The planned-kit share first (ADR 0034 amendment): the week's demand then splits this issue into planned kit and repair.
        // A line without a share (a message from before PR 8c1) records nothing; fleet.planned-kit-publish states it.
        await demand.RecordPlannedKitAsync(
                [.. integrationEvent.Lines.Where(l => l.PlannedQuantity is not null).Select(l => (l.LineId, l.PlannedQuantity!.Value))], cancellationToken)
            .ConfigureAwait(false);
        var issued = integrationEvent.Lines.Count == 0
            ? []
            : await store.IssueAsync(
                    integrationEvent.WarehouseId, [.. integrationEvent.Lines.Select(l => (l.LineId, l.PartId, l.Quantity))], cancellationToken)
                .ConfigureAwait(false);

        unitOfWork.AddIntegrationEvent(new ServiceKitIssued(
            integrationEvent.ServiceOrderId,
            [.. issued.Select(i => new IssuedKitLine(i.ServiceOrderLineId, i.IssuedQty, i.ShortfallQty))],
            integrationEvent.ActorId));
    }
}
