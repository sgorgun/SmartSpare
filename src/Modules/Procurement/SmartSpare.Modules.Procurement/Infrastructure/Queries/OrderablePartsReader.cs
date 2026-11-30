using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts.Procurement;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Modules.Procurement.Domain.PurchaseOrders;
using SmartSpare.Modules.Procurement.Domain.Suppliers;
using SmartSpare.Modules.Procurement.Features.PartSuppliers;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Procurement.Infrastructure.Queries;

internal sealed record ListOrderablePartsQuery(int SupplierId) : IQuery<IReadOnlyList<OrderablePart>>;

/// <summary>
/// The part picker of the order editor (PR 7r2): loads the supplier's offers, Procurement's part copy and today's prices,
/// as <c>OrderLines.ResolveAsync</c> does for a write, and lets <see cref="OrderableOffers"/> decide. Data access only; the
/// rule is in Domain.
/// </summary>
internal sealed class OrderablePartsReader(ProcurementDbContext db, TimeProvider clock)
    : IQueryHandler<ListOrderablePartsQuery, IReadOnlyList<OrderablePart>>
{
    public async Task<Result<IReadOnlyList<OrderablePart>>> Handle(ListOrderablePartsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var currency = await db.Set<Supplier>().AsNoTracking().Where(s => s.Id == query.SupplierId).Select(s => s.CurrencyCode)
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (currency is null)
        {
            return PartSupplierErrors.SupplierNotFound;
        }

        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var offers = await db.Set<SupplierPart>().AsNoTracking().Where(sp => sp.SupplierId == query.SupplierId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var partIds = offers.Select(o => o.PartId).ToList();
        var offerIds = offers.Select(o => o.Id).ToList();
        var parts = await db.Set<PartSnapshot>().AsNoTracking().Where(p => partIds.Contains(p.PartId))
            .ToDictionaryAsync(p => p.PartId, cancellationToken).ConfigureAwait(false);
        var prices = (await db.Set<SupplierPrice>().AsNoTracking().Where(p => offerIds.Contains(p.SupplierPartId) && p.ValidFrom <= today)
                .ToListAsync(cancellationToken).ConfigureAwait(false))
            .GroupBy(p => p.SupplierPartId)
            .ToDictionary(g => g.Key, g => g.MaxBy(p => p.ValidFrom)!)
            .ToDictionary(e => e.Key, e => new PriceFacts(e.Value.UnitPrice, e.Value.CurrencyCode));

        var byId = offers.ToDictionary(o => o.Id);
        var orderable = OrderableOffers.Select(
            offers.Select(o => new OfferFacts(o.Id, o.PartId, o.Moq, o.PackSize, o.IsArchived)),
            parts.ToDictionary(p => p.Key, p => new PartFacts(p.Key, p.Value.OemPartNumber, p.Value.IsActive)),
            prices,
            currency);
        return orderable
            .Select(o => (Orderable: o, Offer: byId[o.Offer.Id], Part: parts[o.Part.PartId]))
            .OrderBy(x => x.Part.BrandCode, StringComparer.Ordinal).ThenBy(x => x.Part.OemPartNumber, StringComparer.Ordinal)
            .Select(x => new OrderablePart(
                x.Part.PartId, x.Part.BrandCode, x.Part.OemPartNumber, x.Part.Description, x.Offer.SupplierPartNumber,
                x.Offer.Moq, x.Offer.PackSize, x.Orderable.UnitPrice, currency, x.Offer.LeadTimeDays, x.Offer.IsPrimary))
            .ToList();
    }
}
