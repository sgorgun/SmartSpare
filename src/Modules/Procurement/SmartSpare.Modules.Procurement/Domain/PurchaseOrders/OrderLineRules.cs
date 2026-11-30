using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Procurement.Domain.PurchaseOrders;

/// <summary>A part as Procurement's copy knows it: its OEM number and whether it is active in the catalogue.</summary>
internal sealed record PartFacts(long PartId, string Number, bool IsActive);

/// <summary>A supplier's offer of a part: its terms and whether the part supplier is archived.</summary>
internal sealed record OfferFacts(long Id, long PartId, decimal Moq, decimal PackSize, bool IsArchived);

/// <summary>The price of an offer in effect on the order date.</summary>
internal sealed record PriceFacts(decimal UnitPrice, string CurrencyCode);

/// <summary>A requested line: the part and the quantity.</summary>
internal sealed record RequestedLine(long PartId, decimal Quantity);

/// <summary>
/// The rules of a purchase-order line over the records the handler loaded (STAGE_7_PLAN 5.1, ADR 0030), in the order
/// <c>trg_po_line_validate</c> checks them: a known part (Procurement.UnknownPart), active (SS500), offered by the
/// supplier (SS401), by an active part supplier (SS500), within the supplier's terms (SS400), priced in the order's
/// currency on the order date (SS402). A part already on the order keeps its price and its line, even if its part
/// supplier was archived meanwhile (new writes only, 14.9).
/// </summary>
internal static class OrderLineRules
{
    public static readonly Error UnknownPart = Error.BusinessRule(
        "Procurement.UnknownPart", "The part is not in the catalogue (or has not reached Procurement yet).");

    public static Result<IReadOnlyList<PurchaseOrderLineDraft>> Decide(
        PurchaseOrder order,
        IReadOnlyList<RequestedLine> lines,
        IReadOnlyDictionary<long, PartFacts> parts,
        IReadOnlyDictionary<long, OfferFacts> offers,
        IReadOnlyDictionary<long, PriceFacts> prices,
        DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(offers);
        ArgumentNullException.ThrowIfNull(prices);
        var drafts = new List<PurchaseOrderLineDraft>(lines.Count);
        foreach (var line in lines)
        {
            var draft = DecideLine(order, line, parts, offers, prices, today);
            if (draft.IsFailure)
            {
                return draft.Error;
            }

            drafts.Add(draft.Value);
        }

        return drafts;
    }

    private static Result<PurchaseOrderLineDraft> DecideLine(
        PurchaseOrder order, RequestedLine line, IReadOnlyDictionary<long, PartFacts> parts,
        IReadOnlyDictionary<long, OfferFacts> offers, IReadOnlyDictionary<long, PriceFacts> prices, DateOnly today)
    {
        if (!parts.TryGetValue(line.PartId, out var part))
        {
            return UnknownPart;
        }

        var kept = order.PriceOf(line.PartId);
        if (!part.IsActive && kept is null)
        {
            return CatalogErrors.ArchivedReference("part", part.Number);
        }

        if (!offers.TryGetValue(line.PartId, out var offer))
        {
            return OrderErrors.NotOffered(part.Number);
        }

        if (offer.IsArchived && kept is null)
        {
            return CatalogErrors.ArchivedReference("part supplier of part", part.Number);
        }

        if (OrderQuantityTerms.CheckQuantity(part.Number, line.Quantity, offer.Moq, offer.PackSize) is { } terms)
        {
            return terms;
        }

        if (kept is { } price)
        {
            return new PurchaseOrderLineDraft(line.PartId, line.Quantity, price);
        }

        var current = prices.GetValueOrDefault(offer.Id);
        var priced = LinePricing.PriceFor(part.Number, order.CurrencyCode, today, current?.UnitPrice, current?.CurrencyCode);
        return priced.IsFailure ? priced.Error : new PurchaseOrderLineDraft(line.PartId, line.Quantity, priced.Value);
    }
}

/// <summary>An offer a new purchase-order line accepts, with the price it would get today.</summary>
internal sealed record OrderableOffer(OfferFacts Offer, PartFacts Part, decimal UnitPrice);

/// <summary>
/// The parts a new line of an order in <c>currency</c> accepts today (PR 7r2): the picker offers exactly these, so it never
/// offers what <see cref="OrderLineRules"/> refuses (STAGE_7_PLAN 14.11 item 2). A known, active part, offered by an active
/// part supplier, with a price in effect today in the order's currency. Quantity terms are not a filter: every offer has
/// a valid quantity (its minimum, a multiple of the pack size), which the picker proposes.
/// </summary>
internal static class OrderableOffers
{
    public static IReadOnlyList<OrderableOffer> Select(
        IEnumerable<OfferFacts> offers, IReadOnlyDictionary<long, PartFacts> parts, IReadOnlyDictionary<long, PriceFacts> prices, string currency)
    {
        ArgumentNullException.ThrowIfNull(offers);
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(prices);
        return
        [
            .. offers
                .Where(o => !o.IsArchived)
                .Select(o => (Offer: o, Part: parts.GetValueOrDefault(o.PartId), Price: prices.GetValueOrDefault(o.Id)))
                .Where(x => x.Part is { IsActive: true } && x.Price is { } price && string.Equals(price.CurrencyCode, currency, StringComparison.Ordinal))
                .Select(x => new OrderableOffer(x.Offer, x.Part!, x.Price!.UnitPrice)),
        ];
    }
}
