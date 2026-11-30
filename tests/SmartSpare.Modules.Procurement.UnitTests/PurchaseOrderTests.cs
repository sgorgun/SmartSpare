using FluentValidation.TestHelper;
using SmartSpare.ApiContracts.Procurement;
using SmartSpare.Modules.Procurement.Domain.PurchaseOrders;
using SmartSpare.Modules.Procurement.Features.PurchaseOrders;

namespace SmartSpare.Modules.Procurement;

/// <summary>
/// Purchase orders (STAGE_7_PLAN 5.1 and 14.12, PR 7o1b): the draft, its lines with the supplier's terms and fixed prices,
/// the decision at submit and how a release reads. The database repeats each rule with the same words (procurement/0015).
/// </summary>
public sealed class PurchaseOrderTests
{
    private static readonly Guid Author = Guid.Parse("00000000-0000-4000-8000-000000000002");

    [Fact]
    public void A_draft_takes_the_suppliers_currency_and_an_urgent_one_needs_a_reason()
    {
        var order = PurchaseOrder.Draft(7, 1, "EUR", isUrgent: false, urgentReason: "ignored", Author).Value;
        order.Status.ShouldBe(PoStatus.Draft);
        order.CurrencyCode.ShouldBe("EUR");
        order.UrgentReason.ShouldBeNull("only an urgent order keeps a reason");
        order.CreatedBy.ShouldBe(Author);

        PurchaseOrder.Draft(7, 1, "EUR", isUrgent: true, urgentReason: "  ", Author).Error.ShouldBe(PurchaseOrder.UrgentReasonRequired);
        PurchaseOrder.Draft(7, 1, "EUR", isUrgent: true, urgentReason: new string('x', 301), Author).Error.ShouldBe(PurchaseOrder.UrgentReasonRequired);
        PurchaseOrder.Draft(7, 1, "EUR", isUrgent: true, urgentReason: " Lexion breakdown ", Author).Value.UrgentReason.ShouldBe("Lexion breakdown");
    }

