using System.Globalization;
using SmartSpare.Modules.Procurement.Domain.PurchaseOrders;
using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Procurement.Domain.GoodsReceipts;

/// <summary>A purchase-order line as a receipt sees it: its order, status, part and what is still open.</summary>
internal sealed record ReceivableLine(
    long PurchaseOrderLineId, long PurchaseOrderId, string OrderNumber, int SupplierId, short WarehouseId, PoStatus Status,
    long PartId, string OemPartNumber, decimal Quantity, decimal ReceivedQty, decimal UnitPrice)
{
    public decimal Open => Quantity - ReceivedQty;
}

/// <summary>A line the user asks to receive.</summary>
internal sealed record RequestedReceiptLine(long PurchaseOrderLineId, decimal Quantity);

/// <summary>A receipt line as decided, with the order and cost it books.</summary>
internal sealed record ReceiptLineDraft(long PurchaseOrderLineId, long PurchaseOrderId, long PartId, decimal Quantity, decimal UnitCost);

/// <summary>The errors of a goods receipt, in the database's words where it has them.</summary>
internal static class GoodsReceiptErrors
{
    public static readonly Error NoLines = Error.Validation("Procurement.NoReceiptLines", "A goods receipt needs at least one line.");

    public static readonly Error DuplicateLine = Error.Validation(
        "Procurement.DuplicateReceiptLine", "Each purchase-order line appears only once on a goods receipt.");

    public static readonly Error NotYourHub = Error.Forbidden("SS302", "Only a keeper of the warehouse concerned can do this.");

    public static readonly Error NotFound = Error.NotFound("Procurement.GoodsReceiptNotFound", "The goods receipt was not found.");

    public static Error UnknownLine(long lineId) => Error.BusinessRule(
        "Procurement.UnknownOrderLine", $"Purchase-order line {lineId.ToString(CultureInfo.InvariantCulture)} does not exist.");

    public static Error OtherSupplierOrHub(string orderNumber) => Error.BusinessRule(
        "Procurement.ReceiptLineMismatch", $"Purchase order {orderNumber} is for another supplier or warehouse than this receipt.");

    /// <summary>SS300: only a released, exported or partially received order is received (ADR 0031 decision 2).</summary>
    public static Error NotReceivable(string orderNumber, PoStatus status) => Error.Conflict(
        "SS300", $"Purchase order {orderNumber} is {OrderErrors.StatusText(status)} and cannot be received.");

    public static Error InvalidQuantity(string oemPartNumber) => Error.Validation(
        "Procurement.InvalidQuantity", $"Part {oemPartNumber}: a received quantity is greater than zero and has at most three decimals.");

    /// <summary>SS403: no over-receipt and no tolerance (ADR 0031 decision 3).</summary>
    public static Error OverReceipt(string oemPartNumber, decimal quantity, decimal open, string orderNumber) => Error.BusinessRule(
        "SS403",
        string.Create(CultureInfo.InvariantCulture,
            $"Part {oemPartNumber}: {quantity:0.###} exceeds the open quantity {open:0.###} of purchase order {orderNumber}; an over-receipt is refused."));
}

/// <summary>
/// The rules of a goods receipt (ADR 0031, STAGE_7_PLAN 14.15), pure over the loaded order lines and in the order of
/// <c>procurement.post_goods_receipt</c>: the hub, at least one line and no line twice, then per line a known line of
/// this supplier and hub, an order that is released, exported or partially received, and a quantity above zero, with
/// at most three decimals, that never exceeds the open quantity.
/// </summary>
internal static class GoodsReceiptRules
{
    public static Result<IReadOnlyList<ReceiptLineDraft>> Decide(
        int supplierId, short warehouseId, HubRights hubs, IReadOnlyList<RequestedReceiptLine> requested, IReadOnlyDictionary<long, ReceivableLine> known)
    {
        ArgumentNullException.ThrowIfNull(hubs);
        ArgumentNullException.ThrowIfNull(requested);
        ArgumentNullException.ThrowIfNull(known);
        if (!hubs.Allows(warehouseId))
        {
            return GoodsReceiptErrors.NotYourHub;
        }

        if (requested.Count == 0)
        {
            return GoodsReceiptErrors.NoLines;
        }

        if (requested.Select(r => r.PurchaseOrderLineId).Distinct().Count() != requested.Count)
        {
            return GoodsReceiptErrors.DuplicateLine;
        }

        var drafts = new List<ReceiptLineDraft>(requested.Count);
        foreach (var line in requested)
        {
            if (!known.TryGetValue(line.PurchaseOrderLineId, out var target))
            {
                return GoodsReceiptErrors.UnknownLine(line.PurchaseOrderLineId);
            }

            if (Refusal(supplierId, warehouseId, line, target) is { } refused)
            {
                return refused;
            }

            drafts.Add(new ReceiptLineDraft(target.PurchaseOrderLineId, target.PurchaseOrderId, target.PartId, line.Quantity, target.UnitPrice));
        }

        return drafts;
    }

    /// <summary>Whether an order may be received at all (ADR 0031 decision 2).</summary>
    public static bool Receivable(PoStatus status) => status is PoStatus.Approved or PoStatus.Exported or PoStatus.PartiallyReceived;

    /// <summary>The statuses <see cref="Receivable"/> accepts, for the receivable-lines read to filter by.</summary>
    public static List<PoStatus> ReceivableStatuses() => [.. Enum.GetValues<PoStatus>().Where(Receivable)];

    /// <summary>The largest page of the receipt list; the API's <c>CatalogLimits.MaxPageSize</c> (a unit test ties them).</summary>
    public const int MaxPageSize = 100;

    /// <summary>The page bounds of the receipt list: a page from 1 and 1 to 100 receipts on it.</summary>
    public static Error? CheckPage(int page, int pageSize) =>
        page < 1 || pageSize is < 1 or > MaxPageSize ? CatalogErrors.InvalidPaging : null;

    /// <summary>The status of an order after a receipt: received once every line is complete (ADR 0031 decision 4).</summary>
    public static PoStatus StatusAfter(IEnumerable<(decimal Quantity, decimal ReceivedQty)> lines) =>
        lines.All(l => l.ReceivedQty >= l.Quantity) ? PoStatus.Received : PoStatus.PartiallyReceived;

    private static Error? Refusal(int supplierId, short warehouseId, RequestedReceiptLine line, ReceivableLine target)
    {
        if (target.SupplierId != supplierId || target.WarehouseId != warehouseId)
        {
            return GoodsReceiptErrors.OtherSupplierOrHub(target.OrderNumber);
        }

        if (!Receivable(target.Status))
        {
            return GoodsReceiptErrors.NotReceivable(target.OrderNumber, target.Status);
        }

        if (line.Quantity <= 0 || decimal.Round(line.Quantity, 3) != line.Quantity)
        {
            return GoodsReceiptErrors.InvalidQuantity(target.OemPartNumber);
        }

        return line.Quantity > target.Open ? GoodsReceiptErrors.OverReceipt(target.OemPartNumber, line.Quantity, target.Open, target.OrderNumber) : null;
    }
}
