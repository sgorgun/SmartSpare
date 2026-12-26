using System.ComponentModel;
using FluentValidation;

namespace SmartSpare.ApiContracts.Procurement;

/// <summary>The purchase-order statuses of <c>procurement.po_status</c>, as the API spells them.</summary>
public static class PurchaseOrderStatuses
{
    public const string Draft = "draft";
    public const string PendingApproval = "pendingApproval";
    public const string Approved = "approved";
    public const string Exported = "exported";
    public const string PartiallyReceived = "partiallyReceived";
    public const string Received = "received";
    public const string Cancelled = "cancelled";

    public static readonly IReadOnlyList<string> All = [Draft, PendingApproval, Approved, Exported, PartiallyReceived, Received, Cancelled];
}

/// <summary>How a purchase order was released (STAGE_7_PLAN 14.12 item 8).</summary>
public static class ReleaseKinds
{
    /// <summary>Released at submit, at or below the currency's threshold: no approval took place.</summary>
    public const string AutoBelowThreshold = "AUTO_BELOW_THRESHOLD";

    /// <summary>Approved by someone other than the author.</summary>
    public const string Approved = "APPROVED";
}

/// <summary>Limits of a purchase order, shared by the form and the server.</summary>
public static class PurchaseOrderLimits
{
    public const int MaxLines = 50;

    public const int MaxReasonLength = 300;
}

/// <summary>A part a new line of the supplier's orders accepts today (the order editor's part picker, PR 7r2).</summary>
[Description("A part a new purchase-order line accepts today: active, offered by an active part supplier, priced today in the supplier's currency.")]
public sealed record OrderablePart(
    [property: Description("Part id.")] long PartId,
    [property: Description("Brand code, from Procurement's part copy.")] string BrandCode,
    [property: Description("OEM part number.")] string OemPartNumber,
    [property: Description("Part description.")] string Description,
    [property: Description("The supplier's own part number, if any.")] string? SupplierPartNumber,
    [property: Description("Minimum order quantity: the quantity the editor proposes.")] decimal Moq,
    [property: Description("Pack size: a line's quantity is a whole number of packs.")] decimal PackSize,
    [property: Description("The price a new line gets today (fixed when the line is created).")] decimal UnitPrice,
    [property: Description("ISO 4217 currency of the price: the supplier's, so the order's.")] string CurrencyCode,
    [property: Description("Lead time in days.")] short LeadTimeDays,
    [property: Description("The part's primary supplier.")] bool IsPrimary);

/// <summary>One wanted line: the part and the quantity; the price comes from the supplier's price list.</summary>
[Description("A line of a purchase order: a part the supplier offers and its quantity.")]
public sealed record PurchaseOrderLineRequest(
    [property: Description("Part id (catalog.part).")] long PartId,
    [property: Description("Quantity in the part's unit: at least the supplier's minimum and a whole number of packs.")] decimal Quantity);

/// <summary>Body of creating a draft purchase order.</summary>
[Description("A new draft purchase order for a supplier and a receiving hub.")]
public sealed record CreatePurchaseOrderRequest(
    [property: Description("Supplier id; its currency is the order's currency.")] int SupplierId,
    [property: Description("Receiving hub (warehouse id).")] short WarehouseId,
    [property: Description("US16 emergency purchase; needs a reason.")] bool IsUrgent,
    [property: Description("Why the order is urgent; required when it is.")] string? UrgentReason,
    [property: Description("The lines, 1 to 50, each part once; may be empty for a draft filled later.")] IReadOnlyList<PurchaseOrderLineRequest>? Lines = null);

/// <summary>Body of replacing the lines of a draft.</summary>
[Description("The lines of a draft from now on.")]
public sealed record ReplacePurchaseOrderLinesRequest(
    [property: Description("The lines, 1 to 50, each part once.")] IReadOnlyList<PurchaseOrderLineRequest> Lines);

/// <summary>A purchase order in lists.</summary>
[Description("A purchase order with its supplier, hub, totals and release.")]
public sealed record PurchaseOrderSummary(
    [property: Description("Purchase order id.")] long Id,
    [property: Description("Number, PO-YYYY-NNNNNN.")] string Number,
    [property: Description("Supplier id.")] int SupplierId,
    [property: Description("Supplier code.")] string SupplierCode,
    [property: Description("Supplier name.")] string SupplierName,
    [property: Description("Receiving hub id.")] short WarehouseId,
    [property: Description("Receiving hub code, from Procurement's copy; empty until the copy has it.")] string WarehouseCode,
    [property: Description("One of PurchaseOrderStatuses.")] string Status,
    [property: Description("US16 emergency purchase.")] bool IsUrgent,
    [property: Description("ISO 4217 currency of the order.")] string CurrencyCode,
    [property: Description("Total of the lines.")] decimal TotalAmount,
    [property: Description("Expected arrival, set at release.")] DateOnly? ExpectedArrivalDate,
    [property: Description("When it was created.")] DateTimeOffset CreatedAt,
    [property: Description("When it was submitted.")] DateTimeOffset? SubmittedAt,
    [property: Description("Decided and stored at submit: whether it needs approval; null before.")] bool? ApprovalRequired,
    [property: Description("One of ReleaseKinds once released, otherwise null.")] string? ReleaseKind,
    [property: Description("When it was released.")] DateTimeOffset? ReleasedAt,
    [property: Description("How the release reads, e.g. \"Released automatically: below the EUR threshold\".")] string? ReleaseNote,
    [property: Description("Concurrency version; send it as If-Match with every step (PR 7o2).")] string Version = "");

