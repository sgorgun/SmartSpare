using SmartSpare.ApiContracts.Procurement;
using SmartSpare.Modules.Procurement.Contracts;
using SmartSpare.Modules.Procurement.Domain.GoodsReceipts;
using SmartSpare.Modules.Procurement.Domain.PurchaseOrders;
using SmartSpare.Modules.Procurement.Features.GoodsReceipts;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Procurement;

/// <summary>
/// The rules of a goods receipt (ADR 0031, STAGE_7_PLAN 14.15): the hub, a released order of this supplier and hub, no
/// receipt against a cancelled order or one returned to draft, a valid quantity, never above the open quantity (no
/// tolerance), and the status after a receipt.
/// </summary>
public sealed class GoodsReceiptRulesTests
{
    private const int Supplier = 7;
    private const short Vln = 1;
    private const short Kns = 2;

    private static readonly HubRights VlnKeeper = HubRights.At(Vln);

    [Fact]
    public void A_partial_receipt_of_released_lines_books_their_price_as_cost()
    {
        var known = Known(Line(10, PoStatus.Exported, quantity: 40, received: 0, price: 46.00m), Line(11, PoStatus.PartiallyReceived, quantity: 10, received: 4));

        var drafts = GoodsReceiptRules.Decide(Supplier, Vln, VlnKeeper, [new(10, 20), new(11, 6)], known).Value;

        drafts.ShouldBe([new ReceiptLineDraft(10, 1000, 510, 20, 46.00m), new ReceiptLineDraft(11, 1000, 511, 6, 3.10m)]);
    }

    [Fact]
    public void A_keeper_receives_only_at_the_own_hub_and_any_hub_passes_everywhere()
    {
        var known = Known(Line(10, PoStatus.Approved, warehouse: Kns));

        GoodsReceiptRules.Decide(Supplier, Kns, VlnKeeper, [new(10, 1)], known).Error.ShouldBe(GoodsReceiptErrors.NotYourHub);
        GoodsReceiptRules.Decide(Supplier, Kns, HubRights.Everywhere, [new(10, 1)], known).IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData("Cancelled", "cancelled")]
    [InlineData("Draft", "draft")]
    [InlineData("PendingApproval", "pending approval")]
    [InlineData("Received", "received")]
    public void Nothing_is_received_against_an_order_that_is_not_released(string status, string words)
    {
        var refused = GoodsReceiptRules.Decide(Supplier, Vln, VlnKeeper, [new(10, 1)], Known(Line(10, Enum.Parse<PoStatus>(status)))).Error;

        refused.Code.ShouldBe("SS300");
        refused.Description.ShouldBe($"Purchase order PO-2026-000412 is {words} and cannot be received.", "a draft includes an order returned to draft");
    }

    [Fact]
    public void An_over_receipt_is_refused_without_tolerance()
    {
        var known = Known(Line(10, PoStatus.PartiallyReceived, quantity: 40, received: 20));

        GoodsReceiptRules.Decide(Supplier, Vln, VlnKeeper, [new(10, 20)], known).IsSuccess.ShouldBeTrue("exactly the open quantity");
        var refused = GoodsReceiptRules.Decide(Supplier, Vln, VlnKeeper, [new(10, 20.001m)], known).Error;

        refused.Code.ShouldBe("SS403");
        refused.Description.ShouldBe("Part P-10: 20.001 exceeds the open quantity 20 of purchase order PO-2026-000412; an over-receipt is refused.");
    }

    [Fact]
    public void A_receipt_needs_lines_each_once_known_and_of_its_supplier_and_hub()
    {
        var known = Known(Line(10, PoStatus.Approved), Line(12, PoStatus.Approved, supplier: 9));

        GoodsReceiptRules.Decide(Supplier, Vln, VlnKeeper, [], known).Error.ShouldBe(GoodsReceiptErrors.NoLines);
        GoodsReceiptRules.Decide(Supplier, Vln, VlnKeeper, [new(10, 1), new(10, 2)], known).Error.ShouldBe(GoodsReceiptErrors.DuplicateLine);
        GoodsReceiptRules.Decide(Supplier, Vln, VlnKeeper, [new(99, 1)], known).Error.Code.ShouldBe("Procurement.UnknownOrderLine");
        GoodsReceiptRules.Decide(Supplier, Vln, VlnKeeper, [new(12, 1)], known).Error.Code.ShouldBe("Procurement.ReceiptLineMismatch");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(1.0005)]
    public void A_received_quantity_is_positive_with_at_most_three_decimals(decimal quantity) =>
        GoodsReceiptRules.Decide(Supplier, Vln, VlnKeeper, [new(10, quantity)], Known(Line(10, PoStatus.Approved))).Error.Code
            .ShouldBe("Procurement.InvalidQuantity");

