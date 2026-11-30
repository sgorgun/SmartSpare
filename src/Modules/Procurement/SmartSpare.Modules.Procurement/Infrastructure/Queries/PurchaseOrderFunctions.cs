using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;

namespace SmartSpare.Modules.Procurement.Infrastructure.Queries;

/// <summary>
/// The SQL functions of purchase orders (STAGE_7_PLAN 5.1): the invariant guards the handlers call after the aggregate
/// agreed, in the same transaction.
/// </summary>
internal static class PurchaseOrderFunctions
{
    /// <summary>
    /// <c>procurement.submit_purchase_order</c>: stores whether approval is required (14.12) and releases an order that needs
    /// none at once, without an approver. Checks <c>Procurement.PurchaseOrder.Create</c> and the draft status again.
    /// </summary>
    public static Task SubmitAsync(ProcurementDbContext db, long purchaseOrderId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync("SELECT procurement.submit_purchase_order(@id)", [new NpgsqlParameter<long>("id", purchaseOrderId)], cancellationToken);

    /// <summary><c>procurement.approve_purchase_order</c>: four-eyes for everyone and the brand scope, again (14.12, #53).</summary>
    public static Task ApproveAsync(ProcurementDbContext db, long purchaseOrderId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync("SELECT procurement.approve_purchase_order(@id)", [new NpgsqlParameter<long>("id", purchaseOrderId)], cancellationToken);

    /// <summary><c>procurement.return_purchase_order_to_draft</c>: clears any approval and the decision of submit (14.12 item 5).</summary>
    public static Task ReturnToDraftAsync(ProcurementDbContext db, long purchaseOrderId, string reason, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync("SELECT procurement.return_purchase_order_to_draft(@id, @reason)",
            [new NpgsqlParameter<long>("id", purchaseOrderId), new NpgsqlParameter<string>("reason", reason)], cancellationToken);

    /// <summary><c>procurement.export_purchase_order</c>: a released order is sent to the supplier.</summary>
    public static Task ExportAsync(ProcurementDbContext db, long purchaseOrderId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync("SELECT procurement.export_purchase_order(@id)", [new NpgsqlParameter<long>("id", purchaseOrderId)], cancellationToken);

    /// <summary><c>procurement.cancel_purchase_order</c>: brand-scoped, refused once anything was received.</summary>
    public static Task CancelAsync(ProcurementDbContext db, long purchaseOrderId, string reason, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync("SELECT procurement.cancel_purchase_order(@id, @reason)",
            [new NpgsqlParameter<long>("id", purchaseOrderId), new NpgsqlParameter<string>("reason", reason)], cancellationToken);
}
