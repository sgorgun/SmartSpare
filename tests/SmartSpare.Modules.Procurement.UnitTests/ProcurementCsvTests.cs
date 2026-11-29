using SmartSpare.ApiContracts.MasterData;
using SmartSpare.Infrastructure.Csv;
using SmartSpare.Modules.Procurement.Domain.Suppliers;
using SmartSpare.Modules.Procurement.Features.PartSuppliers;
using SmartSpare.Modules.Procurement.Features.SupplierPrices;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;

namespace SmartSpare.Modules.Procurement;

/// <summary>The row rules of the part-supplier and price CSVs (PR 7k3b), checked without a database.</summary>
public sealed class ProcurementCsvTests
{
    private const string PartHeader = "supplier_code,brand_code,oem_part_number,moq,pack_size,lead_time_days,primary";

    private const string PriceHeader = "supplier_code,brand_code,oem_part_number,valid_from,unit_price,currency_code";

    private static readonly DateOnly Today = new(2026, 12, 1);

    private readonly Dictionary<string, Supplier> _suppliers = new(StringComparer.Ordinal)
    {
        ["CLAAS-PL"] = Supplier(1, "CLAAS-PL", "EUR"),
        ["JD-PD"] = Supplier(2, "JD-PD", "PLN"),
        ["OLD-SUP"] = Supplier(3, "OLD-SUP", "EUR", archived: true),
    };

    private readonly Dictionary<(string Brand, string Oem), PartSnapshot> _parts = new()
    {
        [("CLAAS", "0011")] = new PartSnapshot { PartId = 11, BrandCode = "CLAAS", OemPartNumber = "0011", Description = "Filter", IsActive = true },
        [("CLAAS", "0022")] = new PartSnapshot { PartId = 22, BrandCode = "CLAAS", OemPartNumber = "0022", Description = "Belt", IsActive = true },
        [("CLAAS", "0099")] = new PartSnapshot { PartId = 99, BrandCode = "CLAAS", OemPartNumber = "0099", Description = "Old", IsActive = false },
    };

    [Fact]
    public void New_part_suppliers_are_created_and_a_primary_is_promoted_in_the_second_save()
    {
        var check = PartSupplierCsv.Check(Parse(PartHeader, "CLAAS-PL,CLAAS,0011,10,5,28,true", "JD-PD,claas,0011,4,2,14,false"), _suppliers, _parts, []);

        check.Errors.ShouldBeEmpty();
        check.Created.Count.ShouldBe(2);
        check.Promoted.ShouldHaveSingleItem().SupplierId.ShouldBe(1);
        check.Created.ShouldAllBe(sp => !sp.IsPrimary, "promotion waits for the second save");
        check.TouchedParts.ShouldBe([11L], "Forecasting hears of every part the import touched");
    }

    [Fact]
    public void An_existing_primary_is_demoted_when_another_supplier_of_the_part_is_promoted()
    {
        var current = Offer(7, 1, 11, primary: true);
        var other = Offer(8, 2, 11, primary: false);

        var check = PartSupplierCsv.Check(Parse(PartHeader, "JD-PD,CLAAS,0011,4,2,21,true"), _suppliers, _parts, [current, other]);

        (check.Updated, check.Errors.Count).ShouldBe((1, 0));
        current.IsPrimary.ShouldBeFalse();
        check.Promoted.ShouldHaveSingleItem().ShouldBeSameAs(other);
        other.LeadTimeDays.ShouldBe((short)21);
    }

    [Fact]
    public void A_row_equal_to_the_stored_part_supplier_is_unchanged_and_false_demotes()
    {
        var primary = Offer(7, 1, 11, primary: true);

        var same = PartSupplierCsv.Check(Parse(PartHeader, "CLAAS-PL,CLAAS,0011,10,5,28,true"), _suppliers, _parts, [primary]);
        (same.Unchanged, same.Promoted.Count).ShouldBe((1, 0));

        var demoted = PartSupplierCsv.Check(Parse(PartHeader, "CLAAS-PL,CLAAS,0011,10,5,28,false"), _suppliers, _parts, [primary]);
        demoted.Updated.ShouldBe(1);
        primary.IsPrimary.ShouldBeFalse();
    }

