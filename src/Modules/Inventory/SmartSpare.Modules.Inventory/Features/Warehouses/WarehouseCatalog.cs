using System.Globalization;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Inventory;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.Infrastructure.Csv;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.MasterData;
using SmartSpare.Modules.Inventory.Domain.Catalog;
using SmartSpare.Modules.Inventory.Infrastructure.Persistence;
using SmartSpare.Modules.Inventory.Infrastructure.Queries;

namespace SmartSpare.Modules.Inventory.Features.Warehouses;

/// <summary>
/// The warehouse catalogue under <c>/api/v1/inventory/warehouses</c> (STAGE_7_PLAN 3.1 and 12.2, PR 7j2), built by the
/// shared master-data mechanism (ADR 0025). The code is fixed for everyone (plan 14.3 item 9). Every write publishes
/// <see cref="Contracts.WarehouseCatalogChanged"/> in its transaction, so Fleet's and Identity's copies follow (ADR 0029).
/// Archiving is refused with the reasons of <c>inventory.warehouse_archive_reasons</c>, which the database trigger
/// checks too (SS501).
/// </summary>
internal static class WarehouseCatalog
{
    public static CatalogDefinition<Warehouse, short, WarehouseDto, WarehouseWrite> Definition { get; } = new()
    {
        Route = "/warehouses",
        ApiBase = "/api/v1/inventory",
        Tag = "Warehouses",
        Noun = "warehouse",
        OperationNoun = "Warehouse",
        ViewPermission = Permissions.Inventory.Warehouse.View,
        CreatePermission = Permissions.Inventory.Warehouse.Create,
        EditPermission = Permissions.Inventory.Warehouse.Edit,
        ArchivePermission = Permissions.Inventory.Warehouse.Archive,
        AuditTable = "inventory." + Infrastructure.Persistence.Configurations.WarehouseConfiguration.Table,
        Projection = w => new WarehouseDto(w.Id, w.Code, w.Name, w.City, w.Address, w.IsCentralHub, w.Latitude, w.Longitude, w.IsArchived,
            Versions.Format(EF.Property<uint>(w, "xmin"))),
        VersionOf = w => w.Version,
        IdOf = w => w.Id.ToString(CultureInfo.InvariantCulture),
        Lookup = w => new CatalogLookupItem(w.Id, w.Code, w.Name, w.City),
        NormaliseCode = Warehouse.NormaliseCode,
        CodeFixedForEveryone = true,
        Create = w => Warehouse.Create(w.Code, w.Name, Details(w)),
        Update = (warehouse, w) => warehouse.Update(w.Name, Details(w)),
        ArchiveGuard = (services, warehouse, cancellationToken) =>
            WarehouseArchiveReasons.LoadAsync(services.GetRequiredService<InventoryDbContext>(), warehouse.Id, cancellationToken),
        Publish = (_, unitOfWork, warehouses, _) =>
        {
            WarehouseCatalogPublication.Queue(unitOfWork, [.. warehouses.Select(WarehouseCatalogPublication.Snapshot)]);
            return Task.CompletedTask;
        },
        Validator = new WarehouseWriteValidator(),
        Csv = new CatalogCsv<WarehouseDto, WarehouseWrite>
        {
            Columns = ["code", "name", "city", "address", "is_central_hub", "latitude", "longitude"],
            ToRow = w => [w.Code, w.Name, w.City, w.Address ?? string.Empty, w.IsCentralHub ? "yes" : "no",
                w.Latitude?.ToString(CultureInfo.InvariantCulture) ?? string.Empty, w.Longitude?.ToString(CultureInfo.InvariantCulture) ?? string.Empty],
            FromRow = row => new WarehouseWrite(
                row.Text("code") ?? string.Empty, row.Text("name") ?? string.Empty, row.Text("city") ?? string.Empty, row.Text("address"),
                row.Text("is_central_hub") is { } central && (central.Equals("yes", StringComparison.OrdinalIgnoreCase) || central == "1"
                                                              || central.Equals("true", StringComparison.OrdinalIgnoreCase)),
                Number(row.Text("latitude")), Number(row.Text("longitude"))),
            ExampleRow = ["KLP", "Klaipėda Regional Depot", "Klaipėda", "Pramonės g. 1", "no", "55.70329", "21.14427"],
        },
        FieldLabels = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["code"] = "Code",
            ["name"] = "Name",
            ["city"] = "City",
            ["address"] = "Address",
            ["is_central_hub"] = "Central hub",
            ["latitude"] = "Latitude",
            ["longitude"] = "Longitude",
        },
        Rules = "Permissions Inventory.Warehouse.View to read and .Create, .Edit, .Archive to change (default roles: planners and administrators change). "
            + "Only one warehouse is the central hub. Archiving is refused while the warehouse is the central hub, holds stock on hand or reserved, "
            + "has open transfers, kit holds, open service orders, active machines based there or responsible employees.",
        Example = new WarehouseDto(3, "KLP", "Klaipėda Regional Depot", "Klaipėda", null, false, 55.70329m, 21.14427m, false, "8814"),
        WriteExample = new WarehouseWrite("KLP", "Klaipėda Regional Depot", "Klaipėda", null, false, 55.70329m, 21.14427m),
        LookupExample = new CatalogLookupItem(3, "KLP", "Klaipėda Regional Depot", "Klaipėda"),
    };

    public static void Map(IEndpointRouteBuilder v1) =>
        v1.MapCatalog<InventoryDbContext, Warehouse, short, WarehouseDto, WarehouseWrite>(Definition);

    private static WarehouseDetails Details(WarehouseWrite write) =>
        new(write.City, write.Address, write.IsCentralHub, write.Latitude, write.Longitude);

    private static decimal? Number(string? text) =>
        decimal.TryParse(text, NumberStyles.Number, CultureInfo.InvariantCulture, out var value) ? value : null;
}