    [Fact]
    public void An_order_is_received_once_every_line_is_complete()
    {
        GoodsReceiptRules.StatusAfter([(40m, 40m), (10m, 10m)]).ShouldBe(PoStatus.Received);
        GoodsReceiptRules.StatusAfter([(40m, 40m), (10m, 4m)]).ShouldBe(PoStatus.PartiallyReceived);
        GoodsReceiptRules.Receivable(PoStatus.Exported).ShouldBeTrue();
        GoodsReceiptRules.Receivable(PoStatus.Cancelled).ShouldBeFalse();
    }

    [Fact]
    public void The_receipt_list_pages_from_one_with_at_most_a_hundred_receipts()
    {
        GoodsReceiptRules.CheckPage(1, 20).ShouldBeNull();
        GoodsReceiptRules.CheckPage(0, 20).ShouldBe(SharedKernel.MasterData.CatalogErrors.InvalidPaging);
        GoodsReceiptRules.CheckPage(1, 101).ShouldBe(SharedKernel.MasterData.CatalogErrors.InvalidPaging);
        GoodsReceiptRules.MaxPageSize.ShouldBe(ApiContracts.MasterData.CatalogLimits.MaxPageSize);
        GoodsReceiptRules.ReceivableStatuses().ShouldBe([PoStatus.Approved, PoStatus.Exported, PoStatus.PartiallyReceived], "the read and the rule agree");
    }

    [Fact]
    public void The_request_validator_refuses_what_the_rules_refuse_before_any_lookup()
    {
        var validator = new PostGoodsReceiptRequestValidator();

        validator.Validate(new PostGoodsReceiptRequest(Supplier, Vln, null, [])).IsValid.ShouldBeFalse();
        validator.Validate(new PostGoodsReceiptRequest(Supplier, Vln, null, [new(10, 1), new(10, 1)])).Errors
            .ShouldContain(e => e.ErrorMessage == "Each purchase-order line appears only once on a goods receipt.");
        validator.Validate(new PostGoodsReceiptRequest(Supplier, Vln, new string('x', 51), [new(10, 1)])).IsValid.ShouldBeFalse();
        new PostGoodsReceiptCommandValidator().Validate(new PostGoodsReceiptCommand(new PostGoodsReceiptRequest(Supplier, Vln, "DN-1", [new(10, 1)])))
            .IsValid.ShouldBeTrue();
    }

    [Fact]
    public void The_event_carries_the_received_lines_and_each_orders_open_state_after_posting()
    {
        var at = new DateTimeOffset(2026, 12, 2, 8, 40, 0, TimeSpan.Zero);
        var receipt = new PostedReceipt(512, "GR-2026-000041", Supplier, Vln,
            [new PostedReceiptLine(1204, 1001, 20, 520, 2m, 3.10m), new PostedReceiptLine(1203, 1000, 10, 510, 20m, 46.00m)]);
        OrderAfterReceipt[] orders =
        [
            new(1001, "PO-2026-000413", 4, null, [new OrderLineAfterReceipt(20, 520, 2m, 2m)]),
            new(1000, "PO-2026-000412", 7, new DateOnly(2026, 12, 14), [new OrderLineAfterReceipt(10, 510, 40m, 20m), new OrderLineAfterReceipt(11, 505, 5m, 0m)]),
        ];

        var posted = GoodsReceiptEvents.Posted(receipt, orders, Guid.Empty, at);

        posted.Lines.Select(l => l.ReceiptLineId).ShouldBe([1203L, 1204L], "in receipt line order");
        posted.Orders.Select(o => (o.PurchaseOrderId, o.Revision)).ShouldBe([(1000L, 7), (1001L, 4)], "in order id order");
        posted.Orders[0].OpenLines.Select(l => (l.LineId, l.OpenQuantity)).ShouldBe([(11L, 5m), (10L, 20m)], "every line still open, in part order");
        posted.Orders[1].OpenLines.ShouldBeEmpty("a received order has nothing open: Inventory closes it");
        posted.OccurredAt.ShouldBe(at);
    }

    private static ReceivableLine Line(
        long id, PoStatus status, decimal quantity = 10, decimal received = 0, decimal price = 3.10m, int supplier = Supplier, short warehouse = Vln) =>
        new(id, 1000, "PO-2026-000412", supplier, warehouse, status, 500 + id, $"P-{id}", quantity, received, price);

    private static Dictionary<long, ReceivableLine> Known(params ReceivableLine[] lines) => lines.ToDictionary(l => l.PurchaseOrderLineId);
}