    [Theory]
    [InlineData("NOPE,CLAAS,0011,10,5,28,false", "supplier_code", "UNKNOWN_REF")]
    [InlineData("OLD-SUP,CLAAS,0011,10,5,28,false", "supplier_code", "ARCHIVED")]
    [InlineData(",CLAAS,0011,10,5,28,false", "supplier_code", "REQUIRED")]
    [InlineData("CLAAS-PL,CLAAS,9999,10,5,28,false", "oem_part_number", "UNKNOWN_REF")]
    [InlineData("CLAAS-PL,CLAAS,0099,10,5,28,false", "oem_part_number", "ARCHIVED")]
    [InlineData("CLAAS-PL,,0011,10,5,28,false", "brand_code", "REQUIRED")]
    [InlineData("CLAAS-PL,CLAAS,0011,12,5,28,false", "moq", "INVALID")]
    [InlineData("CLAAS-PL,CLAAS,0011,10,5,400,false", "lead_time_days", "INVALID")]
    [InlineData("CLAAS-PL,CLAAS,0011,ten,5,28,false", "moq", "INVALID")]
    [InlineData("CLAAS-PL,CLAAS,0011,10,5,28,maybe", "primary", "INVALID")]
    public void A_wrong_part_supplier_row_names_its_column_and_rule(string row, string column, string code)
    {
        var error = PartSupplierCsv.Check(Parse(PartHeader, row), _suppliers, _parts, []).Errors.ShouldHaveSingleItem();

        (error.Line, error.Column, error.Code).ShouldBe((2, column, code));
    }

    [Fact]
    public void Duplicates_two_primaries_and_archived_part_suppliers_are_row_errors()
    {
        var archived = Offer(9, 2, 22, primary: false);
        archived.Archive(DateTimeOffset.UnixEpoch, null);

        var check = PartSupplierCsv.Check(
            Parse(PartHeader, "CLAAS-PL,CLAAS,0011,10,5,28,true", "CLAAS-PL,CLAAS,0011,10,5,28,true", "JD-PD,CLAAS,0011,4,2,14,true", "JD-PD,CLAAS,0022,4,2,14,false"),
            _suppliers, _parts, [archived]);

        check.Errors.Select(e => (e.Line, e.Code)).ShouldBe([(3, "DUPLICATE"), (4, "DUPLICATE"), (5, "ARCHIVED")]);
    }

    [Fact]
    public void An_existing_part_supplier_with_invalid_new_conditions_is_an_error()
    {
        var current = Offer(7, 1, 11, primary: false);

        PartSupplierCsv.Check(Parse(PartHeader, "CLAAS-PL,CLAAS,0011,10,5,0,false"), _suppliers, _parts, [current])
            .Errors.ShouldHaveSingleItem().Column.ShouldBe("lead_time_days");
        current.LeadTimeDays.ShouldBe((short)28);
    }

    [Fact]
    public void New_prices_are_added_in_the_given_or_the_supplier_currency()
    {
        var offers = new[] { Offer(7, 1, 11, false), Offer(8, 2, 11, false) };
        var check = SupplierPriceCsv.Check(
            Parse(PriceHeader, "CLAAS-PL,CLAAS,0011,2026-12-01,18.40,", "JD-PD,CLAAS,0011,2027-01-01,19.10,eur"),
            _suppliers, _parts, offers, [], Today, Guid.Empty);

        check.Errors.ShouldBeEmpty();
        check.Created.Select(p => (p.SupplierPartId, p.UnitPrice, p.CurrencyCode)).ShouldBe([(7L, 18.40m, "EUR"), (8L, 19.10m, "EUR")]);
        check.Created.ShouldAllBe(p => p.CreatedBy == Guid.Empty);
    }

