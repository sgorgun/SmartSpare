namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence;

// Plain data classes (ADR 0013 rule 3). Warehouses and routes (PR 7j2), parts and their analogues (PR 7i1, 7i2) are
// Domain.Catalog aggregates.

/// <summary>Row of <c>inventory.demand_exception</c>.</summary>
#pragma warning disable S2166 // An exceptional demand (US08), named after its table; not a System.Exception.
internal sealed class DemandException
{
    public long MovementId { get; set; }

    public DateTimeOffset MovementOccurredAt { get; set; }

    public string Reason { get; set; } = null!;

    public string DetectionMethod { get; set; } = null!;

    public Guid? FlaggedBy { get; set; }

    public DateTimeOffset FlaggedAt { get; set; }
}
#pragma warning restore S2166

/// <summary>A Fleet record that holds a hub, as Inventory projects it (ADR 0029); written only through <c>inventory.apply_fleet_hub_references</c>.</summary>
internal sealed class FleetHubReference
{
    public string RecordKind { get; set; } = null!;

    public long RecordId { get; set; }

    public short WarehouseId { get; set; }

    public bool IsOpen { get; set; }

    public DateTimeOffset SourceOccurredAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// A purchase order as Inventory follows it (X13, STAGE_7_PLAN 5.3 and 14.14): the newest revision handled, whether its
/// receipts are still expected, and a tombstone once returned to draft or cancelled, so an older event never brings it
/// back. Written only through <c>inventory.apply_purchase_order_released</c> and <c>apply_purchase_order_closed</c>.
/// </summary>
internal sealed class ExpectedReceiptOrder
{
    public long PurchaseOrderId { get; set; }

    public string Number { get; set; } = null!;

    public int? SupplierId { get; set; }

    public short? WarehouseId { get; set; }

    public DateOnly? ExpectedArrivalDate { get; set; }

    public bool IsOpen { get; set; }

    /// <summary>Why Inventory refused the release, in the API's words; the order is parked and monitored (ADR 0029 amendment 4).</summary>
    public string? RefusedReason { get; set; }

    public int Revision { get; set; }

    public DateTimeOffset SourceOccurredAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>A purchase-order line still to arrive at a hub (X13): the in-transit term of the net position.</summary>
internal sealed class ExpectedReceipt
{
    public long PurchaseOrderLineId { get; set; }

    public long PurchaseOrderId { get; set; }

    public short WarehouseId { get; set; }

    public long PartId { get; set; }

    public decimal OpenQty { get; set; }

    public DateOnly? ExpectedArrivalDate { get; set; }
}

/// <summary>
/// One goods-receipt line posted into stock (ADR 0031 decision 7): its primary key, the receipt line id, makes a second
/// <c>RECEIPT_PO</c> movement for the same line impossible, whatever the inbox says. Written only by
/// <c>inventory.post_goods_receipt</c>.
/// </summary>
internal sealed class GoodsReceiptPosting
{
    public long GoodsReceiptLineId { get; set; }

    public long GoodsReceiptId { get; set; }

    public string ReceiptNumber { get; set; } = null!;

    public long PurchaseOrderLineId { get; set; }

    public short WarehouseId { get; set; }

    public long PartId { get; set; }

    public decimal Quantity { get; set; }

    public decimal UnitCost { get; set; }

    public DateTimeOffset MovementOccurredAt { get; set; }

    public DateTimeOffset PostedAt { get; set; }
}

/// <summary>An Identity employee as Inventory copies it (ADR 0029 amendment 2); written only through <c>inventory.apply_employees</c>.</summary>
internal sealed class EmployeeSnapshot
{
    public Guid EmployeeId { get; set; }

    public string Code { get; set; } = null!;

    public string DisplayName { get; set; } = null!;

    public bool IsActive { get; set; }

    public Guid? AccountId { get; set; }

    public DateTimeOffset SourceOccurredAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
