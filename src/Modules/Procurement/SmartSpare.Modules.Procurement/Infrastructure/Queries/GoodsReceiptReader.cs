using System.ComponentModel;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.ApiContracts.Procurement;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Infrastructure.Security;
using SmartSpare.Modules.Procurement.Contracts;
using SmartSpare.Modules.Procurement.Domain.GoodsReceipts;
using SmartSpare.Modules.Procurement.Domain.PurchaseOrders;
using SmartSpare.Modules.Procurement.Domain.Suppliers;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;
using SmartSpare.Modules.Procurement.Infrastructure.Queries;
using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Procurement.Infrastructure.Queries;

internal sealed record GetGoodsReceiptQuery(long Id) : IQuery<GoodsReceiptDetails>;

internal sealed record ListGoodsReceiptsQuery(int? SupplierId, short? WarehouseId, int Page, int PageSize) : IQuery<PagedResponse<GoodsReceiptSummary>>;

internal sealed record ListReceivableLinesQuery(int SupplierId, short WarehouseId) : IQuery<IReadOnlyList<ReceivableOrderLine>>;

/// <summary>
/// Reads goods receipts and the purchase-order lines a receipt may book (STAGE_7_PLAN 4.2): data access that only reads,
/// so it lives in Infrastructure (ARCHITECTURE_DECISIONS section 3); the rules it feeds are <see cref="GoodsReceiptRules"/>.
/// </summary>
internal sealed class GoodsReceiptReader(ProcurementDbContext db)
    : IQueryHandler<GetGoodsReceiptQuery, GoodsReceiptDetails>,
      IQueryHandler<ListGoodsReceiptsQuery, PagedResponse<GoodsReceiptSummary>>,
      IQueryHandler<ListReceivableLinesQuery, IReadOnlyList<ReceivableOrderLine>>
{
    public async Task<Result<GoodsReceiptDetails>> Handle(GetGoodsReceiptQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await ReadAsync(query.Id, cancellationToken).ConfigureAwait(false) is { } details ? details : GoodsReceiptErrors.NotFound;
    }

    public async Task<Result<PagedResponse<GoodsReceiptSummary>>> Handle(ListGoodsReceiptsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.Page < 1 || query.PageSize is < 1 or > CatalogLimits.MaxPageSize)
        {
            return CatalogErrors.InvalidPaging;
        }

        var receipts = db.Set<GoodsReceipt>().AsNoTracking()
            .Where(r => query.SupplierId == null || r.SupplierId == query.SupplierId)
            .Where(r => query.WarehouseId == null || r.WarehouseId == query.WarehouseId);
        var total = await receipts.CountAsync(cancellationToken).ConfigureAwait(false);
        var page = await Summaries(receipts.OrderByDescending(r => r.ReceivedAt).ThenByDescending(r => r.Id)
                .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new PagedResponse<GoodsReceiptSummary>(page, query.Page, query.PageSize, total);
    }

    public async Task<Result<IReadOnlyList<ReceivableOrderLine>>> Handle(ListReceivableLinesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var lines = await (from l in db.Set<PurchaseOrderLine>().AsNoTracking()
                           join o in db.Set<PurchaseOrder>() on l.PurchaseOrderId equals o.Id
                           join p in db.Set<PartSnapshot>() on l.PartId equals p.PartId into parts
                           from p in parts.DefaultIfEmpty()
                           where o.SupplierId == query.SupplierId && o.WarehouseId == query.WarehouseId
                                 && (o.Status == PoStatus.Approved || o.Status == PoStatus.Exported || o.Status == PoStatus.PartiallyReceived)
                                 && l.ReceivedQty < l.Quantity
                           orderby o.ExpectedArrivalDate, o.Id, l.Id
                           select new ReceivableOrderLine(
                               l.Id, o.Id, o.Number, l.PartId, p == null ? string.Empty : p.OemPartNumber, p == null ? string.Empty : p.Description,
                               l.Quantity, l.ReceivedQty, l.Quantity - l.ReceivedQty, o.ExpectedArrivalDate))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return lines;
    }

    /// <summary>The order lines a receipt names, as the rules need them; unknown ids are simply missing.</summary>
    public async Task<IReadOnlyDictionary<long, ReceivableLine>> ReceivableAsync(IReadOnlyCollection<long> lineIds, CancellationToken cancellationToken) =>
        await (from l in db.Set<PurchaseOrderLine>().AsNoTracking().Where(l => lineIds.Contains(l.Id))
               join o in db.Set<PurchaseOrder>() on l.PurchaseOrderId equals o.Id
               join p in db.Set<PartSnapshot>() on l.PartId equals p.PartId into parts
               from p in parts.DefaultIfEmpty()
               select new ReceivableLine(
                   l.Id, o.Id, o.Number, o.SupplierId, o.WarehouseId, o.Status, l.PartId,
                   p == null ? l.PartId.ToString(System.Globalization.CultureInfo.InvariantCulture) : p.OemPartNumber, l.Quantity, l.ReceivedQty, l.UnitPrice))
            .ToDictionaryAsync(l => l.PurchaseOrderLineId, cancellationToken).ConfigureAwait(false);

    public async Task<GoodsReceiptDetails?> ReadAsync(long id, CancellationToken cancellationToken)
    {
        var summary = await Summaries(db.Set<GoodsReceipt>().AsNoTracking().Where(r => r.Id == id)).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (summary is null)
        {
            return null;
        }

        var lines = await (from l in db.Set<GoodsReceiptLine>().AsNoTracking().Where(l => l.GoodsReceiptId == id).OrderBy(l => l.Id)
                           join o in db.Set<PurchaseOrder>() on l.PurchaseOrderId equals o.Id
                           join p in db.Set<PartSnapshot>() on l.PartId equals p.PartId into parts
                           from p in parts.DefaultIfEmpty()
                           select new GoodsReceiptLineResponse(
                               l.Id, l.PurchaseOrderLineId, o.Number, l.PartId,
                               p == null ? l.PartId.ToString(System.Globalization.CultureInfo.InvariantCulture) : p.OemPartNumber, l.Quantity, l.UnitCost))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new GoodsReceiptDetails(summary, lines);
    }

    private IQueryable<GoodsReceiptSummary> Summaries(IQueryable<GoodsReceipt> receipts) =>
        from r in receipts
        join s in db.Set<Supplier>() on r.SupplierId equals s.Id
        join w in db.Set<WarehouseSnapshot>() on r.WarehouseId equals w.WarehouseId into hubs
        from w in hubs.DefaultIfEmpty()
        select new GoodsReceiptSummary(
            r.Id, r.Number, r.SupplierId, s.Code, r.WarehouseId, w == null ? string.Empty : w.Code, r.DeliveryNote, r.ReceivedAt, r.Lines.Count);
}