    [Fact]
    public void A_stored_price_is_unchanged_when_equal_and_never_changed_when_different()
    {
        var stored = new SupplierPrice { Id = 1, SupplierPartId = 7, ValidFrom = Today, UnitPrice = 18.40m, CurrencyCode = "EUR" };
        var offers = new[] { Offer(7, 1, 11, false) };

        SupplierPriceCsv.Check(Parse(PriceHeader, "CLAAS-PL,CLAAS,0011,2026-12-01,18.40,EUR"), _suppliers, _parts, offers, [stored], Today, null).Unchanged.ShouldBe(1);
        var changed = SupplierPriceCsv.Check(Parse(PriceHeader, "CLAAS-PL,CLAAS,0011,2026-12-01,19.00,EUR"), _suppliers, _parts, offers, [stored], Today, null);
        (changed.Errors.ShouldHaveSingleItem().Code, changed.Created.Count).ShouldBe(("RULE", 0));
    }

    [Theory]
    [InlineData("CLAAS-PL,CLAAS,0011,2026-11-30,18.40,", "valid_from", "RULE")]
    [InlineData("CLAAS-PL,CLAAS,0011,01.12.2026,18.40,", "valid_from", "INVALID")]
    [InlineData("CLAAS-PL,CLAAS,0011,2026-12-01,,", "unit_price", "REQUIRED")]
    [InlineData("CLAAS-PL,CLAAS,0011,2026-12-01,0,", "unit_price", "INVALID")]
    [InlineData("CLAAS-PL,CLAAS,0011,2026-12-01,1,EURO", "currency_code", "INVALID")]
    [InlineData("CLAAS-PL,CLAAS,0022,2026-12-01,1,", "oem_part_number", "UNKNOWN_REF")]
    [InlineData("JD-PD,CLAAS,0022,2026-12-01,1,", "oem_part_number", "ARCHIVED")]
    public void A_wrong_price_row_names_its_column_and_rule(string row, string column, string code)
    {
        var archived = Offer(8, 2, 22, false);
        archived.Archive(DateTimeOffset.UnixEpoch, null);

        var error = SupplierPriceCsv.Check(Parse(PriceHeader, row), _suppliers, _parts, [Offer(7, 1, 11, false), archived], [], Today, null).Errors.ShouldHaveSingleItem();

        (error.Column, error.Code).ShouldBe((column, code));
    }

    [Fact]
    public void Two_prices_from_one_day_in_the_file_are_a_duplicate() =>
        SupplierPriceCsv.Check(Parse(PriceHeader, "CLAAS-PL,CLAAS,0011,2026-12-01,1,", "CLAAS-PL,CLAAS,0011,2026-12-01,2,"),
                _suppliers, _parts, [Offer(7, 1, 11, false)], [], Today, null)
            .Errors.ShouldHaveSingleItem().Code.ShouldBe("DUPLICATE");

    private static CsvFile.Parsed Parse(string header, params string[] rows)
    {
        var columns = header.Split(',');
        var optional = columns.Where(c => c is "currency_code" or "supplier_part_number").ToArray();
        return CsvFile.Parse(string.Join('\n', [header, .. rows]) + "\n", [.. columns.Except(optional)], CatalogLimits.MaxCsvRows, "MasterData.Csv", optional).Value;
    }

    private static Supplier Supplier(int id, string code, string currency, bool archived = false)
    {
        var supplier = Domain.Suppliers.Supplier.Create(code, code + " name", new SupplierTerms("DE", null, 20, currency)).Value;
        var type = typeof(Supplier);
        while (type!.GetProperty("Id", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.DeclaredOnly) is null)
        {
            type = type.BaseType;
        }

        type.GetProperty("Id")!.SetValue(supplier, id);
        if (archived)
        {
            supplier.Archive(DateTimeOffset.UnixEpoch, null);
        }

        return supplier;
    }

    private static SupplierPart Offer(long id, int supplierId, long partId, bool primary)
    {
        var offer = SupplierPart.Create(supplierId, partId, new SupplyTerms(null, 10, 5, 28)).Value;
        typeof(SupplierPart).GetProperty(nameof(SupplierPart.Id))!.SetValue(offer, id);
        if (primary)
        {
            offer.MakePrimary();
        }

        return offer;
    }
}
