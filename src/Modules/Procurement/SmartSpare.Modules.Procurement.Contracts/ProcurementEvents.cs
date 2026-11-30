using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Procurement.Contracts;

/// <summary>A part's primary supplier and its lead time, or none (ADR 0030 decision 4).</summary>
public sealed record PrimarySupplierSnapshot(long PartId, int? SupplierId, short? LeadTimeDays);

/// <summary>
/// The primary supplier of parts, or its lead time, changed (ADR 0030 decision 4, PR 7k3c2): a part supplier was offered as
/// primary, made primary, archived while primary, or the primary's lead time changed. One event carries every part a
/// write touched; <c>procurement.lead-time-publish</c> sends them all for the initial fill and as a repair tool.
/// Forecasting keeps <c>forecast.primary_supplier_copy</c> from it.
/// </summary>
public sealed record PrimarySupplierChanged(IReadOnlyList<PrimarySupplierSnapshot> Parts) : IntegrationEvent;

/// <summary>
/// The default lead time of <c>procurement.lead_time_policy</c> changed (ADR 0030 decision 4): the lead time of a part
/// without a primary supplier. One event, not one per part. Forecasting keeps <c>forecast.lead_time_default_copy</c>.
/// </summary>
public sealed record LeadTimeDefaultChanged(short DefaultLeadTimeDays) : IntegrationEvent;

/// <summary>A line of a released purchase order with what is still to arrive.</summary>
public sealed record PurchaseOrderOpenLine(long LineId, long PartId, decimal OpenQuantity);

/// <summary>
/// A purchase order was released (STAGE_7_PLAN 5.3, 14.14): automatically at submit, below its currency's threshold, or by
/// an approval. Inventory keeps <c>inventory.expected_receipt</c> from it for <see cref="WarehouseId"/>, applied only if
/// <see cref="Revision"/> is newer than the last event it handled for the order. Written to Procurement's outbox in the
/// release's transaction. Handled as <see cref="ActorId"/>.
/// </summary>
public sealed record PurchaseOrderReleased(
    long PurchaseOrderId,
    string Number,
    int SupplierId,
    short WarehouseId,
    DateOnly? ExpectedArrivalDate,
    IReadOnlyList<PurchaseOrderOpenLine> Lines,
    int Revision,
    Guid ActorId,
    DateTimeOffset ReleasedAt) : IntegrationEvent, IActedByUser;

/// <summary>
/// A released purchase order went back to draft (STAGE_7_PLAN 14.14 item 3): Inventory removes its expected receipts, as
/// for a cancellation, if <see cref="Revision"/> is newer than the last event it handled for the order.
/// </summary>
public sealed record PurchaseOrderReturnedToDraft(
    long PurchaseOrderId,
    string Number,
    int Revision,
    Guid ActorId,
    DateTimeOffset ReturnedAt) : IntegrationEvent, IActedByUser;

/// <summary>
/// A released purchase order was cancelled (STAGE_7_PLAN 5.3, 14.14 item 4): Inventory removes its open expected receipts
/// if <see cref="Revision"/> is newer than the last event it handled for the order. What was received stays in stock. The
/// reason is free text and stays in Procurement (no personal data in events).
/// </summary>
public sealed record PurchaseOrderCancelled(
    long PurchaseOrderId,
    string Number,
    int Revision,
    Guid ActorId,
    DateTimeOffset CancelledAt) : IntegrationEvent, IActedByUser;
