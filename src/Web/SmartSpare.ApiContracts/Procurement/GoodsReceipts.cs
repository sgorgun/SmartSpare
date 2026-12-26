using System.ComponentModel;
using FluentValidation;

namespace SmartSpare.ApiContracts.Procurement;

/// <summary>Limits of a goods receipt (ADR 0031).</summary>
public static class GoodsReceiptLimits
{
    public const int MaxLines = 100;

    public const int MaxDeliveryNoteLength = 50;
}

[Description("A received quantity against one purchase-order line.")]
public sealed record GoodsReceiptLineRequest(
    [property: Description("Purchase-order line id (an open line of a released order of this supplier and hub).")] long PurchaseOrderLineId,
    [property: Description("Quantity received: above zero, at most three decimals, never above the open quantity (SS403).")] decimal Quantity);

[Description("A goods receipt to post: what arrived from one supplier at one hub. Final once posted (ADR 0031).")]
public sealed record PostGoodsReceiptRequest(
    [property: Description("Supplier id.")] int SupplierId,
    [property: Description("Receiving hub (warehouse id); a keeper receives only at the own hub.")] short WarehouseId,
    [property: Description("The supplier's delivery note number, if any (at most 50 characters).")] string? DeliveryNote,
    [property: Description("The lines, 1 to 100, each purchase-order line once.")] IReadOnlyList<GoodsReceiptLineRequest> Lines);

[Description("An open purchase-order line a receipt may book: a released, exported or partially received order of the supplier at the hub.")]
public sealed record ReceivableOrderLine(
    [property: Description("Purchase-order line id.")] long PurchaseOrderLineId,
    [property: Description("Purchase order id.")] long PurchaseOrderId,
    [property: Description("Purchase order number, PO-YYYY-NNNNNN.")] string OrderNumber,
    [property: Description("Part id.")] long PartId,
    [property: Description("OEM part number.")] string OemPartNumber,
    [property: Description("Part description.")] string Description,
    [property: Description("Ordered quantity.")] decimal Quantity,
    [property: Description("Received so far.")] decimal ReceivedQty,
    [property: Description("Still open: the default and the maximum of a receipt line.")] decimal OpenQty,
    [property: Description("Expected arrival of the order.")] DateOnly? ExpectedArrivalDate);

[Description("A posted goods receipt line.")]
public sealed record GoodsReceiptLineResponse(
    [property: Description("Receipt line id.")] long Id,
    [property: Description("Purchase-order line id.")] long PurchaseOrderLineId,
    [property: Description("Purchase order number.")] string OrderNumber,
    [property: Description("Part id.")] long PartId,
    [property: Description("OEM part number.")] string OemPartNumber,
    [property: Description("Quantity received.")] decimal Quantity,
    [property: Description("Unit cost: the order line's price.")] decimal UnitCost);

[Description("A posted goods receipt.")]
public sealed record GoodsReceiptSummary(
    [property: Description("Receipt id.")] long Id,
    [property: Description("GR-YYYY-NNNNNN.")] string Number,
    [property: Description("Supplier id.")] int SupplierId,
    [property: Description("Supplier code.")] string SupplierCode,
    [property: Description("Receiving hub id.")] short WarehouseId,
    [property: Description("Receiving hub code.")] string WarehouseCode,
    [property: Description("Delivery note number, if any.")] string? DeliveryNote,
    [property: Description("When it was received and posted.")] DateTimeOffset ReceivedAt,
    [property: Description("Number of lines.")] int LineCount);

[Description("A posted goods receipt with its lines.")]
public sealed record GoodsReceiptDetails(
    [property: Description("The receipt.")] GoodsReceiptSummary Receipt,
    [property: Description("Its lines.")] IReadOnlyList<GoodsReceiptLineResponse> Lines);

public sealed class GoodsReceiptLineRequestValidator : AbstractValidator<GoodsReceiptLineRequest>
{
    public GoodsReceiptLineRequestValidator()
    {
        RuleFor(l => l.PurchaseOrderLineId).GreaterThan(0).WithMessage("Choose the order line.");
        RuleFor(l => l.Quantity).GreaterThan(0).Must(q => decimal.Round(q, 3) == q)
            .WithMessage("A received quantity is greater than zero and has at most three decimals.");
    }
}

public sealed class PostGoodsReceiptRequestValidator : AbstractValidator<PostGoodsReceiptRequest>
{
    public PostGoodsReceiptRequestValidator()
    {
        RuleFor(r => r.SupplierId).GreaterThan(0).WithMessage("Choose the supplier.");
        RuleFor(r => r.WarehouseId).GreaterThan((short)0).WithMessage("Choose the receiving hub.");
        RuleFor(r => r.DeliveryNote).MaximumLength(GoodsReceiptLimits.MaxDeliveryNoteLength);
        RuleFor(r => r.Lines).NotEmpty().WithMessage("A goods receipt needs at least one line.");
        RuleFor(r => r.Lines.Count).LessThanOrEqualTo(GoodsReceiptLimits.MaxLines).WithName("Number of lines").When(r => r.Lines is not null);
        RuleFor(r => r.Lines).Must(l => l.Select(x => x.PurchaseOrderLineId).Distinct().Count() == l.Count)
            .WithMessage("Each purchase-order line appears only once on a goods receipt.").When(r => r.Lines is not null);
        RuleForEach(r => r.Lines).SetValidator(new GoodsReceiptLineRequestValidator());
    }
}
