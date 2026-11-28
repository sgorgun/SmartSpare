using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.Infrastructure.Csv;
using SmartSpare.Infrastructure.MasterData;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Procurement.Domain.Suppliers;
using SmartSpare.Modules.Procurement.Features.Csv;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;

namespace SmartSpare.Modules.Procurement.Features.SupplierPrices;

/// <summary>
/// The CSV of supplier prices (PR 7k3b, ADR 0030 decision 1): the whole append-only history, one row per price, by
/// supplier code, brand and OEM number and first day. An import only adds prices: a row equal to a stored price is
/// unchanged, a different price on a day that already has one is an error (prices are never changed; a correction is a
/// new price from today), and a new price never starts in the past. The part supplier must exist and be active.
/// </summary>
internal sealed class SupplierPriceCsv(ProcurementDbContext db, ICurrentUser user, TimeProvider clock) : IProcurementCsv
{
    public const string ValidFrom = "valid_from";
    public const string UnitPrice = "unit_price";
    public const string CurrencyCode = "currency_code";

    public IReadOnlyList<string> Columns { get; } = [ProcurementCsv.SupplierCode, ProcurementCsv.BrandCode, ProcurementCsv.OemPartNumber, ValidFrom, UnitPrice];

    public IReadOnlyList<string> Optional { get; } = [CurrencyCode];

    private IReadOnlyList<string> AllColumns => [.. Columns, .. Optional];

    public string Template() => CsvFile.Write(AllColumns, [["CLAAS-PL", "CLAAS", "0011-2233", "2027-01-01", "19.10", "EUR"]]);

    public async Task<string> ExportAsync(CancellationToken cancellationToken)
    {
        var rows = await (from price in db.Set<SupplierPrice>().AsNoTracking()
                          join sp in db.Set<SupplierPart>() on price.SupplierPartId equals sp.Id
                          join s in db.Set<Supplier>() on sp.SupplierId equals s.Id
                          join p in db.Set<PartSnapshot>() on sp.PartId equals p.PartId
                          select new { s.Code, p.BrandCode, p.OemPartNumber, price.ValidFrom, price.UnitPrice, price.CurrencyCode })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return CsvFile.Write(AllColumns, rows
            .OrderBy(r => r.Code, StringComparer.Ordinal).ThenBy(r => r.BrandCode, StringComparer.Ordinal).ThenBy(r => r.OemPartNumber, StringComparer.Ordinal)
            .ThenBy(r => r.ValidFrom)
            .Select(r => (IReadOnlyList<string?>)
            [
                r.Code, r.BrandCode, r.OemPartNumber, r.ValidFrom.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                r.UnitPrice.ToString("0.00", CultureInfo.InvariantCulture), r.CurrencyCode,
            ]));
    }

    public async Task<CatalogImportResult> UpsertAsync(CsvFile.Parsed file, CancellationToken cancellationToken)
    {
        var suppliers = await ProcurementCsv.SuppliersAsync(db, cancellationToken).ConfigureAwait(false);
        var parts = await ProcurementCsv.PartsAsync(db, cancellationToken).ConfigureAwait(false);
        var offers = (await db.Set<SupplierPart>().AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false)).ToDictionary(sp => (sp.SupplierId, sp.PartId));
        var prices = (await db.Set<SupplierPrice>().AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToDictionary(p => (p.SupplierPartId, p.ValidFrom));
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var seen = new Dictionary<(long, DateOnly), int>();
        var errors = new List<CatalogImportError>();
        int created = 0, unchanged = 0;

        foreach (var (line, values) in file.Rows)
        {
            var row = new CsvRow(line, file.Columns, values);
            var supplier = ProcurementCsv.Supplier(row, suppliers);
            var part = ProcurementCsv.Part(row, parts);
            var validFrom = default(DateOnly);
            if (row.Text(ValidFrom) is not { } date || !DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out validFrom))
            {
                row.Error(ValidFrom, "INVALID", "Use the date format YYYY-MM-DD.");
            }

            var unitPrice = row.Number(UnitPrice);
            if (row.Errors.Count > 0 || supplier is null || part is null || unitPrice is null)
            {
                if (unitPrice is null && row.Errors.All(e => e.Column != UnitPrice))
                {
                    row.Error(UnitPrice, "REQUIRED", "Give the unit price.");
                }

                errors.AddRange(row.Errors);
                continue;
            }

            if (!offers.TryGetValue((supplier.Id, part.PartId), out var offer))
            {
                errors.Add(new CatalogImportError(line, ProcurementCsv.OemPartNumber, "UNKNOWN_REF", $"The supplier {supplier.Code} does not offer this part; add the part supplier first."));
                continue;
            }

            if (offer.IsArchived)
            {
                errors.Add(new CatalogImportError(line, ProcurementCsv.OemPartNumber, "ARCHIVED", "This part supplier is archived and gets no new price."));
                continue;
            }

            if (seen.TryGetValue((offer.Id, validFrom), out var first))
            {
                errors.Add(new CatalogImportError(line, ValidFrom, "DUPLICATE", $"A price of this part supplier from this day is already on line {first}."));
                continue;
            }

            seen[(offer.Id, validFrom)] = line;
            var currencyText = file.Columns.Contains(CurrencyCode) ? row.Text(CurrencyCode) : null;
            if (prices.TryGetValue((offer.Id, validFrom), out var stored))
            {
                var currency = (currencyText ?? supplier.CurrencyCode).ToUpperInvariant();
                if (stored.UnitPrice == unitPrice && string.Equals(stored.CurrencyCode, currency, StringComparison.Ordinal))
                {
                    unchanged++;
                }
                else
                {
                    errors.Add(new CatalogImportError(line, UnitPrice, "RULE",
                        "A price from this day is stored and is never changed; correct it with a new price from today (the wrong one stays in history)."));
                }

                continue;
            }

            var price = NewPrice.Create(validFrom, today, unitPrice.Value, currencyText, supplier.CurrencyCode);
            if (price.IsFailure)
            {
                var past = price.Error == NewPrice.StartsInThePast;
                var column = price.Error == NewPrice.InvalidCurrency ? CurrencyCode : UnitPrice;
                errors.Add(new CatalogImportError(line, past ? ValidFrom : column, past ? "RULE" : "INVALID", price.Error.Description));
                continue;
            }

            db.Add(new SupplierPrice
            {
                SupplierPartId = offer.Id,
                ValidFrom = price.Value.ValidFrom,
                UnitPrice = price.Value.UnitPrice,
                CurrencyCode = price.Value.CurrencyCode,
                CreatedBy = user.UserId,
            });
            created++;
        }

        return await ProcurementCsv.FinishAsync(db, file, errors, (created, 0, unchanged), null, cancellationToken).ConfigureAwait(false);
    }
}
