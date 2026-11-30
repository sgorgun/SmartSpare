namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence;

/// <summary>
/// A posted goods receipt (ADR 0031): final once written. Created and posted only by <c>procurement.post_goods_receipt</c>;
/// EF Core reads it.
/// </summary>
internal sealed class GoodsReceipt
{
    private readonly List<GoodsReceiptLine> _lines = [];

    private GoodsReceipt()
    {
        Number = null!;
    }

    public long Id { get; private set; }

    public string Number { get; private set; }

    public int SupplierId { get; private set; }

    public short WarehouseId { get; private set; }

    public string? DeliveryNote { get; private set; }

    public DateTimeOffset ReceivedAt { get; private set; }

    public Guid PostedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public IReadOnlyList<GoodsReceiptLine> Lines => _lines.AsReadOnly();
}

/// <summary>A line of a goods receipt against one purchase-order line.</summary>
internal sealed class GoodsReceiptLine
{
    private GoodsReceiptLine()
    {
    }

    public long Id { get; private set; }

    public long GoodsReceiptId { get; private set; }

    public long PurchaseOrderLineId { get; private set; }

    public long PurchaseOrderId { get; private set; }

    public long PartId { get; private set; }

    public decimal Quantity { get; private set; }

    public decimal UnitCost { get; private set; }
}