/// <summary>A line of a purchase order as read.</summary>
[Description("A line of a purchase order.")]
public sealed record PurchaseOrderLineResponse(
    [property: Description("Line id.")] long Id,
    [property: Description("Part id.")] long PartId,
    [property: Description("Brand code, from Procurement's part copy.")] string BrandCode,
    [property: Description("OEM part number.")] string OemPartNumber,
    [property: Description("Part description.")] string Description,
    [property: Description("Ordered quantity.")] decimal Quantity,
    [property: Description("Price fixed when the line was created.")] decimal UnitPrice,
    [property: Description("Quantity times price.")] decimal LineAmount,
    [property: Description("Received so far.")] decimal ReceivedQty);

/// <summary>A purchase order with its lines.</summary>
[Description("A purchase order with its lines.")]
public sealed record PurchaseOrderDetails(
    [property: Description("The order.")] PurchaseOrderSummary Order,
    [property: Description("Why it is urgent, if it is.")] string? UrgentReason,
    [property: Description("The lines.")] IReadOnlyList<PurchaseOrderLineResponse> Lines,
    [property: Description("The steps the current user may take now (OrderActions): editLines, refreshPrices, submit, approve, returnToDraft, export, cancel.")] IReadOnlyList<string>? AllowedActions = null,
    [property: Description("Lines whose supplier price in effect now differs from the line's price, shown with both prices (ADR 0030); only for an order not yet released.")] IReadOnlyList<PurchaseOrderPriceChange>? PriceChanges = null,
    [property: Description("Why approve is not offered on an order waiting for approval, in the words of the refusal: the four-eyes sentence (SS301) for its author, or the brand-scope sentence for an approver whose brands do not cover every line; null otherwise.")] string? ApproveBlockedBy = null);

/// <summary>A line whose supplier price changed since the line was created (ADR 0030 amendment 1).</summary>
[Description("A line whose supplier price in effect now differs from its own price.")]
public sealed record PurchaseOrderPriceChange(
    [property: Description("Part id.")] long PartId,
    [property: Description("OEM part number.")] string OemPartNumber,
    [property: Description("The price fixed on the line.")] decimal LinePrice,
    [property: Description("The supplier's price in effect now.")] decimal CurrentPrice);

/// <summary>The steps of a purchase order, as <c>allowedActions</c> spells them.</summary>
public static class PurchaseOrderActions
{
    public const string EditLines = "editLines";
    public const string RefreshPrices = "refreshPrices";
    public const string Submit = "submit";
    public const string Approve = "approve";
    public const string ReturnToDraft = "returnToDraft";
    public const string Export = "export";
    public const string Cancel = "cancel";
}

/// <summary>Body of a step that needs a reason (return to draft, cancel).</summary>
[Description("Why the step is taken; recorded in the audit trail.")]
public sealed record PurchaseOrderReasonRequest([property: Description("1 to 300 characters.")] string Reason);

public sealed class PurchaseOrderReasonRequestValidator : AbstractValidator<PurchaseOrderReasonRequest>
{
    public PurchaseOrderReasonRequestValidator() =>
        RuleFor(r => r.Reason).NotEmpty().MaximumLength(PurchaseOrderLimits.MaxReasonLength).WithMessage("Give a reason of at most 300 characters.");
}

public sealed class PurchaseOrderLineRequestValidator : AbstractValidator<PurchaseOrderLineRequest>
{
    public PurchaseOrderLineRequestValidator()
    {
        RuleFor(l => l.PartId).NotEqual(0).WithMessage("Choose a part for every line.");   // an unknown part is 422 Procurement.UnknownPart
        RuleFor(l => l.Quantity).GreaterThan(0).Must(q => decimal.Round(q, 3) == q)
            .WithMessage("A quantity is greater than zero and has at most three decimals.");
    }
}

public sealed class CreatePurchaseOrderRequestValidator : AbstractValidator<CreatePurchaseOrderRequest>
{
    public CreatePurchaseOrderRequestValidator()
    {
        RuleFor(r => r.SupplierId).GreaterThan(0).WithMessage("Choose the supplier.");
        RuleFor(r => r.WarehouseId).GreaterThan((short)0).WithMessage("Choose the receiving hub.");
        RuleFor(r => r.UrgentReason).NotEmpty().When(r => r.IsUrgent).WithMessage("An urgent order needs a reason (US16).");
        RuleFor(r => r.UrgentReason).MaximumLength(PurchaseOrderLimits.MaxReasonLength);
        When(r => r.Lines is not null, () =>
        {
            RuleFor(r => r.Lines!.Count).LessThanOrEqualTo(PurchaseOrderLimits.MaxLines).WithName("Number of lines");
            RuleFor(r => r.Lines!).Must(l => l.Select(x => x.PartId).Distinct().Count() == l.Count).WithName("Number of lines")
                .WithMessage("Each part appears only once.");
            RuleForEach(r => r.Lines!).SetValidator(new PurchaseOrderLineRequestValidator()).OverridePropertyName("Lines");
        });
    }
}

public sealed class ReplacePurchaseOrderLinesRequestValidator : AbstractValidator<ReplacePurchaseOrderLinesRequest>
{
    public ReplacePurchaseOrderLinesRequestValidator()
    {
        RuleFor(r => r.Lines).NotEmpty().WithMessage("A purchase order needs at least one line.");
        RuleFor(r => r.Lines.Count).LessThanOrEqualTo(PurchaseOrderLimits.MaxLines).WithName("Number of lines");
        RuleFor(r => r.Lines).Must(l => l.Select(x => x.PartId).Distinct().Count() == l.Count).WithMessage("Each part appears only once.");
        RuleForEach(r => r.Lines).SetValidator(new PurchaseOrderLineRequestValidator());
    }
}
