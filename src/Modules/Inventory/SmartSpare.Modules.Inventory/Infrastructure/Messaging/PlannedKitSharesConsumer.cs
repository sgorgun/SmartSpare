using SmartSpare.Infrastructure.Messaging.Outbox;
using SmartSpare.Modules.Fleet.Contracts;
using SmartSpare.Modules.Inventory.Infrastructure.Persistence;

namespace SmartSpare.Modules.Inventory.Infrastructure.Messaging;

/// <summary>
/// Records the planned-kit share Fleet states for completed service order lines (ADR 0034 amendment, STAGE_8_PLAN 14.3), the
/// backfill of orders completed before PR 8c1. Runs with the inbox row in Inventory's transaction, as the job's system user;
/// <c>inventory.record_planned_kit</c> upserts the share, and its trigger marks the weeks of those issues dirty, so
/// <c>inventory.demand-publish</c> sends them to Forecasting again with planned kit and repair split.
/// </summary>
[IntegrationEventConsumer(Name)]
internal sealed class PlannedKitSharesConsumer(DemandWeekStore demand) : IIntegrationEventConsumer<PlannedKitSharesStated>
{
    public const string Name = "inventory.planned-kit-shares";

    public Task Handle(PlannedKitSharesStated integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        return demand.RecordPlannedKitAsync([.. integrationEvent.Lines.Select(l => (l.LineId, l.PlannedQuantity))], cancellationToken);
    }
}
