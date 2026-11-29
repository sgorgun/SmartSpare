using SmartSpare.ApiContracts.MasterData;
using SmartSpare.Infrastructure.Csv;
using SmartSpare.Modules.Inventory.Domain.Catalog;
using SmartSpare.Modules.Inventory.Features.PartAnalogues;
using SmartSpare.Modules.Inventory.Features.WarehouseRoutes;

namespace SmartSpare.Modules.Inventory;

/// <summary>
/// The row rules of the warehouse-route and part-analogue CSVs (PR 7k3c1, #63 coverage plan), checked without a
/// database: references, archived records, duplicates, open transfers and the analogue rules (ADR 0027).
/// </summary>
public sealed class CatalogCsvRuleTests
{
    private const string RouteHeader = "from_code,to_code,distance_km,transit_hours,transport_cost_eur";

    private const string AnalogueHeader = "brand_code,oem_part_number,analogue_brand_code,analogue_oem_part_number,link_type,scaling_factor";

    private static readonly DateOnly Today = new(2026, 12, 1);

    private readonly Dictionary<string, Warehouse> _warehouses = new(StringComparer.Ordinal)
    {
        ["VLN"] = Hub(1, "VLN"),
        ["KLP"] = Hub(2, "KLP"),
        ["PNV"] = Hub(3, "PNV"),
        ["OLD"] = Hub(4, "OLD", archived: true),
    };

    private readonly PartKeys _parts = Keys(
        new PartKey(1, "JD", "RE504836", false), new PartKey(2, "MANN", "W1170-12", false), new PartKey(3, "JD", "RE1", false),
        new PartKey(4, "JD", "OLD1", true));

    [Fact]
    public void A_new_route_is_created_and_an_equal_one_is_unchanged()
    {
        var existing = Route(1, 2, 311, 5.5m, 145);

        var check = WarehouseRouteCsv.Check(Parse(RouteHeader, "VLN,KLP,311,5.5,145", "vln,pnv,120,2,60"), _warehouses, [existing], new Dictionary<(short, short), int>());

        (check.Created.Count, check.Updated, check.Unchanged, check.Errors.Count).ShouldBe((1, 0, 1, 0));
        (check.Created[0].FromWarehouseId, check.Created[0].ToWarehouseId).ShouldBe(((short)1, (short)3));
    }

    [Fact]
    public void A_changed_route_is_updated_unless_open_transfers_run_on_it()
    {
        var free = Route(1, 2, 311, 5.5m, 145);
        var busy = Route(2, 1, 311, 5.5m, 145);

        var check = WarehouseRouteCsv.Check(Parse(RouteHeader, "VLN,KLP,320,6,150", "KLP,VLN,320,6,150"), _warehouses, [free, busy],
            new Dictionary<(short, short), int> { [(2, 1)] = 2 });

        check.Updated.ShouldBe(1);
        free.DistanceKm.ShouldBe(320);
        var error = check.Errors.ShouldHaveSingleItem();
        (error.Line, error.Code).ShouldBe((3, "IN_USE"));
        busy.DistanceKm.ShouldBe(311);
    }

    [Theory]
    [InlineData("VLN,XXX,1,1,1", "to_code", "UNKNOWN_REF")]
    [InlineData("OLD,KLP,1,1,1", "from_code", "ARCHIVED")]
    [InlineData(",KLP,1,1,1", "from_code", "REQUIRED")]
    [InlineData("VLN,VLN,1,1,1", "to_code", "INVALID")]
    [InlineData("VLN,KLP,0,1,1", "distance_km", "INVALID")]
    [InlineData("VLN,KLP,1,1,x", "transport_cost_eur", "INVALID")]
    public void A_wrong_route_row_names_its_column_and_rule(string row, string column, string code)
    {
        var error = WarehouseRouteCsv.Check(Parse(RouteHeader, row), _warehouses, [], new Dictionary<(short, short), int>()).Errors.ShouldHaveSingleItem();

        (error.Column, error.Code).ShouldBe((column, code));
    }

    [Fact]
    public void A_duplicate_route_and_an_archived_route_are_row_errors()
    {
        var archived = Route(2, 3, 100, 2, 50);
        archived.Archive(DateTimeOffset.UnixEpoch, null);

        var check = WarehouseRouteCsv.Check(Parse(RouteHeader, "VLN,KLP,1,1,1", "VLN,KLP,1,1,1", "KLP,PNV,100,2,50"), _warehouses, [archived],
            new Dictionary<(short, short), int>());

        check.Errors.Select(e => (e.Line, e.Code)).ShouldBe([(3, "DUPLICATE"), (4, "ARCHIVED")]);
    }

