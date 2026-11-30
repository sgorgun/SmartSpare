using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Procurement.Domain.PurchaseOrders;

/// <summary>PostgreSQL enum <c>procurement.po_status</c>; the transitions are guarded by <c>procurement.trg_po_status_guard</c>.</summary>
internal enum PoStatus
{
    Draft,
    PendingApproval,
    Approved,
    Exported,
    PartiallyReceived,
    Received,
    Cancelled,
}

/// <summary>
/// How a purchase order was released (STAGE_7_PLAN 14.12 item 8): automatically at or below its currency's threshold, or
/// approved by someone other than its author. A release is not an approval, so an automatic one records no approver.
/// </summary>
internal static class OrderReleaseKinds
{
    public const string AutoBelowThreshold = "AUTO_BELOW_THRESHOLD";

    public const string Approved = "APPROVED";
}

/// <summary>A wanted line of a purchase order: the part, the quantity and the price the handler resolved for it.</summary>
internal sealed record PurchaseOrderLineDraft(long PartId, decimal Quantity, decimal UnitPrice);

/// <summary>
/// A supplier purchase order (<c>procurement.purchase_order</c>, STAGE_7_PLAN 5.1, PR 7o1b). A planner creates a draft for a
/// supplier and a receiving hub, sets its lines (supplier terms and prices checked by the handler and by
/// <c>trg_po_line_validate</c>) and submits it; <c>procurement.submit_purchase_order</c> then decides and stores whether
/// approval is required and releases an order at or below the threshold at once. The SQL functions stay the invariant
/// guards: the handler asks the aggregate first, then calls the function in the same transaction.
/// </summary>
internal sealed class PurchaseOrder
{
    public const int MaxLines = 50;

    public const int MaxReasonLength = 300;

    public static readonly Error UrgentReasonRequired = Error.Validation(
        "Procurement.UrgentReasonRequired", "An urgent order needs a reason of at most 300 characters (US16).");

    public static readonly Error NoLines = Error.Validation("Procurement.NoLines", "A purchase order needs at least one line.");

    public static readonly Error TooManyLines = Error.Validation("Procurement.TooManyLines", $"A purchase order has at most {MaxLines} lines.");

    public static readonly Error DuplicatePart = Error.Validation("Procurement.DuplicatePart", "Each part appears only once in a purchase order.");

    public static readonly Error InvalidQuantity = Error.Validation(
        "Procurement.InvalidQuantity", "A quantity is greater than zero and has at most three decimals.");

    private readonly List<PurchaseOrderLine> _lines = [];

    private PurchaseOrder()
    {
        Number = null!;
        CurrencyCode = null!;
    }

    private PurchaseOrder(int supplierId, short warehouseId, string currencyCode, bool isUrgent, string? urgentReason, Guid createdBy)
    {
        Number = null!;   // assigned by trg_purchase_order_number
        SupplierId = supplierId;
        WarehouseId = warehouseId;
        CurrencyCode = currencyCode;
        IsUrgent = isUrgent;
        UrgentReason = urgentReason;
        CreatedBy = createdBy;
        Status = PoStatus.Draft;
    }

    public long Id { get; private set; }

    public string Number { get; private set; }

    public int SupplierId { get; private set; }

    public short WarehouseId { get; private set; }

    public PoStatus Status { get; private set; }

    public bool IsUrgent { get; private set; }

    public string? UrgentReason { get; private set; }

    public string CurrencyCode { get; private set; }

    public decimal TotalAmount { get; private set; }

    public DateOnly? ExpectedArrivalDate { get; private set; }

    public Guid CreatedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? SubmittedAt { get; private set; }

    /// <summary>Decided and stored at submit (14.12 item 2); <see langword="null"/> until then.</summary>
    public bool? ApprovalRequired { get; private set; }

    /// <summary>The approver, only for an order that required approval; never the author (14.12 items 4 and 8).</summary>
    public Guid? ApprovedBy { get; private set; }

    public DateTimeOffset? ApprovedAt { get; private set; }

    /// <summary>Who released the order: the submitter of an automatic release, the approver otherwise.</summary>
    public Guid? ReleasedBy { get; private set; }

    public DateTimeOffset? ReleasedAt { get; private set; }

    /// <summary>One of <see cref="OrderReleaseKinds"/>, once released.</summary>
    public string? ReleaseKind { get; private set; }

    /// <summary>Raised by every status change in the database; orders the purchase-order events (14.14 item 5).</summary>
    public int Revision { get; private set; }

    public DateTimeOffset? ExportedAt { get; private set; }

