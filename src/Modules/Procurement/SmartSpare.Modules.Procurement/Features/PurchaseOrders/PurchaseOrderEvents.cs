using SmartSpare.Modules.Procurement.Contracts;
using SmartSpare.Modules.Procurement.Domain.PurchaseOrders;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Procurement.Features.PurchaseOrders;

/// <summary>
/// Which event a step writes (STAGE_7_PLAN 5.3, 14.14), decided from the status before the step and the order after it:
/// a release, from submit or from approval, writes <see cref="PurchaseOrderReleased"/>; a released order back in draft
/// writes <see cref="PurchaseOrderReturnedToDraft"/>; a released, exported or partially received order that is cancelled
/// writes <see cref="PurchaseOrderCancelled"/>. Anything else writes nothing, because Inventory never held expected
/// receipts for it. Every event carries the order's revision after the step.
/// </summary>
internal static class PurchaseOrderEvents
{
    public static IIntegrationEvent? After(PoStatus before, PurchaseOrder after, Guid actorId, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(after);
        return Kind(before, after.Status) switch
        {
            OrderEventKind.Released => Released(after, actorId, at),
            OrderEventKind.ReturnedToDraft => new PurchaseOrderReturnedToDraft(after.Id, after.Number, after.Revision, actorId, at) { OccurredAt = at },
            OrderEventKind.Cancelled => new PurchaseOrderCancelled(after.Id, after.Number, after.Revision, actorId, at) { OccurredAt = at },
            _ => null,
        };
    }

    /// <summary>The event a status change writes: only changes that start or end Inventory's expected receipts.</summary>
    public static OrderEventKind Kind(PoStatus before, PoStatus after) => after switch
    {
        PoStatus.Approved when before is PoStatus.Draft or PoStatus.PendingApproval => OrderEventKind.Released,
        PoStatus.Draft when before is PoStatus.Approved => OrderEventKind.ReturnedToDraft,
        PoStatus.Cancelled when before is PoStatus.Approved or PoStatus.Exported or PoStatus.PartiallyReceived => OrderEventKind.Cancelled,
        _ => OrderEventKind.None,
    };

    /// <summary>The release with what is still to arrive per line, in part order.</summary>
    public static PurchaseOrderReleased Released(PurchaseOrder order, Guid actorId, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(order);
        return new PurchaseOrderReleased(
            order.Id, order.Number, order.SupplierId, order.WarehouseId, order.ExpectedArrivalDate,
            [.. order.Lines.Where(l => l.Quantity > l.ReceivedQty).OrderBy(l => l.PartId)
                .Select(l => new PurchaseOrderOpenLine(l.Id, l.PartId, l.Quantity - l.ReceivedQty))],
            order.Revision, actorId, at)
        {
            OccurredAt = at,
        };
    }
}

/// <summary>The purchase-order event a step writes, if any.</summary>
internal enum OrderEventKind
{
    None,
    Released,
    ReturnedToDraft,
    Cancelled,
}
