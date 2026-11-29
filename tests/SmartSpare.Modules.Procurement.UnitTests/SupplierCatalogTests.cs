using SmartSpare.Infrastructure.MasterData;
using SmartSpare.Modules.Procurement.Features.Suppliers;

namespace SmartSpare.Modules.Procurement;

/// <summary>The supplier catalogue definition (ADR 0025, 0030; coverage plan, STAGE_7_PLAN 12.3).</summary>
public sealed class SupplierCatalogTests
{
    [Fact]
    public void A_supplier_round_trips_through_its_csv_row_and_updates_only_on_a_change()
    {
        var definition = SupplierCatalog.Definition;
        var csv = definition.Csv!;
        var row = new CsvRow(2, csv.Columns, csv.ToRow!(definition.Example));

        var write = csv.FromRow!(row);

        row.Errors.ShouldBeEmpty();
        write.ShouldBe(definition.WriteExample, "an exported row imports back unchanged");
        definition.Validator.Validate(write).IsValid.ShouldBeTrue();
        var supplier = definition.Create(write).Value;
        (supplier.Code, supplier.CurrencyCode, supplier.DefaultLeadTimeDays).ShouldBe(("CLAAS-PL", "EUR", (short)28));
        definition.Update(supplier, write).Value.ShouldBeFalse();
        definition.Update(supplier, write with { DefaultLeadTimeDays = 21 }).Value.ShouldBeTrue();
        definition.Create(csv.FromRow!(new CsvRow(2, csv.Columns, csv.ExampleRow))).IsSuccess.ShouldBeTrue("the template's example row imports");
        (definition.IdOf(definition.Example), definition.VersionOf(definition.Example)).ShouldBe(("1", "7710"));
    }

    [Fact]
    public void A_row_without_a_lead_time_or_currency_reads_as_invalid_and_eur()
    {
        var csv = SupplierCatalog.Definition.Csv!;

        var write = csv.FromRow!(new CsvRow(2, csv.Columns, ["SUP", "Supplier", "DE", null, "soon", null]));

        (write.DefaultLeadTimeDays, write.CurrencyCode).ShouldBe(((short)0, "EUR"));
        SupplierCatalog.Definition.Create(write).IsFailure.ShouldBeTrue("a lead time of 0 days is refused by the domain");
    }
}