    public string? CancelReason { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyList<PurchaseOrderLine> Lines => _lines.AsReadOnly();

    /// <summary>A new draft; the currency is the supplier's (prices are never converted).</summary>
    public static Result<PurchaseOrder> Draft(int supplierId, short warehouseId, string currencyCode, bool isUrgent, string? urgentReason, Guid createdBy)
    {
        var reason = string.IsNullOrWhiteSpace(urgentReason) ? null : urgentReason.Trim();
        if (isUrgent && reason is null || reason is { Length: > MaxReasonLength })
        {
            return UrgentReasonRequired;
        }

        return new PurchaseOrder(supplierId, warehouseId, currencyCode, isUrgent, isUrgent ? reason : null, createdBy);
    }

    /// <summary>
    /// The lines from now on (only a draft changes; <c>trg_po_line_validate</c> repeats the status rule). A part already on
    /// the order keeps its line and its price (ADR 0030: a line's price is fixed when it is created, never refreshed
    /// silently) and only changes its quantity; a part no longer wanted is removed, a new part added at its draft price.
    /// </summary>
    public Result<LineChanges> ReplaceLines(IReadOnlyList<PurchaseOrderLineDraft> wanted)
    {
        ArgumentNullException.ThrowIfNull(wanted);
        if (Status != PoStatus.Draft)
        {
            return OrderErrors.NotDraft(Status);
        }

        var valid = CheckLines(wanted);
        if (valid.IsFailure)
        {
            return valid.Error;
        }

        var removed = _lines.Where(l => wanted.All(w => w.PartId != l.PartId)).ToList();
        var changed = new List<PurchaseOrderLine>();
        foreach (var line in _lines.Except(removed))
        {
            var quantity = wanted.Single(w => w.PartId == line.PartId).Quantity;
            if (line.Quantity != quantity)
            {
                line.ChangeQuantity(quantity);
                changed.Add(line);
            }
        }

        var added = wanted.Where(w => _lines.All(l => l.PartId != w.PartId))
            .Select(w => new PurchaseOrderLine(Id, w.PartId, w.Quantity, w.UnitPrice)).ToList();
        foreach (var line in removed)
        {
            _lines.Remove(line);
        }

        _lines.AddRange(added);
        return new LineChanges(removed, added, changed);
    }

    /// <summary>
    /// The audited "refresh prices" step of a draft (ADR 0030 amendment 1): every line whose part has a different price in
    /// effect now takes it; the only way a line is re-priced. Returns the lines that changed.
    /// </summary>
    public Result<IReadOnlyList<PurchaseOrderLine>> RefreshPrices(IReadOnlyDictionary<long, decimal> currentPrices)
    {
        ArgumentNullException.ThrowIfNull(currentPrices);
        if (Status != PoStatus.Draft)
        {
            return OrderErrors.NotDraft(Status);
        }

        var changed = new List<PurchaseOrderLine>();
        foreach (var line in _lines)
        {
            if (currentPrices.TryGetValue(line.PartId, out var price) && price != line.UnitPrice)
            {
                line.ChangePrice(price);
                changed.Add(line);
            }
        }

        return changed;
    }

    /// <summary>The price a part's line has on this order, or <see langword="null"/> if the part is not on it yet.</summary>
    public decimal? PriceOf(long partId) => _lines.Find(l => l.PartId == partId)?.UnitPrice;

    /// <summary>Whether the order may be submitted: a draft with at least one line (the SQL function checks the same).</summary>
    public Result CanSubmit()
    {
        if (Status != PoStatus.Draft)
        {
            return OrderErrors.NotDraft(Status);
        }

        return _lines.Count == 0 ? NoLines : Result.Success();
    }

    /// <summary>The rules every line set obeys before any supplier term is looked at.</summary>
    public static Result CheckLines(IReadOnlyList<PurchaseOrderLineDraft> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        if (lines.Count == 0)
        {
            return NoLines;
        }

        if (lines.Count > MaxLines)
        {
            return TooManyLines;
        }

        if (lines.Select(l => l.PartId).Distinct().Count() != lines.Count)
        {
            return DuplicatePart;
        }

        return lines.Any(l => l.Quantity <= 0 || decimal.Round(l.Quantity, 3) != l.Quantity) ? InvalidQuantity : Result.Success();
    }
}

/// <summary>The lines a <see cref="PurchaseOrder.ReplaceLines"/> removed and added.</summary>
internal sealed record LineChanges(IReadOnlyList<PurchaseOrderLine> Removed, IReadOnlyList<PurchaseOrderLine> Added, IReadOnlyList<PurchaseOrderLine> Changed)
{
    public bool IsEmpty => Removed.Count == 0 && Added.Count == 0 && Changed.Count == 0;
}

/// <summary>A line of <c>procurement.purchase_order_line</c>; its amount is a generated column.</summary>
internal sealed class PurchaseOrderLine
{
    private PurchaseOrderLine()
    {
    }

    internal PurchaseOrderLine(long purchaseOrderId, long partId, decimal quantity, decimal unitPrice)
    {
        PurchaseOrderId = purchaseOrderId;
        PartId = partId;
        Quantity = quantity;
        UnitPrice = unitPrice;
    }

    public long Id { get; private set; }

    public long PurchaseOrderId { get; private set; }

    public long PartId { get; private set; }

    public decimal Quantity { get; private set; }

    public decimal UnitPrice { get; private set; }

    public decimal? LineAmount { get; private set; }

    public decimal ReceivedQty { get; private set; }

    public decimal? ProposedQty { get; private set; }

    public string? OverrideReason { get; private set; }

    internal void ChangeQuantity(decimal quantity) => Quantity = quantity;

    internal void ChangePrice(decimal unitPrice) => UnitPrice = unitPrice;
}
