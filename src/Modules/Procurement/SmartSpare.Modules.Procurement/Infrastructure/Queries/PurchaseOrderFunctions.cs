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
}
