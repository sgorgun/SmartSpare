using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartSpare.Modules.Procurement.Domain.GoodsReceipts;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;

namespace SmartSpare.Modules.Procurement.Infrastructure.Queries;

/// <summary>The goods receipt's one write path in the database (ADR 0031).</summary>
internal static class GoodsReceiptFunctions
{
    /// <summary>
    /// <c>procurement.post_goods_receipt</c>: checks the Receive permission, the hub and every line again, creates and posts
    /// the receipt and returns its id.
    /// </summary>
    public static Task<long> PostAsync(
        ProcurementDbContext db, int supplierId, short warehouseId, string? deliveryNote, IReadOnlyList<ReceiptLineDraft> lines, CancellationToken cancellationToken) =>
        db.Database.SqlQueryRaw<long>(
                "SELECT procurement.post_goods_receipt(@supplier, @warehouse, @note, @lines, @quantities) AS \"Value\"",
                new NpgsqlParameter<int>("supplier", supplierId),
                new NpgsqlParameter<short>("warehouse", warehouseId),
                new NpgsqlParameter("note", NpgsqlTypes.NpgsqlDbType.Text) { Value = (object?)deliveryNote ?? DBNull.Value },
                new NpgsqlParameter<long[]>("lines", [.. lines.Select(l => l.PurchaseOrderLineId)]),
                new NpgsqlParameter<decimal[]>("quantities", [.. lines.Select(l => l.Quantity)]))
            .SingleAsync(cancellationToken);
}