    [Fact]
    public void A_line_set_has_one_to_fifty_lines_each_part_once_with_positive_quantities()
    {
        PurchaseOrder.CheckLines([]).Error.ShouldBe(PurchaseOrder.NoLines);
        PurchaseOrder.CheckLines([.. Enumerable.Range(1, 51).Select(i => Line(i, 1))]).Error.ShouldBe(PurchaseOrder.TooManyLines);
        PurchaseOrder.CheckLines([Line(1, 1), Line(1, 2)]).Error.ShouldBe(PurchaseOrder.DuplicatePart);
        PurchaseOrder.CheckLines([Line(1, 0)]).Error.ShouldBe(PurchaseOrder.InvalidQuantity);
        PurchaseOrder.CheckLines([Line(1, 1.2345m)]).Error.ShouldBe(PurchaseOrder.InvalidQuantity);
        PurchaseOrder.CheckLines([Line(1, 20), Line(2, 0.5m)]).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Replacing_lines_keeps_the_price_of_a_part_already_ordered_and_changes_only_its_quantity()
    {
        var order = Draft();
        order.ReplaceLines([Line(1, 20, price: 46.00m), Line(2, 5, price: 3.10m)]).Value.Added.Count.ShouldBe(2);

        // The price list moved to 50.00, but part 1 keeps 46.00 (ADR 0030); part 2 goes, part 3 comes at today's price.
        var changes = order.ReplaceLines([Line(1, 40, price: order.PriceOf(1)!.Value), Line(3, 2, price: 9.90m)]).Value;

        changes.Changed.ShouldHaveSingleItem().PartId.ShouldBe(1);
        changes.Removed.ShouldHaveSingleItem().PartId.ShouldBe(2);
        changes.Added.ShouldHaveSingleItem().PartId.ShouldBe(3);
        order.Lines.Select(l => (l.PartId, l.Quantity, l.UnitPrice)).ShouldBe([(1L, 40m, 46.00m), (3L, 2m, 9.90m)], ignoreOrder: true);
        order.PriceOf(2).ShouldBeNull();
    }

    [Fact]
    public void The_same_lines_again_change_nothing()
    {
        var order = Draft();
        order.ReplaceLines([Line(1, 20, price: 46.00m)]);

        order.ReplaceLines([Line(1, 20, price: 46.00m)]).Value.IsEmpty.ShouldBeTrue();
    }

    [Fact]
    public void A_line_set_that_breaks_a_rule_leaves_the_lines_as_they_were()
    {
        var order = Draft();
        order.ReplaceLines([Line(1, 20, price: 46.00m)]);

        order.ReplaceLines([Line(1, 20), Line(1, 30)]).Error.ShouldBe(PurchaseOrder.DuplicatePart);

        order.Lines.ShouldHaveSingleItem().Quantity.ShouldBe(20);
    }

    [Fact]
    public void Only_a_draft_with_lines_can_be_submitted()
    {
        var order = Draft();
        order.CanSubmit().Error.ShouldBe(PurchaseOrder.NoLines);

        order.ReplaceLines([Line(1, 20, price: 46.00m)]);

        order.CanSubmit().IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData(20, 20, 20, null)]
    [InlineData(40, 20, 20, null)]
    [InlineData(7, 20, 20, "20")]
    [InlineData(25, 20, 10, "30")]
    [InlineData(2.5, 1, 0.5, null)]
    [InlineData(2.7, 1, 0.5, "3")]
    public void A_quantity_meets_the_minimum_and_whole_packs_and_a_refusal_names_the_nearest_valid_one(
        decimal quantity, decimal moq, decimal pack, string? nearest)
    {
        var error = OrderQuantityTerms.CheckQuantity("RE900004", quantity, moq, pack);

        if (nearest is null)
        {
            error.ShouldBeNull();
            return;
        }

        error!.Code.ShouldBe("SS400");
        error.Description.ShouldEndWith($"Nearest valid quantity: {nearest}.");
        error.Description.ShouldStartWith("Part RE900004: ");
    }

    [Fact]
    public void A_refused_quantity_reads_as_the_database_says_it()
    {
        // trg_po_line_validate raises the same sentence (procurement/0015).
        OrderQuantityTerms.CheckQuantity("RE900004", 7, 20, 20)!.Description
            .ShouldBe("Part RE900004: 7 violates the supplier's terms (minimum 20, pack size 20). Nearest valid quantity: 20.");
    }

    [Fact]
    public void A_line_is_priced_only_in_the_orders_currency()
    {
        var today = new DateOnly(2026, 11, 30);

        LinePricing.PriceFor("RE900004", "EUR", today, 46.00m, "EUR").Value.ShouldBe(46.00m);
        var noPrice = LinePricing.PriceFor("RE900004", "EUR", today, null, null).Error;
        noPrice.Code.ShouldBe("SS402");
        noPrice.Description.ShouldBe("Part RE900004 has no price in EUR on 2026-11-30 from this supplier.");
        LinePricing.PriceFor("RE900004", "EUR", today, 52.00m, "USD").Error.Code.ShouldBe("SS402", "no FX conversion");
    }

    [Theory]
    [InlineData(4999.99, 5000, false)]
    [InlineData(5000.00, 5000, false)]
    [InlineData(5000.01, 5000, true)]
    public void Submitting_releases_at_or_below_the_threshold_and_waits_for_approval_above_it(decimal total, decimal threshold, bool required)
    {
        var decision = OrderReleases.Decide(total, threshold);

        decision.ApprovalRequired.ShouldBe(required);
        decision.ImmediateRelease.ShouldBe(required ? null : OrderReleaseKinds.AutoBelowThreshold);
    }

    [Fact]
    public void A_currency_without_a_threshold_always_waits_for_approval() =>
        OrderReleases.Decide(10, threshold: null).ImmediateRelease.ShouldBeNull("no FX conversion (14.12)");

    [Fact]
    public void A_release_reads_as_automatic_or_approved_and_never_as_a_self_approval()
    {
        OrderReleases.Note(OrderReleaseKinds.AutoBelowThreshold, "EUR").ShouldBe("Released automatically: below the EUR threshold");
        OrderReleases.Note(OrderReleaseKinds.Approved, "EUR").ShouldBe("Released by approval");
        OrderReleases.Note(null, "EUR").ShouldBeNull();
        OrderReleaseKinds.AutoBelowThreshold.ShouldBe(ReleaseKinds.AutoBelowThreshold, "the domain and the API spell the kinds alike");
        OrderReleaseKinds.Approved.ShouldBe(ReleaseKinds.Approved);
    }

    [Fact]
    public void Statuses_read_in_the_apis_spelling_and_in_words()
    {
        foreach (var status in Enum.GetValues<PoStatus>())
        {
            PurchaseOrderStatusNames.Parse(PurchaseOrderStatusNames.Of(status)).ShouldBe(status);
        }

        PurchaseOrderStatusNames.Parse("pending_approval").ShouldBeNull("the API spells it pendingApproval");
        PurchaseOrderStatuses.All.Count.ShouldBe(Enum.GetValues<PoStatus>().Length);
        OrderErrors.NotDraft(PoStatus.PendingApproval).Description.ShouldBe("A purchase order that is pending approval cannot be changed; only a draft can.");
        OrderErrors.NotDraft(PoStatus.PartiallyReceived).Code.ShouldBe("SS300");
        OrderErrors.NotOffered("CP-4821").Description.ShouldBe("The supplier does not offer part CP-4821.");
    }

    [Fact]
    public void The_shared_validators_refuse_what_the_domain_refuses()
    {
        var create = new CreatePurchaseOrderRequestValidator();
        create.TestValidate(new CreatePurchaseOrderRequest(7, 1, true, null)).ShouldHaveValidationErrorFor(r => r.UrgentReason);
        create.TestValidate(new CreatePurchaseOrderRequest(7, 1, false, null, [new(1, 20), new(1, 30)])).IsValid.ShouldBeFalse();
        create.TestValidate(new CreatePurchaseOrderRequest(7, 1, false, null, [new(1, 20)])).ShouldNotHaveAnyValidationErrors();

        var replace = new ReplacePurchaseOrderLinesRequestValidator();
        replace.TestValidate(new ReplacePurchaseOrderLinesRequest([])).IsValid.ShouldBeFalse();
        replace.TestValidate(new ReplacePurchaseOrderLinesRequest([new(1, 0)])).IsValid.ShouldBeFalse();
    }

    private static PurchaseOrder Draft() => PurchaseOrder.Draft(7, 1, "EUR", false, null, Author).Value;

    private static PurchaseOrderLineDraft Line(long part, decimal quantity, decimal price = 10.00m) => new(part, quantity, price);
}
