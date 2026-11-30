using SmartSpare.ApiContracts.Authorization;
using SmartSpare.Infrastructure.Messaging.Outbox;
using SmartSpare.Modules.Procurement.Contracts;

namespace SmartSpare.Topology.Tests;

/// <summary>
/// The goods-receipt round trip of the services topology (ADR 0031, STAGE_7_PLAN 5.3, PR 7q2): the Procurement service's
/// outbox publishes <see cref="GoodsReceiptPosted"/> over RabbitMQ, and the Inventory service, on its own login, posts one
/// <c>RECEIPT_PO</c> per receipt line and replaces the order's expected receipts. The same receipt published again under a
/// new message id, which no inbox can recognise, moves nothing: the posting key holds.
/// </summary>
[Trait("Category", "Topology")]
[Collection(TopologyGroup.Name)]
public sealed class GoodsReceiptTopologyTests(TopologyFixture topology)
{
    private readonly string _tag = "GR" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_goods_receipt_posted_in_procurement_moves_stock_once_in_the_inventory_service_over_rabbitmq()
    {
        var keeper = await topology.CreateUserAsync("topo.gr.keeper", [AppRoles.WarehouseKeeper]);
        var hub = await topology.ScalarAsync<short>("SELECT id FROM inventory.warehouse WHERE code = 'KLP'");
        var part = await topology.ScalarAsync<long>(
            $"""
            INSERT INTO catalog.part (brand_id, oem_part_number, description, category_id, uom_id, unit_cost)
            SELECT b.id, '{_tag}-OIL', 'Topology receipt part', c.id, u.id, 4.20
            FROM catalog.brand b, ref.part_category c, ref.unit_of_measure u
            WHERE b.code = 'JD' AND c.code = 'OIL_FILTER' AND u.code = 'PCS'
            RETURNING id
            """);
        var receiptLine = -Random.Shared.NextInt64(1_000_000, 9_000_000);
        var posted = new GoodsReceiptPosted(
            receiptLine, $"GR-2099-{-receiptLine % 1_000_000:D6}", 1, hub,
            [new GoodsReceiptPostedLine(receiptLine, receiptLine, receiptLine, part, 12, 4.20m)],
            [new GoodsReceiptOrderState(receiptLine, "PO-2099-000001", 3, null, [new PurchaseOrderOpenLine(receiptLine, part, 8)])],
            keeper, DateTimeOffset.UtcNow);

        await PublishFromProcurementAsync(posted);
        await WaitUntilAsync("SELECT EXISTS (SELECT 1 FROM inventory.goods_receipt_posting WHERE goods_receipt_line_id = @l)", receiptLine);

        (await topology.ScalarAsync<decimal>("SELECT on_hand_qty FROM inventory.stock_balance WHERE warehouse_id = @h AND part_id = @p", ("h", hub), ("p", part)))
            .ShouldBe(12);
        (await topology.ScalarAsync<decimal>("SELECT open_qty FROM inventory.expected_receipt WHERE purchase_order_line_id = @l", ("l", receiptLine)))
            .ShouldBe(8, "the order's state after the receipt");

        // The same receipt again, under another message id: delivered, and nothing moves.
        await PublishFromProcurementAsync(posted with { Id = Guid.NewGuid() });
        await WaitUntilAsync(
            "SELECT count(*) = 2 FROM procurement.outbox_message WHERE processed_at IS NOT NULL AND (payload ->> 'goodsReceiptId')::bigint = @l", receiptLine);
        await WaitUntilAsync("SELECT count(*) = 2 FROM inventory.inbox_message WHERE consumer = 'inventory.goods-receipt-posted' AND message_id IN "
                             + "(SELECT id FROM procurement.outbox_message WHERE (payload ->> 'goodsReceiptId')::bigint = @l)", receiptLine);
        (await topology.ScalarAsync<long>("SELECT count(*) FROM inventory.stock_movement WHERE part_id = @p AND movement_type_code = 'RECEIPT_PO'", ("p", part)))
            .ShouldBe(1, "one receipt line, one movement, enforced by inventory.goods_receipt_posting");
    }

    /// <summary>Writes the event to Procurement's outbox as its unit of work does; the Procurement service publishes it.</summary>
    private async Task PublishFromProcurementAsync(GoodsReceiptPosted posted)
    {
        var message = IntegrationEventSerializer.ToOutboxMessage(posted);
        await topology.ScalarAsync<int>(
            "INSERT INTO procurement.outbox_message (id, occurred_at, type, payload) VALUES (@id, @at, @type, @payload::jsonb) RETURNING 1",
            ("id", message.Id), ("at", message.OccurredAt), ("type", message.Type), ("payload", message.Payload));
    }

    private async Task WaitUntilAsync(string sql, long receiptLine)
    {
        for (var attempt = 0; attempt < 60; attempt++)
        {
            if (await topology.ScalarAsync<bool>(sql, ("l", receiptLine)))
            {
                return;
            }

            await Task.Delay(500, Ct);
        }

        (await topology.ScalarAsync<bool>(sql, ("l", receiptLine))).ShouldBeTrue("the receipt crossed the broker within 30 s");
    }
}
