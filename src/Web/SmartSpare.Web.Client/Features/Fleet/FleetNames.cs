using System.Globalization;
using SmartSpare.ApiContracts.Inventory;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.Web.Client.Features.MasterData;
using SmartSpare.Web.Client.Http;

namespace SmartSpare.Web.Client.Features.Fleet;

/// <summary>
/// Names of the other modules' records that Fleet's catalogues refer to by id (brands, hubs), read once per page from
/// their catalogues, archived ones included so that an old reference still shows its name (PR 7l3a).
/// </summary>
internal static class FleetNames
{
    private const string BrandsRoute = "api/v1/inventory/brands";
    private const string WarehousesRoute = "api/v1/inventory/warehouses";

    public static async Task<Dictionary<short, BrandDto>> BrandsAsync(CatalogClient catalog, CancellationToken cancellationToken = default) =>
        (await AllAsync<BrandDto>(catalog, BrandsRoute, cancellationToken).ConfigureAwait(false)).ToDictionary(b => b.Id);

    public static async Task<Dictionary<short, WarehouseDto>> WarehousesAsync(CatalogClient catalog, CancellationToken cancellationToken = default) =>
        (await AllAsync<WarehouseDto>(catalog, WarehousesRoute, cancellationToken).ConfigureAwait(false)).ToDictionary(w => w.Id);

    /// <summary>What a reference shows when its record could not be read.</summary>
    public static string Unknown(long id) => string.Create(CultureInfo.InvariantCulture, $"#{id}");

    /// <summary>A stale If-Match version: someone changed the record since it was read.</summary>
    public static bool IsStale(ProblemInfo problem) => problem.Status == 409 && problem.Code == "Database.ConcurrencyConflict";

    private static async Task<IReadOnlyList<T>> AllAsync<T>(CatalogClient catalog, string route, CancellationToken cancellationToken)
    {
        var active = await catalog.ListAsync<T>(route, null, false, 1, CatalogLimits.MaxPageSize, cancellationToken).ConfigureAwait(false);
        var archived = await catalog.ListAsync<T>(route, null, true, 1, CatalogLimits.MaxPageSize, cancellationToken).ConfigureAwait(false);
        return [.. (active.IsSuccess ? active.Value!.Items : []), .. (archived.IsSuccess ? archived.Value!.Items : [])];
    }
}
