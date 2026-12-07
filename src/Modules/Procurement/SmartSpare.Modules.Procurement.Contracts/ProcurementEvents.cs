using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Procurement.Contracts;

/// <summary>
/// A part's primary supplier and its lead time, or none (ADR 0030 decision 4). The order terms are additive (PR 8c2b,
/// ADR 0034, STAGE_8_PLAN 2.1): the primary's minimum order quantity and pack size, and its price in effect with the
/// currency (null without a price in effect); an older message reads as null. The price is an estimate for the
/// recommendation; Procurement fixes the real price on the order line (ADR 0030).
/// </summary>
public sealed record PrimarySupplierSnapshot(long PartId, int? SupplierId, short? LeadTimeDays,
    decimal? Moq = null, decimal? PackSize = null, decimal? UnitPrice = null, string? CurrencyCode = null);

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

/// <summary>A received line of a posted goods receipt: Inventory posts one <c>RECEIPT_PO</c> movement for it.</summary>
public sealed record GoodsReceiptPostedLine(
    long ReceiptLineId, long PurchaseOrderId, long PurchaseOrderLineId, long PartId, decimal Quantity, decimal UnitCost);

/// <summary>
/// A purchase order touched by a receipt, as it stands after posting: its revision, expected arrival and every line still
/// open (none once received). Inventory applies it like a release, only if the revision is newer than the last event it
/// handled for the order (STAGE_7_PLAN 14.14 item 5), so a receipt that overtakes the release keeps the order right.
/// </summary>
public sealed record GoodsReceiptOrderState(
    long PurchaseOrderId, string Number, int Revision, DateOnly? ExpectedArrivalDate, IReadOnlyList<PurchaseOrderOpenLine> OpenLines);

/// <summary>
/// A goods receipt was posted (ADR 0031, STAGE_7_PLAN 5.2 and 5.3): final, against released purchase orders of one
/// supplier at <see cref="WarehouseId"/>. From 7q2 Inventory posts one <c>RECEIPT_PO</c> movement per line (keyed by
/// <see cref="GoodsReceiptPostedLine.ReceiptLineId"/>) and replaces its expected receipts of each order with
/// <see cref="Orders"/>, gated by the order revision. Written to Procurement's outbox in the posting's transaction.
/// Handled as <see cref="ActorId"/>.
/// </summary>
public sealed record GoodsReceiptPosted(
    long GoodsReceiptId,
    string Number,
    int SupplierId,
    short WarehouseId,
    IReadOnlyList<GoodsReceiptPostedLine> Lines,
    IReadOnlyList<GoodsReceiptOrderState> Orders,
    Guid ActorId,
    DateTimeOffset PostedAt) : IntegrationEvent, IActedByUser;

/// <summary>
/// The answer to <c>PurchaseRequested</c> (#14, STAGE_8_PLAN 6): accepted with the draft order the line went into, or refused
/// with the database's code and plain-language message (an archived supplier, a part the supplier does not offer, terms or a
/// price that do not fit). One event instead of two saves a broker subscription (STAGE_8_PLAN 6, broker budget).
/// </summary>
public sealed record PurchaseRequestAnswered(
    long RecommendationId,
    bool Accepted,
    long? PurchaseOrderId,
    string? PurchaseOrderNumber,
    string? ErrorCode,
    string? Message) : IntegrationEvent;
