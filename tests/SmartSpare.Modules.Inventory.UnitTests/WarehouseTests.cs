using SmartSpare.Modules.Inventory.Contracts;
using SmartSpare.Modules.Inventory.Domain.Catalog;
using SmartSpare.Modules.Inventory.Infrastructure.Queries;

namespace SmartSpare.Modules.Inventory.UnitTests;

/// <summary>The warehouse as a master record and its transport routes (STAGE_7_PLAN 3.1, PR 7j2).</summary>
public sealed class WarehouseTests
{
    private static readonly WarehouseDetails Klaipeda = new(" Klaipėda ", "  ", false, 55.70329m, 21.14427m);

    [Fact]
    public void A_warehouse_is_created_with_a_normalised_code_and_trimmed_details()
    {
        var warehouse = Warehouse.Create(" klp ", "Klaipėda Regional Depot", Klaipeda).Value;

        (warehouse.Code, warehouse.Name, warehouse.City, warehouse.Address, warehouse.Latitude, warehouse.IsArchived)
            .ShouldBe(("KLP", "Klaipėda Regional Depot", "Klaipėda", (string?)null, (decimal?)55.70329m, false));
    }

    [Theory]
    [InlineData("KL")]
    [InlineData("KLAIPEDAHUB1")]
    [InlineData("K1P")]
    public void A_code_has_3_to_10_capital_letters(string code) =>
        Warehouse.Create(code, "Name", Klaipeda).Error.Code.ShouldBe("Inventory.InvalidWarehouseCode");

    [Theory]
    [InlineData(55.1, null)]
    [InlineData(null, 21.1)]
    [InlineData(91.0, 21.1)]
    [InlineData(55.1, -181.0)]
    [InlineData(55.123456, 21.1)]
    public void Coordinates_come_as_a_valid_pair_or_not_at_all(double? latitude, double? longitude) =>
        Warehouse.Create("KLP", "Name", Klaipeda with { Latitude = (decimal?)latitude, Longitude = (decimal?)longitude })
            .Error.Code.ShouldBe("Inventory.InvalidWarehouseCoordinates");

    [Fact]
    public void City_and_address_have_limits()
    {
        Warehouse.Create("KLP", "Name", Klaipeda with { City = " " }).Error.Code.ShouldBe("Inventory.InvalidWarehouseCity");
        Warehouse.Create("KLP", "Name", Klaipeda with { Address = new string('a', 201) }).Error.Code.ShouldBe("Inventory.WarehouseAddressTooLong");
        Warehouse.Create("KLP", new string('n', 121), Klaipeda).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void An_update_changes_everything_but_the_code_and_says_whether_anything_changed()
    {
        var warehouse = Warehouse.Create("KLP", "Klaipėda Regional Depot", Klaipeda).Value;

        warehouse.Update("Klaipėda Regional Depot", Klaipeda).Value.ShouldBeFalse();
        warehouse.Update("Klaipėda Hub", Klaipeda with { IsCentralHub = true, Address = "Pramonės g. 1" }).Value.ShouldBeTrue();

        (warehouse.Code, warehouse.Name, warehouse.IsCentralHub, warehouse.Address).ShouldBe(("KLP", "Klaipėda Hub", true, "Pramonės g. 1"));
        warehouse.Update("Name", Klaipeda with { Longitude = null }).Error.Code.ShouldBe("Inventory.InvalidWarehouseCoordinates");
    }

    [Fact]
    public void A_route_connects_two_warehouses_with_valid_terms()
    {
        var route = WarehouseRoute.Create(1, 3, new RouteTerms(311m, 5.5m, 145m)).Value;

        (route.FromWarehouseId, route.ToWarehouseId, route.DistanceKm, route.IsArchived).ShouldBe(((short)1, (short)3, 311m, false));
        WarehouseRoute.Create(3, 3, new RouteTerms(1m, 1m, 1m)).Error.ShouldBe(WarehouseRoute.SameWarehouse);
    }

    [Theory]
    [InlineData(0, 1, 1, "Inventory.InvalidRouteDistance")]
    [InlineData(10.25, 1, 1, "Inventory.InvalidRouteDistance")]
    [InlineData(10, 241, 1, "Inventory.InvalidRouteTransit")]
    [InlineData(10, 0.15, 1, "Inventory.InvalidRouteTransit")]
    [InlineData(10, 1, -1, "Inventory.InvalidRouteCost")]
    [InlineData(10, 1, 1.005, "Inventory.InvalidRouteCost")]
    public void Route_terms_are_checked(double distance, double hours, double cost, string error) =>
        WarehouseRoute.Create(1, 3, new RouteTerms((decimal)distance, (decimal)hours, (decimal)cost)).Error.Code.ShouldBe(error);

    [Fact]
    public void A_route_changes_its_terms_and_is_archived_and_restored()
    {
        var route = WarehouseRoute.Create(1, 3, new RouteTerms(311m, 5.5m, 145m)).Value;
        var now = new DateTimeOffset(2026, 11, 28, 20, 0, 0, TimeSpan.Zero);
        var by = Guid.NewGuid();

        route.Change(new RouteTerms(311m, 5.5m, 145m)).Value.ShouldBeFalse();
        route.Change(new RouteTerms(311m, 6m, 150m)).Value.ShouldBeTrue();
        route.Change(new RouteTerms(311m, 0m, 150m)).Error.ShouldBe(WarehouseRoute.InvalidTransit);

        route.Archive(now, by);
        route.Archive(now.AddHours(1), Guid.NewGuid());
        (route.IsArchived, route.ArchivedAt, route.ArchivedBy).ShouldBe((true, (DateTimeOffset?)now, (Guid?)by));
        route.Restore();
        (route.IsArchived, route.ArchivedAt, route.ArchivedBy).ShouldBe((false, (DateTimeOffset?)null, (Guid?)null));
    }

    [Fact]
    public void A_rename_to_an_empty_name_is_refused_and_keeps_the_name()
    {
        var warehouse = Warehouse.Create("KLP", "Klaipėda hub", Klaipeda).Value;

        warehouse.Update(" ", Klaipeda).Error.Code.ShouldBe("Catalog.InvalidName");
        warehouse.Name.ShouldBe("Klaipėda hub");
    }

    [Fact]
    public void A_warehouse_snapshot_states_its_active_routes_in_destination_order()
    {
        var warehouse = Warehouse.Create("KLP", "Klaipėda hub", Klaipeda).Value;
        typeof(Warehouse).GetProperty(nameof(Warehouse.Id))!.SetValue(warehouse, (short)3);
        var archived = WarehouseRoute.Create(3, 7, new RouteTerms(50, 1, 40)).Value;
        archived.Archive(DateTimeOffset.UnixEpoch, null);
        WarehouseRoute[] routes =
        [
            WarehouseRoute.Create(3, 5, new RouteTerms(310.5m, 5.5m, 180)).Value,
            WarehouseRoute.Create(3, 1, new RouteTerms(220, 3.5m, 120)).Value,
            archived,
            WarehouseRoute.Create(4, 3, new RouteTerms(90, 1.5m, 60)).Value,
        ];

        var snapshot = WarehouseSnapshots.WithRoutes(warehouse, routes);

        (snapshot.WarehouseId, snapshot.Code).ShouldBe(((short)3, "KLP"));
        snapshot.Routes.ShouldBe([new WarehouseRouteSnapshot(1, 220, 3.5m, 120), new WarehouseRouteSnapshot(5, 310.5m, 5.5m, 180)],
            "only the warehouse's own active routes travel with it");
    }
}