    [Fact]
    public void A_new_analogue_link_is_created_with_the_row_date_and_note()
    {
        var check = PartAnalogueCsv.Check(Parse(AnalogueHeader + ",valid_from,note", "JD,RE504836,MANN,W1170-12,interchangeable,1,2026-11-28,OEM and aftermarket"),
            _parts, [], Today, Guid.Empty);

        check.Errors.ShouldBeEmpty();
        var link = check.Created.ShouldHaveSingleItem();
        (link.PartId, link.AnaloguePartId, link.LinkType, link.ValidFrom, link.Note).ShouldBe((1L, 2L, AnalogueLinkType.Interchangeable, new DateOnly(2026, 11, 28), "OEM and aftermarket"));
    }

    [Fact]
    public void The_same_link_updates_its_details_and_never_its_type()
    {
        var link = PartAnalogue.Create(1, 2, AnalogueLinkType.Interchangeable, 1, Today, null, null).Value;

        var updated = PartAnalogueCsv.Check(Parse(AnalogueHeader, "JD,RE504836,MANN,W1170-12,interchangeable,2"), _parts, [link], Today, null);
        (updated.Updated, link.ScalingFactor).ShouldBe((1, 2m));

        var unchanged = PartAnalogueCsv.Check(Parse(AnalogueHeader, "MANN,W1170-12,JD,RE504836,interchangeable,2"), _parts, [link], Today, null);
        (unchanged.Unchanged, unchanged.Errors.Count).ShouldBe((1, 0), "an interchangeable link is the same in either direction");

        var retype = PartAnalogueCsv.Check(Parse(AnalogueHeader, "JD,RE504836,MANN,W1170-12,supersedes,2"), _parts, [link], Today, null);
        retype.Errors.ShouldHaveSingleItem().Code.ShouldBe("RETYPE");
    }

    [Theory]
    [InlineData("JD,NOPE,MANN,W1170-12,interchangeable,1", "oem_part_number", "UNKNOWN_REF")]
    [InlineData("JD,OLD1,MANN,W1170-12,interchangeable,1", "oem_part_number", "ARCHIVED")]
    [InlineData(",RE504836,MANN,W1170-12,interchangeable,1", "brand_code", "REQUIRED")]
    [InlineData("JD,RE504836,MANN,W1170-12,similar,1", "link_type", "INVALID")]
    [InlineData("JD,RE504836,JD,RE504836,interchangeable,1", "analogue_oem_part_number", "RULE")]
    [InlineData("JD,RE504836,MANN,W1170-12,interchangeable,0", "scaling_factor", "RULE")]
    public void A_wrong_analogue_row_names_its_column_and_rule(string row, string column, string code)
    {
        var error = PartAnalogueCsv.Check(Parse(AnalogueHeader, row), _parts, [], Today, null).Errors.ShouldHaveSingleItem();

        (error.Column, error.Code).ShouldBe((column, code));
    }

    [Fact]
    public void A_pair_twice_in_the_file_and_a_second_successor_are_row_errors()
    {
        var check = PartAnalogueCsv.Check(
            Parse(AnalogueHeader, "JD,RE504836,MANN,W1170-12,interchangeable,1", "MANN,W1170-12,JD,RE504836,interchangeable,1",
                "JD,RE1,JD,RE504836,supersedes,1", "MANN,W1170-12,JD,RE504836,supersedes,1"),
            _parts, [], Today, null);

        check.Errors.Select(e => (e.Line, e.Code)).ShouldBe([(3, "DUPLICATE"), (5, "DUPLICATE")]);
        check.Created.Count.ShouldBe(2);
    }

    [Fact]
    public void A_wrong_date_is_invalid() =>
        PartAnalogueCsv.Check(Parse(AnalogueHeader + ",valid_from", "JD,RE504836,MANN,W1170-12,interchangeable,1,28.11.2026"), _parts, [], Today, null)
            .Errors.ShouldHaveSingleItem().Column.ShouldBe("valid_from");

    private static CsvFile.Parsed Parse(string header, params string[] rows)
    {
        var columns = header.Split(',');
        var optional = columns.Where(c => c is "valid_from" or "note").ToArray();
        return CsvFile.Parse(string.Join('\n', [header, .. rows]) + "\n", [.. columns.Except(optional)], CatalogLimits.MaxCsvRows, "MasterData.Csv", optional).Value;
    }

    private static PartKeys Keys(params PartKey[] keys) => new(keys.ToDictionary(k => k.Id), keys.ToDictionary(k => (k.Brand, k.Oem)));

    private static Warehouse Hub(short id, string code, bool archived = false)
    {
        var hub = Warehouse.Create(code, code + " hub", new WarehouseDetails("Town", null, false, null, null)).Value;
        var type = typeof(Warehouse);
        while (type!.GetProperty("Id", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.DeclaredOnly) is null)
        {
            type = type.BaseType;
        }

        type.GetProperty("Id")!.SetValue(hub, id);
        if (archived)
        {
            hub.Archive(DateTimeOffset.UnixEpoch, null);
        }

        return hub;
    }

    private static WarehouseRoute Route(short from, short to, decimal km, decimal hours, decimal cost) =>
        WarehouseRoute.Create(from, to, new RouteTerms(km, hours, cost)).Value;
}
