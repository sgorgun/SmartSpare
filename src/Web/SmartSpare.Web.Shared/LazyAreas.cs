namespace SmartSpare.Web.Client;

/// <summary>An area of the web client in its own assembly, loaded the first time a route under <see cref="RoutePrefix"/> opens.</summary>
/// <param name="RoutePrefix">The first path segments of the area's routes, without a leading slash (<c>inventory</c>, <c>reporting/audit</c>).</param>
/// <param name="AssemblyName">The area's assembly, marked <c>BlazorWebAssemblyLazyLoad</c> in the client.</param>
public sealed record LazyArea(string RoutePrefix, string AssemblyName)
{
    /// <summary>The published file the browser downloads (Webcil, ADR 0037).</summary>
    public string FileName => AssemblyName + ".wasm";
}

/// <summary>
/// The code split of the web client (ADR 0037): the shell (layout, menu, home, sign-in, password) and
/// <c>SmartSpare.Web.Shared</c> load at start; each area's pages load with their first route. The client's router loads
/// the area in <c>OnNavigateAsync</c>; the BFF hosts register every area for prerendering, deep links and refreshes.
/// </summary>
public static class LazyAreas
{
    private static readonly char[] QueryOrFragment = ['?', '#'];

    /// <summary>Every lazily loaded area, longest prefix first, so <c>reporting/audit</c> wins over <c>reporting</c>.</summary>
    public static IReadOnlyList<LazyArea> All { get; } =
    [
        new("reporting/audit", "SmartSpare.Web.Audit"),
        new("procurement", "SmartSpare.Web.Procurement"),
        new("forecasting", "SmartSpare.Web.Forecasting"),
        new("inventory", "SmartSpare.Web.Inventory"),
        new("reporting", "SmartSpare.Web.Reporting"),
        new("fleet", "SmartSpare.Web.Fleet"),
        new("admin", "SmartSpare.Web.Organisation"),
    ];

    /// <summary>The area of a relative path (<c>inventory/stock?tab=1</c>), or <see langword="null"/> for the shell's routes.</summary>
    public static LazyArea? For(string? path)
    {
        var route = (path ?? string.Empty).Split(QueryOrFragment)[0].Trim('/');
        return All.FirstOrDefault(area =>
            route.Equals(area.RoutePrefix, StringComparison.OrdinalIgnoreCase)
            || route.StartsWith(area.RoutePrefix + "/", StringComparison.OrdinalIgnoreCase));
    }
}
