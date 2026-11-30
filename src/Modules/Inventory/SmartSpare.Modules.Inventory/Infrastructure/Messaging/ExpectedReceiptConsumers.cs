using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartSpare.Infrastructure.Messaging.Outbox;
using SmartSpare.Modules.Inventory.Infrastructure.Persistence;
using SmartSpare.Modules.Procurement.Contracts;

namespace SmartSpare.Modules.Inventory.Infrastructure.Messaging;

/// <summary>
/// Keeps <c>inventory.expected_receipt</c> from a released purchase order (X13, STAGE_7_PLAN 5.3 and 14.14). Runs in
/// Inventory's transaction with the inbox row, so a redelivered event is skipped; <c>inventory.apply_purchase_order_released</c>
/// applies it only if its revision is newer than the last one handled for the order, and refuses an archived hub (SS500),
/// which dead-letters the message for an operator (14.10 item 3).
/// </summary>
[IntegrationEventConsumer(Name)]
internal sealed class PurchaseOrderReleasedConsumer(InventoryDbContext db) : IIntegrationEventConsumer<PurchaseOrderReleased>
{
    public const string Name = "inventory.purchase-order-released";

    public Task Handle(PurchaseOrderReleased integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        return ExpectedReceiptRelease.ApplyAsync(
            db, integrationEvent.OccurredAt, integrationEvent.PurchaseOrderId, integrationEvent.Number, integrationEvent.SupplierId,
            integrationEvent.WarehouseId, integrationEvent.ExpectedArrivalDate, integrationEvent.Revision, integrationEvent.Lines, cancellationToken);
    }
}

/// <summary>A released order back in draft (14.14 item 3): its expected receipts go, as for a cancellation, if the revision is newer.</summary>
[IntegrationEventConsumer(Name)]
internal sealed class PurchaseOrderReturnedToDraftConsumer(InventoryDbContext db) : IIntegrationEventConsumer<PurchaseOrderReturnedToDraft>
{
    public const string Name = "inventory.purchase-order-returned-to-draft";

    public Task Handle(PurchaseOrderReturnedToDraft integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        return ExpectedReceiptClosure.ApplyAsync(db, integrationEvent.OccurredAt, integrationEvent.PurchaseOrderId, integrationEvent.Number, integrationEvent.Revision, cancellationToken);
    }
}

/// <summary>A released order cancelled (14.14 item 4): its open receipts go if the revision is newer; received stock stays.</summary>
[IntegrationEventConsumer(Name)]
internal sealed class PurchaseOrderCancelledConsumer(InventoryDbContext db) : IIntegrationEventConsumer<PurchaseOrderCancelled>
{
    public const string Name = "inventory.purchase-order-cancelled";

    public Task Handle(PurchaseOrderCancelled integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        return ExpectedReceiptClosure.ApplyAsync(db, integrationEvent.OccurredAt, integrationEvent.PurchaseOrderId, integrationEvent.Number, integrationEvent.Revision, cancellationToken);
    }
}

/// <summary><c>inventory.apply_purchase_order_closed</c>: the receipts of a returned or cancelled order go, a tombstone keeps the revision.</summary>
internal static class ExpectedReceiptClosure
{
    public static Task ApplyAsync(InventoryDbContext db, DateTimeOffset occurredAt, long purchaseOrderId, string number, int revision, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync(
            "SELECT inventory.apply_purchase_order_closed(@occurred_at, @id, @number, @revision)",
            [
                new NpgsqlParameter<DateTimeOffset>("occurred_at", occurredAt),
                new NpgsqlParameter<long>("id", purchaseOrderId),
                new NpgsqlParameter<string>("number", number),
                new NpgsqlParameter<int>("revision", revision),
            ],
            cancellationToken);
}

/// <summary><c>inventory.apply_purchase_order_released</c>: the order's open lines replace its expected receipts if the revision is newer.</summary>
internal static class ExpectedReceiptRelease
{
    public static Task ApplyAsync(
        InventoryDbContext db, DateTimeOffset occurredAt, long purchaseOrderId, string number, int supplierId, short warehouseId,
        DateOnly? expectedArrivalDate, int revision, IReadOnlyList<PurchaseOrderOpenLine> lines, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync(
            "SELECT inventory.apply_purchase_order_released(@occurred_at, @id, @number, @supplier, @warehouse, @expected, @revision, @lines, @parts, @open)",
            [
                new NpgsqlParameter<DateTimeOffset>("occurred_at", occurredAt),
                new NpgsqlParameter<long>("id", purchaseOrderId),
                new NpgsqlParameter<string>("number", number),
                new NpgsqlParameter<int>("supplier", supplierId),
                new NpgsqlParameter<short>("warehouse", warehouseId),
                new NpgsqlParameter("expected", NpgsqlTypes.NpgsqlDbType.Date) { Value = (object?)expectedArrivalDate ?? DBNull.Value },
                new NpgsqlParameter<int>("revision", revision),
                new NpgsqlParameter<long[]>("lines", [.. lines.Select(l => l.LineId)]),
                new NpgsqlParameter<long[]>("parts", [.. lines.Select(l => l.PartId)]),
                new NpgsqlParameter<decimal[]>("open", [.. lines.Select(l => l.OpenQuantity)]),
            ],
            cancellationToken);
}
