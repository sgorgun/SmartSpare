using System.Reflection;
using Microsoft.AspNetCore.Components;
using SmartSpare.Web.Client;

namespace SmartSpare.Web.Tests;

/// <summary>
/// The code split (ADR 0037): every page of a lazily loaded area lives in the assembly its route loads, and every page of
/// the shell stays in the client, so no route can open a page whose assembly was never loaded.
/// </summary>
public sealed class LazyAreasTests
{
    public static TheoryData<string> Areas => [.. LazyAreas.All.Select(a => a.AssemblyName)];

    [Theory]
    [MemberData(nameof(Areas))]
    public void Every_page_of_an_area_is_routed_to_its_own_assembly(string assemblyName)
    {
        var routes = Routes(Assembly.Load(assemblyName)).ToList();

        routes.ShouldNotBeEmpty($"{assemblyName} holds pages");
        routes.ShouldAllBe(route => LazyAreas.For(route)!.AssemblyName == assemblyName);
    }

    [Fact]
    public void The_shells_pages_load_with_the_client()
    {
        var routes = Routes(typeof(Routes).Assembly).ToList();

        routes.ShouldBe(["/", "/account/password", "/login", "/no-access", "/not-found"], ignoreOrder: true);
        routes.ShouldAllBe(route => LazyAreas.For(route) == null);
    }

    [Fact]
    public void The_shared_library_holds_no_page() =>
        Routes(typeof(LazyAreas).Assembly).ShouldBeEmpty("the shared library loads at start and must not grow pages");

    [Theory]
    [InlineData("inventory", "SmartSpare.Web.Inventory")]
    [InlineData("/inventory/stock/2/4821?tab=history", "SmartSpare.Web.Inventory")]
    [InlineData("reporting", "SmartSpare.Web.Reporting")]
    [InlineData("reporting/audit?page=2", "SmartSpare.Web.Audit")]
    [InlineData("admin/employees", "SmartSpare.Web.Organisation")]
    [InlineData("Fleet/Machines/7", "SmartSpare.Web.Fleet")]
    [InlineData("inventoryx", null)]
    [InlineData("", null)]
    [InlineData("login?returnUrl=%2Finventory", null)]
    public void A_path_maps_to_its_area_by_whole_segments(string path, string? assemblyName) =>
        LazyAreas.For(path)?.AssemblyName.ShouldBe(assemblyName);

    [Fact]
    public void The_file_name_is_the_webcil_assembly() =>
        LazyAreas.For("fleet")!.FileName.ShouldBe("SmartSpare.Web.Fleet.wasm");

    private static IEnumerable<string> Routes(Assembly assembly) =>
        assembly.GetTypes()
            .Where(t => typeof(IComponent).IsAssignableFrom(t))
            .SelectMany(t => t.GetCustomAttributes<RouteAttribute>())
            .Select(r => r.Template)
            .Distinct(StringComparer.Ordinal);
}
