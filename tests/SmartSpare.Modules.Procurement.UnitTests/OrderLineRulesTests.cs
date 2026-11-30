using SmartSpare.Modules.Procurement.Domain.PurchaseOrders;

namespace SmartSpare.Modules.Procurement;

/// <summary>
/// The rules of a purchase-order line over the loaded records (STAGE_7_PLAN 5.1, ADR 0030, PR 7o1b), in the order the
/// database checks them, with the database's words; a part already on the order keeps its price and its line.
/// </summary>
public sealed class OrderLineRulesTests
{
    private const long Oil = 1042;
    private const long Filter = 1043;
    private const long Withdrawn = 1044;
    private const long Unoffered = 1045;
    private const long Unpriced = 1046;

    private static readonly DateOnly Today = new(2026, 11, 30);

    private static readonly Dictionary<long, PartFacts> Parts = new()
    {
        [Oil] = new(Oil, "RE900004", true),
        [Filter] = new(Filter, "RE504836", true),
        [Withdrawn] = new(Withdrawn, "RE000001", false),
        [Unoffered] = new(Unoffered, "CP-4821", true),
        [Unpriced] = new(Unpriced, "RE900099", true),
    };

    private static readonly Dictionary<long, OfferFacts> Offers = new()
    {
        [Oil] = new(11, Oil, 20, 20, false),
        [Filter] = new(12, Filter, 1, 1, true),
        [Withdrawn] = new(13, Withdrawn, 1, 1, false),
        [Unpriced] = new(14, Unpriced, 1, 1, false),
    };

    private static readonly Dictionary<long, PriceFacts> Prices = new()
    {
        [11] = new(46.00m, "EUR"),
        [12] = new(3.10m, "EUR"),
        [13] = new(9.90m, "EUR"),
        [14] = new(5.00m, "USD"),
    };

    [Fact]
    public void A_valid_line_is_priced_from_the_list_in_effect()
    {
        var drafts = Decide(Draft(), new RequestedLine(Oil, 40)).Value;

        drafts.ShouldHaveSingleItem().ShouldBe(new PurchaseOrderLineDraft(Oil, 40, 46.00m));
    }

    [Fact]
    public void A_part_missing_from_the_copy_is_unknown() =>
        Decide(Draft(), new RequestedLine(9999, 1)).Error.ShouldBe(OrderLineRules.UnknownPart);

    [Fact]
    public void An_inactive_part_is_refused_by_name() =>
        Decide(Draft(), new RequestedLine(Withdrawn, 1)).Error.Description.ShouldBe("The part RE000001 is archived and cannot be chosen.");

    [Fact]
    public void A_part_the_supplier_does_not_offer_is_ss401() =>
        Decide(Draft(), new RequestedLine(Unoffered, 1)).Error.ShouldBe(OrderErrors.NotOffered("CP-4821"));

    [Fact]
    public void An_archived_part_supplier_is_refused_for_a_new_line() =>
        Decide(Draft(), new RequestedLine(Filter, 1)).Error.Description
            .ShouldBe("The part supplier of part RE504836 is archived and cannot be chosen.");

    [Fact]
    public void A_quantity_outside_the_supplier_terms_is_ss400() =>
        Decide(Draft(), new RequestedLine(Oil, 7)).Error.Code.ShouldBe("SS400");

    [Fact]
    public void A_price_in_another_currency_is_ss402() =>
        Decide(Draft(), new RequestedLine(Unpriced, 1)).Error.Code.ShouldBe("SS402", "no FX conversion");

    [Fact]
    public void The_first_line_that_breaks_a_rule_is_reported() =>
        Decide(Draft(), new RequestedLine(Oil, 20), new RequestedLine(Unoffered, 1), new RequestedLine(Withdrawn, 1))
            .Error.Code.ShouldBe("SS401");

    [Fact]
    public void A_part_already_on_the_order_keeps_its_price_and_its_line_even_after_it_was_withdrawn()
    {
        var order = Draft();
        order.ReplaceLines([new PurchaseOrderLineDraft(Withdrawn, 2, 8.50m), new PurchaseOrderLineDraft(Filter, 1, 2.90m)]);

        // The list now says 9.90 and 3.10, the part was withdrawn and its part supplier archived: new writes only (14.9).
        var drafts = Decide(order, new RequestedLine(Withdrawn, 3), new RequestedLine(Filter, 2)).Value;

        drafts.ShouldBe([new PurchaseOrderLineDraft(Withdrawn, 3, 8.50m), new PurchaseOrderLineDraft(Filter, 2, 2.90m)]);
    }

    [Fact]
    public void A_kept_line_still_obeys_the_suppliers_terms()
    {
        var order = Draft();
        order.ReplaceLines([new PurchaseOrderLineDraft(Oil, 20, 46.00m)]);

        Decide(order, new RequestedLine(Oil, 30)).Error.Code.ShouldBe("SS400");
    }

    [Fact]
    public void The_part_picker_offers_exactly_the_parts_a_new_line_accepts()
    {
        // PR 7r2, STAGE_7_PLAN 14.11 item 2: a picker never offers what the server refuses, and leaves nothing out it accepts.
        var orderable = OrderableOffers.Select(Offers.Values, Parts, Prices, "EUR");

        orderable.Select(o => o.Part.PartId).ShouldBe([Oil], "the filter's part supplier is archived, the withdrawn part inactive, the other priced in USD");
        orderable.Single().UnitPrice.ShouldBe(46.00m);
        foreach (var offer in Offers.Values)
        {
            var accepted = Decide(Draft(), new RequestedLine(offer.PartId, offer.Moq)).IsSuccess;
            orderable.Any(o => o.Offer.Id == offer.Id).ShouldBe(accepted, $"part {offer.PartId} at its minimum quantity");
        }
    }

    [Fact]
    public void The_part_picker_follows_the_currency_of_the_order() =>
        OrderableOffers.Select(Offers.Values, Parts, Prices, "USD").Select(o => o.Part.PartId).ShouldBe([Unpriced]);

    private static SharedKernel.Result<IReadOnlyList<PurchaseOrderLineDraft>> Decide(PurchaseOrder order, params RequestedLine[] lines) =>
        OrderLineRules.Decide(order, lines, Parts, Offers, Prices, Today);

    private static PurchaseOrder Draft() => PurchaseOrder.Draft(7, 1, "EUR", false, null, Guid.NewGuid()).Value;
}
