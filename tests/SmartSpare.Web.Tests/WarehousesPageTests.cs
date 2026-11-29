using Bunit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using SmartSpare.ApiContracts;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Inventory;
using SmartSpare.Web.Client.Features.Inventory;
using SmartSpare.Web.Client.Features.MasterData;
using SmartSpare.Web.Client.Http;

namespace SmartSpare.Web.Tests;

/// <summary>The warehouses page and its routes panel (STAGE_7_PLAN 3.1, PR 7j2c) on the shared catalogue components.</summary>
public sealed class WarehousesPageTests : ClientTestContext
{
    private readonly FakeWarehouseCatalog _catalog = new();
    private readonly FakeRouteClient _routes = new();

    public WarehousesPageTests()
    {
        Services.AddScoped<CatalogClient>(_ => _catalog);
        Services.AddScoped<InventoryClient>(_ => _routes);
        Services.AddLogging();
        Services.AddPermissionAuthorization();
        Services.AddTransient<IAuthorizationService, DefaultAuthorizationService>();
        UseWebAssemblyRenderer();
        Render<MudPopoverProvider>();
    }

    [Fact]
    public void The_list_marks_the_central_hub_and_a_planner_creates_a_warehouse_with_the_shared_validator()
    {
        var page = Render<WarehousesPage>(p => p.AddCascadingValue(State(User("planner", AppRoles.InventoryPlanner))));
        page.WaitForAssertion(() => page.Find("[data-testid=catalog-grid]").TextContent.ShouldContain("Klaipėda Regional Depot"));
        page.FindAll("[data-testid=warehouse-central]").ShouldHaveSingleItem();
        _catalog.Routes.ShouldAllBe(r => r == "api/v1/inventory/warehouses");

        page.Find("[data-testid=catalog-new]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=catalog-editor]"));   // the click's render may finish after Click() returns
        page.Find("input[data-testid=warehouse-code], [data-testid=warehouse-code] input").Change("tst");
        page.Find("input[data-testid=warehouse-name], [data-testid=warehouse-name] input").Change("Test Depot");
        page.Find("input[data-testid=warehouse-city], [data-testid=warehouse-city] input").Change("Testville");
        page.Find("input[data-testid=warehouse-latitude], [data-testid=warehouse-latitude] input").Change("55.1");
        page.Find("[data-testid=catalog-save]").Click();
        page.WaitForAssertion(() => page.Find("[data-testid=catalog-editor-error]").TextContent.ShouldContain("both coordinates or none"));
        _catalog.Creates.ShouldBeEmpty();

        page.Find("input[data-testid=warehouse-longitude], [data-testid=warehouse-longitude] input").Change("23.9");
        page.Find("[data-testid=catalog-save]").Click();
        page.WaitForAssertion(() => _catalog.Creates.ShouldHaveSingleItem().Code.ShouldBe("tst"));
    }

    [Fact]
    public void A_keeper_reads_warehouses_but_gets_no_editing()
    {
        var page = Render<WarehousesPage>(p => p.AddCascadingValue(State(User("keeper", AppRoles.WarehouseKeeper))));

        page.WaitForAssertion(() => page.Find("[data-testid=catalog-grid]").TextContent.ShouldContain("VLN"));
        page.FindAll("[data-testid=catalog-new]").ShouldBeEmpty();
    }

    [Fact]
    public void A_route_in_use_offers_no_change_or_archiving_and_a_new_route_goes_to_a_warehouse_without_one()
    {
        var panel = Render<WarehouseRoutesPanel>(p => p
            .Add(x => x.WarehouseId, (short)1)
            .Add(x => x.WarehouseCode, "VLN")
            .Add(x => x.Warehouses, FakeWarehouseCatalog.All)
            .Add(x => x.MayEdit, true));

        panel.WaitForAssertion(() => panel.FindAll("[data-testid=route-row]").Count.ShouldBe(2));
        var edits = panel.FindAll("[data-testid=route-edit]");
        edits[0].HasAttribute("disabled").ShouldBeTrue("VLN → KLP has an open transfer");
        edits[1].HasAttribute("disabled").ShouldBeFalse();
        panel.FindAll("[data-testid=route-archive]")[0].HasAttribute("disabled").ShouldBeTrue();

        panel.Find("[data-testid=route-new]").Click();
        panel.WaitForElement("[data-testid=route-to]").ShouldNotBeNull();
        panel.Find("input[data-testid=route-distance], [data-testid=route-distance] input").Change("90");
        panel.Find("input[data-testid=route-transit], [data-testid=route-transit] input").Change("2");
        panel.Find("input[data-testid=route-cost], [data-testid=route-cost] input").Change("40");
        panel.Find("[data-testid=route-save]").Click();
        panel.WaitForAssertion(() => panel.Find("[data-testid=routes-error]").TextContent.ShouldContain("Choose the warehouse the route goes to"));
        _routes.Created.ShouldBeEmpty();
    }
}

