namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence;

// Persistence model: plain classes that mirror the tables of V016 (generated from the catalogue).
// Purchase orders are domain aggregates since PR 7o1b (Domain/PurchaseOrders); the price history row stays here.

/// <summary>
/// Row of <c>procurement.supplier_price</c>: one price of an append-only history (ADR 0030). The price at a date is the row
/// with the latest <see cref="ValidFrom"/> on or before it; rows are never updated.
/// </summary>
internal sealed class SupplierPrice
{
    public long Id { get; set; }

    public long SupplierPartId { get; set; }

    public DateOnly ValidFrom { get; set; }

    public decimal UnitPrice { get; set; }

    public string CurrencyCode { get; set; } = null!;

    public DateTimeOffset CreatedAt { get; set; }

    public Guid? CreatedBy { get; set; }
}
