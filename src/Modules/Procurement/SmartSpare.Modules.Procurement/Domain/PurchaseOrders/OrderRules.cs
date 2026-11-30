using System.Globalization;
using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Procurement.Domain.PurchaseOrders;

/// <summary>Errors of purchase orders whose text depends on the order.</summary>
internal static class OrderErrors
{
    public static readonly Error NotFound = Error.NotFound("Procurement.PurchaseOrderNotFound", "The purchase order does not exist.");

    public static readonly Error UnknownSupplier = Error.BusinessRule("Procurement.UnknownSupplier", "The supplier does not exist.");

    public static readonly Error UnknownWarehouse = Error.BusinessRule("Procurement.UnknownWarehouse", "The receiving hub is not known to Procurement yet.");

    /// <summary>SS300: a purchase order in this status cannot be changed or submitted (the status guard answers the same).</summary>
    public static Error NotDraft(PoStatus status) => Error.Conflict(
        "SS300", $"A purchase order that is {StatusText(status)} cannot be changed; only a draft can.");

    /// <summary>SS401: the supplier does not offer the part (as <c>trg_po_line_validate</c>).</summary>
    public static Error NotOffered(string partNumber) => Error.BusinessRule(
        "SS401", $"The supplier does not offer part {partNumber}.");

    /// <summary>Words of a status for messages, e.g. "pending approval".</summary>
    public static string StatusText(PoStatus status) => status switch
    {
        PoStatus.PendingApproval => "pending approval",
        PoStatus.PartiallyReceived => "partially received",
        _ => status.ToString().ToLowerInvariant(),
    };
}

/// <summary>
/// A supplier's terms for a part (US12): the quantity is at least the minimum order quantity and a multiple of the pack
/// size. <c>trg_po_line_validate</c> raises SS400 for the same rule; the API names the nearest valid quantity.
/// </summary>
internal static class OrderQuantityTerms
{
    public static Error? CheckQuantity(string partNumber, decimal quantity, decimal moq, decimal packSize)
    {
        if (quantity >= moq && quantity % packSize == 0)
        {
            return null;
        }

        return Error.BusinessRule("SS400", string.Create(CultureInfo.InvariantCulture,
            $"Part {partNumber}: {Plain(quantity)} violates the supplier's terms (minimum {Plain(moq)}, pack size {Plain(packSize)}). Nearest valid quantity: {Plain(NearestValid(quantity, moq, packSize))}."));
    }

    /// <summary>The smallest quantity at least <paramref name="quantity"/> and the minimum that is a whole number of packs.</summary>
    public static decimal NearestValid(decimal quantity, decimal moq, decimal packSize) =>
        Math.Ceiling(Math.Max(quantity, moq) / packSize) * packSize;

    private static string Plain(decimal value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}

/// <summary>
/// The price of a new line (ADR 0030): the supplier's price in effect on the order date, and only in the order's currency;
/// anything else is SS402, as <c>trg_po_line_validate</c> answers. A line keeps its price afterwards.
/// </summary>
internal static class LinePricing
{
    public static Result<decimal> PriceFor(string partNumber, string orderCurrency, DateOnly orderDate, decimal? unitPrice, string? priceCurrency)
    {
        if (unitPrice is not { } price || !string.Equals(priceCurrency, orderCurrency, StringComparison.Ordinal))
        {
            return Error.BusinessRule("SS402", string.Create(CultureInfo.InvariantCulture,
                $"Part {partNumber} has no price in {orderCurrency} on {orderDate:yyyy-MM-dd} from this supplier."));
        }

        return price;
    }
}

/// <summary>The release decision of a submitted order and how it reads (STAGE_7_PLAN 14.12 items 1, 2 and 8).</summary>
internal sealed record ReleaseDecision(bool ApprovalRequired)
{
    /// <summary>The kind of the immediate release, or <see langword="null"/> while the order waits for approval.</summary>
    public string? ImmediateRelease => ApprovalRequired ? null : OrderReleaseKinds.AutoBelowThreshold;
}

internal static class OrderReleases
{
    /// <summary>
    /// At submit: an order above its currency's threshold, or in a currency without one, waits for approval; any other is
    /// released at once. <c>procurement.submit_purchase_order</c> decides the same and stores it.
    /// </summary>
    public static ReleaseDecision Decide(decimal total, decimal? threshold) => new(ApprovalThreshold.Requires(total, threshold));

    /// <summary>How the screen and the audit word a release, e.g. "Released automatically: below the EUR threshold".</summary>
    public static string? Note(string? releaseKind, string currencyCode) => releaseKind switch
    {
        OrderReleaseKinds.AutoBelowThreshold => $"Released automatically: below the {currencyCode} threshold",
        OrderReleaseKinds.Approved => "Released by approval",
        _ => null,
    };
}

/// <summary>A supplier as a new order needs it: its code, whether it is archived and its currency.</summary>
internal sealed record SupplierFacts(string Code, bool IsArchived, string CurrencyCode);

/// <summary>
/// The references of a new order (STAGE_7_PLAN 4.1): a known supplier, active, and an active hub. A hub missing from
/// Procurement's copy passes, because Inventory is the source of truth and its expected receipt refuses an archived
/// warehouse (14.10 item 3, 7p); <c>trg_purchase_order_references_active</c> answers the same. Returns the order's
/// currency, the supplier's.
/// </summary>
internal static class NewOrderReferences
{
    public static Result<string> Check(SupplierFacts? supplier, ChosenReference? hub)
    {
        if (supplier is null)
        {
            return OrderErrors.UnknownSupplier;
        }

        ChosenReference[] references = hub is { } known
            ? [new("supplier", supplier.Code, supplier.IsArchived), known]
            : [new("supplier", supplier.Code, supplier.IsArchived)];
        var active = ActiveReferences.Require(references);
        return active.IsFailure ? active.Error : supplier.CurrencyCode;
    }
}
