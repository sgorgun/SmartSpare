using System.Globalization;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Fleet;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.MasterData;
using SmartSpare.Modules.Fleet.Contracts;
using SmartSpare.Modules.Fleet.Domain.Machines;
using SmartSpare.Modules.Fleet.Infrastructure.Persistence;
using SmartSpare.Modules.Fleet.Infrastructure.Queries;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Fleet.Features.Machines;

/// <summary>
/// The machine catalogue under <c>/api/v1/fleet/machines</c> (STAGE_7_PLAN 3.5, PR 7l2b), built by the shared
/// master-data mechanism (ADR 0025) beside the machine list and card, which stay (<c>MapList</c> and <c>MapDetail</c>
/// off). The VIN never changes; the name is the model and the year, set by the database; the fleet label is optional and
/// searched with the VIN and the name. Archiving is decommissioning, refused while the machine has open service orders
/// (SS501, the function the trigger calls too). Every write publishes the machine's hub reference, so Inventory's
/// warehouse archive guard follows (ADR 0029).
/// </summary>
internal static class MachineCatalog
{
    public static CatalogDefinition<Machine, long, MachineDto, MachineWrite> Definition { get; } = new()
    {
        Route = "/machines",
        ApiBase = "/api/v1/fleet",
        Tag = "Machines",
        Noun = "machine",
        OperationNoun = "Machine",
        ViewPermission = Permissions.Fleet.Machine.View,
        CreatePermission = Permissions.Fleet.Machine.Create,
        EditPermission = Permissions.Fleet.Machine.Edit,
        ArchivePermission = Permissions.Fleet.Machine.Archive,
        AuditTable = "fleet." + Infrastructure.Persistence.Configurations.MachineConfiguration.Table,
        MapList = false,
        MapDetail = false,
        Projection = m => new MachineDto(m.Id, m.Code, m.Name, m.FleetLabel, m.ModelId, m.CustomerId, m.OperatingConditionId, m.HomeWarehouseId,
            m.ManufactureYear, m.CommissionedOn,
            m.Status == MachineStatus.Decommissioned ? MachineStatuses.Decommissioned : m.Status == MachineStatus.Inactive ? MachineStatuses.Inactive : MachineStatuses.Active,
            m.CurrentEngineHours, m.IsArchived, Versions.Format(EF.Property<uint>(m, "xmin"))),
        VersionOf = m => m.Version,
        IdOf = m => m.Id.ToString(CultureInfo.InvariantCulture),
        Lookup = m => new CatalogLookupItem(m.Id, m.Code, m.FleetLabel ?? m.Name, m.FleetLabel != null ? m.Name : null),
        SearchFilter = pattern => m => EF.Functions.ILike(m.Code, pattern) || EF.Functions.ILike(m.Name, pattern)
                                       || (m.FleetLabel != null && EF.Functions.ILike(m.FleetLabel, pattern)),
        NormaliseCode = Machine.NormaliseCode,
        CodeFixedForEveryone = true,
        Create = w => Profile(w) is { IsSuccess: true } profile ? Machine.Create(w.Code, profile.Value) : Machine.InvalidStatus,
        Update = (machine, w) => Profile(w) is { IsSuccess: true } profile ? machine.Update(profile.Value) : Machine.InvalidStatus,
        ArchiveGuard = (services, machine, cancellationToken) =>
            MachineArchiveReasons.LoadAsync(services.GetRequiredService<FleetDbContext>(), machine.Id, cancellationToken),
        Publish = (_, unitOfWork, machines, _) =>
        {
            unitOfWork.AddIntegrationEvent(new HubReferencesChanged([.. machines.Select(HubReference)]));
            return Task.CompletedTask;
        },
        Validator = new MachineWriteValidator(),
        Csv = new CatalogCsv<MachineDto, MachineWrite>
        {
            Columns = ["code", "model_id", "customer_id", "operating_condition_id", "home_warehouse_id", "manufacture_year", "commissioned_on", "status", "fleet_label"],
            ToRow = m => [m.Code, Text(m.ModelId), Text(m.CustomerId), Text(m.OperatingConditionId), Text(m.HomeWarehouseId), Text(m.ManufactureYear),
                m.CommissionedOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty, m.Status, m.FleetLabel ?? string.Empty],
            FromRow = row => new MachineWrite(
                row.Text("code") ?? string.Empty,
                int.TryParse(row.Text("model_id"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var model) ? model : 0,
                long.TryParse(row.Text("customer_id"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var customer) ? customer : 0,
                short.TryParse(row.Text("operating_condition_id"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var condition) ? condition : (short)0,
                short.TryParse(row.Text("home_warehouse_id"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var hub) ? hub : (short)0,
                short.TryParse(row.Text("manufacture_year"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var year) ? year : (short)0,
                DateOnly.TryParseExact(row.Text("commissioned_on"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var on) ? on : null,
                row.Text("status") ?? MachineStatuses.Active,
                row.Text("fleet_label")),
            ExampleRow = ["LX901PNV2026", "4", "7", "1", "3", "2025", "2025-06-15", "active", "Combine #2"],
        },
        FieldLabels = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["vin"] = "VIN",
            ["name"] = "Model and year",
            ["fleet_label"] = "Fleet label",
            ["model_id"] = "Model",
            ["customer_id"] = "Customer",
            ["operating_condition_id"] = "Operating condition",
            ["home_warehouse_id"] = "Home hub",
            ["manufacture_year"] = "Year of manufacture",
            ["commissioned_on"] = "Commissioned on",
            ["status"] = "Status",
        },
        Rules = "Permissions Fleet.Machine.View to read and .Create, .Edit, .Archive to change (default roles: every role reads; service engineers and "
            + "administrators change; the database checks the same permissions, SS301). The VIN never changes. The name is the model and the year, set by "
            + "the server; the optional fleet label is unique per customer (409 Database.UniqueViolation) and searched with the VIN and the name. Engine "
            + "hours come only from readings. Status active or inactive: an inactive (idle) machine still takes readings, drafts and service orders and is "
            + "flagged on the due list. Archiving decommissions the machine (status decommissioned) and is refused while it has open service orders "
            + "(409 SS501); restoring makes it active. An archived model, customer or home hub cannot be chosen (422 SS500).",
        Example = new MachineDto(501, "LX901PNV2026", "Lexion 8700 (2025)", "Combine #2", 4, 7, 1, 3, 2025, new DateOnly(2025, 6, 15), MachineStatuses.Active, 512.0m, false, "9411"),
        WriteExample = new MachineWrite("LX901PNV2026", 4, 7, 1, 3, 2025, new DateOnly(2025, 6, 15), MachineStatuses.Active, "Combine #2"),
        LookupExample = new CatalogLookupItem(501, "LX901PNV2026", "Combine #2", "Lexion 8700 (2025)"),
    };

    public static void Map(IEndpointRouteBuilder v1) =>
        v1.MapCatalog<FleetDbContext, Machine, long, MachineDto, MachineWrite>(Definition);

    /// <summary>The machine's hub for Inventory's projection: open unless decommissioned (an inactive machine still holds its hub).</summary>
    public static HubReference HubReference(Machine machine)
    {
        ArgumentNullException.ThrowIfNull(machine);
        return new HubReference(Contracts.HubReference.Machine, machine.Id, machine.HomeWarehouseId, !machine.IsArchived);
    }

    private static Result<MachineProfile> Profile(MachineWrite write)
    {
        var status = Machine.ParseStatus(write.Status);
        return status.IsFailure
            ? status.Error
            : new MachineProfile(write.ModelId, write.CustomerId, write.OperatingConditionId, write.HomeWarehouseId, write.ManufactureYear,
                write.CommissionedOn, write.FleetLabel, status.Value);
    }

    private static string Text(long value) => value.ToString(CultureInfo.InvariantCulture);
}
