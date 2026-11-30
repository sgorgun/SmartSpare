using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartSpare.Infrastructure.Messaging.Outbox;
using SmartSpare.Modules.Inventory.Infrastructure.Persistence;
using SmartSpare.Modules.Procurement.Contracts;

namespace SmartSpare.Modules.Inventory.Infrastructure.Messaging;

/// <summary>
/// Posts a goods receipt into stock (ADR 0031 decisions 6 and 7, STAGE_7_PLAN 5.3, PR 7q2), in Inventory's transaction with
/// the inbox row: <c>inventory.post_goods_receipt</c> writes one <c>RECEIPT_PO</c> per receipt line, guaranteed by the key
/// of <c>inventory.goods_receipt_posting</c> even if the message is delivered twice under another id. Then each touched
/// order's state after posting replaces its expected receipts like a release, gated by the order revision (14.14 item 5);
/// an order with nothing left open is closed. A receipt never fails here: stock only grows.
/// </summary>
[IntegrationEventConsumer(Name)]
internal sealed class GoodsReceiptPostedConsumer(InventoryDbContext db) : IIntegrationEventConsumer<GoodsReceiptPosted>
{
    public const string Name = "inventory.goods-receipt-posted";

    public async Task Handle(GoodsReceiptPosted integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var lines = integrationEvent.Lines;
        await db.Database.ExecuteSqlRawAsync(
            "SELECT inventory.post_goods_receipt(@occurred_at, @receipt, @number, @warehouse, @lines, @order_lines, @parts, @quantities, @costs)",
            [
                new NpgsqlParameter<DateTimeOffset>("occurred_at", integrationEvent.PostedAt),
                new NpgsqlParameter<long>("receipt", integrationEvent.GoodsReceiptId),
                new NpgsqlParameter<string>("number", integrationEvent.Number),
                new NpgsqlParameter<short>("warehouse", integrationEvent.WarehouseId),
                new NpgsqlParameter<long[]>("lines", [.. lines.Select(l => l.ReceiptLineId)]),
                new NpgsqlParameter<long[]>("order_lines", [.. lines.Select(l => l.PurchaseOrderLineId)]),
                new NpgsqlParameter<long[]>("parts", [.. lines.Select(l => l.PartId)]),
                new NpgsqlParameter<decimal[]>("quantities", [.. lines.Select(l => l.Quantity)]),
                new NpgsqlParameter<decimal[]>("costs", [.. lines.Select(l => l.UnitCost)]),
            ],
            cancellationToken).ConfigureAwait(false);

        foreach (var order in integrationEvent.Orders)
        {
            await (order.OpenLines.Count > 0
                ? ExpectedReceiptRelease.ApplyAsync(
                    db, integrationEvent.OccurredAt, order.PurchaseOrderId, order.Number, integrationEvent.SupplierId, integrationEvent.WarehouseId,
                    order.ExpectedArrivalDate, order.Revision, order.OpenLines, cancellationToken)
                : ExpectedReceiptClosure.ApplyAsync(db, integrationEvent.OccurredAt, order.PurchaseOrderId, order.Number, order.Revision, cancellationToken))
                .ConfigureAwait(false);
        }
    }
}
