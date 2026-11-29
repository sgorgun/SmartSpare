using SmartSpare.ApiContracts.Inventory;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.Infrastructure.MasterData;
using SmartSpare.Modules.Inventory.Features.AdjustmentReasons;
using SmartSpare.Modules.Inventory.Features.Brands;
using SmartSpare.Modules.Inventory.Features.Manufacturers;
using SmartSpare.Modules.Inventory.Features.Warehouses;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Inventory;

/// <summary>
/// The catalogue definitions of Inventory (ADR 0025; coverage plan, STAGE_7_PLAN 12.3): a record exported to CSV imports
/// back as the same record, the template's example row creates a valid record, and an update with the same values
/// changes nothing while a new name is a change.
/// </summary>
public sealed class CatalogDefinitionTests
{
    [Fact]
    public void A_brand_round_trips_through_its_csv_row() =>
        RoundTrip(BrandCatalog.Definition, w => w with { Name = "CLAAS KGaA" });

    [Fact]
    public void A_manufacturer_round_trips_through_its_csv_row() =>
        RoundTrip(ManufacturerCatalog.Definition, w => w with { Name = "MANN+HUMMEL GmbH" });

    [Fact]
    public void A_warehouse_round_trips_through_its_csv_row() =>
        RoundTrip(WarehouseCatalog.Definition, w => w with { Name = "Klaipėda Depot" });

    [Fact]
    public void An_adjustment_reason_round_trips_through_its_csv_row() =>
        RoundTrip(AdjustmentReasonCatalog.Definition, w => w with { Name = "Damaged" });

    [Fact]
    public void An_invalid_csv_value_reaches_the_domain_rule_and_fails_there()
    {
        var csv = WarehouseCatalog.Definition.Csv!;
        var write = csv.FromRow!(Row(csv.Columns, ["KLP", "Depot", "Town", "", "maybe", "91", "21"]));

        WarehouseCatalog.Definition.Create(write).IsFailure.ShouldBeTrue("a latitude of 91 is not on Earth");
    }

    /// <summary>
    /// The example record is exported and read back as exactly the definition's write example; it creates a record with that
    /// code; the same values update nothing, a new name updates; the template row creates a valid record.
    /// </summary>
    private static void RoundTrip<TRecord, TId, TDto, TWrite>(CatalogDefinition<TRecord, TId, TDto, TWrite> definition, Func<TWrite, TWrite> renamed)
        where TRecord : MasterRecord<TId>
        where TId : struct, System.Numerics.INumber<TId>
        where TWrite : ICatalogWrite
    {
        var csv = definition.Csv.ShouldNotBeNull();
        var row = Row(csv.Columns, csv.ToRow!(definition.Example));
        var write = csv.FromRow!(row);
        row.Errors.ShouldBeEmpty();
        write.ShouldBe(definition.WriteExample, "an exported row imports back unchanged");
        definition.Validator.Validate(write).IsValid.ShouldBeTrue();

        var created = definition.Create(write);
        created.IsSuccess.ShouldBeTrue(created.IsFailure ? created.Error.Description : null);
        created.Value.Code.ShouldBe(definition.NormaliseCode(write.Code).Value);
        definition.IdOf(definition.Example).ShouldNotBeNullOrWhiteSpace();
        definition.VersionOf(definition.Example).ShouldNotBeNullOrWhiteSpace();

        definition.Update(created.Value, write).Value.ShouldBeFalse("the same values change nothing");
        definition.Update(created.Value, renamed(write)).Value.ShouldBeTrue();

        definition.Create(csv.FromRow!(Row(csv.Columns, csv.ExampleRow))).IsSuccess.ShouldBeTrue("the template's example row imports");
    }

    private static CsvRow Row(IReadOnlyList<string> columns, IReadOnlyList<string?> values) => new(2, columns, values);
}
