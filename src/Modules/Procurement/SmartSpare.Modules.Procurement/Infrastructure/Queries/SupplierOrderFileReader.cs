using Microsoft.EntityFrameworkCore;
using SmartSpare.Infrastructure.Csv;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Modules.Procurement.Domain.PurchaseOrders;
using SmartSpare.Modules.Procurement.Domain.Suppliers;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Procurement.Infrastructure.Queries;

/// <summary>The supplier's file of a purchase order: its name and its CSV text.</summary>
internal sealed record SupplierOrderFileDocument(string FileName, string Content);

internal sealed record GetSupplierOrderFileQuery(long Id) : IQuery<SupplierOrderFileDocument>;

/// <summary>
/// The supplier's file of an exported purchase order (#304): loads the order, the supplier's code, Procurement's part copy
/// and the supplier's own part numbers, and lets <see cref="SupplierOrderFile"/> decide whether there is a file and what
/// it holds. Data access only; the rule is in Domain.
/// </summary>
internal sealed class SupplierOrderFileReader(ProcurementDbContext db) : IQueryHandler<GetSupplierOrderFileQuery, SupplierOrderFileDocument>
{
    public async Task<Result<SupplierOrderFileDocument>> Handle(GetSupplierOrderFileQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var order = await db.Set<PurchaseOrder>().AsNoTracking().Include(o => o.Lines)
            .SingleOrDefaultAsync(o => o.Id == query.Id, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return OrderErrors.NotFound;
        }

        var partIds = order.Lines.Select(l => l.PartId).ToList();
        var supplierCode = await db.Set<Supplier>().AsNoTracking().Where(s => s.Id == order.SupplierId).Select(s => s.Code)
            .SingleAsync(cancellationToken).ConfigureAwait(false);
        var parts = await db.Set<PartSnapshot>().AsNoTracking().Where(p => partIds.Contains(p.PartId))
            .ToDictionaryAsync(p => p.PartId, cancellationToken).ConfigureAwait(false);
        var numbers = await db.Set<SupplierPart>().AsNoTracking().Where(sp => sp.SupplierId == order.SupplierId && partIds.Contains(sp.PartId))
            .ToDictionaryAsync(sp => sp.PartId, sp => sp.SupplierPartNumber, cancellationToken).ConfigureAwait(false);

        var file = new SupplierOrderFile.Order(order.Number, supplierCode, order.Status, order.CurrencyCode, order.ExpectedArrivalDate,
        [
            .. order.Lines.OrderBy(l => l.Id).Select(l => new SupplierOrderFile.Line(
                numbers.GetValueOrDefault(l.PartId),
                parts.TryGetValue(l.PartId, out var part) ? part.OemPartNumber : l.PartId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                part?.Description ?? string.Empty,
                l.Quantity, l.UnitPrice, l.LineAmount ?? l.Quantity * l.UnitPrice)),
        ]);
        var rows = SupplierOrderFile.Rows(file);
        return rows.IsFailure
            ? rows.Error
            : new SupplierOrderFileDocument(SupplierOrderFile.FileName(order.Number), CsvFile.Write(SupplierOrderFile.Columns, rows.Value));
    }
}