/// <summary>A <see cref="CatalogClient"/> with three warehouses.</summary>
public sealed class FakeWarehouseCatalog() : CatalogClient(new HttpClient())
{
    public static readonly IReadOnlyList<WarehouseDto> All =
    [
        new(3, "KLP", "Klaipėda Regional Depot", "Klaipėda", null, false, 55.70329m, 21.14427m, false, "1"),
        new(2, "KNS", "Kaunas Regional Depot", "Kaunas", null, false, null, null, false, "1"),
        new(1, "VLN", "Vilnius Central Hub", "Vilnius", null, true, null, null, false, "1"),
    ];

    public List<string> Routes { get; } = [];

    public List<WarehouseWrite> Creates { get; } = [];

    public override Task<ApiResult<PagedResponse<T>>> ListAsync<T>(
        string route, string? search, bool archived, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        Routes.Add(route);
        object items = new PagedResponse<WarehouseDto>(All, page, pageSize, All.Count);
        return Task.FromResult(ApiResult.Success((PagedResponse<T>)items));
    }

    public override Task<ApiResult<T>> CreateAsync<TWrite, T>(string route, TWrite body, CancellationToken cancellationToken = default)
    {
        var write = (WarehouseWrite)(object)body!;
        Creates.Add(write);
        return Task.FromResult(ApiResult.Success((T)(object)new WarehouseDto(9, write.Code.ToUpperInvariant(), write.Name, write.City, write.Address,
            write.IsCentralHub, write.Latitude, write.Longitude, false, "1")));
    }
}

/// <summary>An <see cref="InventoryClient"/> with two routes of VLN, the first with an open transfer.</summary>
public sealed class FakeRouteClient() : InventoryClient(new HttpClient())
{
    public List<WarehouseRouteCreate> Created { get; } = [];

    public override Task<ApiResult<IReadOnlyList<WarehouseRouteDto>>> ListWarehouseRoutesAsync(short warehouseId, CancellationToken cancellationToken = default) =>
        Task.FromResult(ApiResult.Success<IReadOnlyList<WarehouseRouteDto>>(
        [
            new(1, "VLN", 3, "KLP", 311m, 5.5m, 145m, false, 1, "1"),
            new(2, "KNS", 1, "VLN", 103m, 2m, 60m, false, 0, "1"),
        ]));

    public override Task<ApiResult<IReadOnlyList<WarehouseDto>>> ListWarehousesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(ApiResult.Success(FakeWarehouseCatalog.All));

    public override Task<ApiResult<WarehouseRouteDto>> CreateWarehouseRouteAsync(WarehouseRouteCreate request, CancellationToken cancellationToken = default)
    {
        Created.Add(request);
        return Task.FromResult(ApiResult.Success(new WarehouseRouteDto(request.FromWarehouseId, "VLN", request.ToWarehouseId, "KNS",
            request.DistanceKm, request.TransitHours, request.TransportCostEur, false, 0, "1")));
    }
}
