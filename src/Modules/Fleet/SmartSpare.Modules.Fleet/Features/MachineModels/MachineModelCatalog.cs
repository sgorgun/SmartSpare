using System.Globalization;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Fleet;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.MasterData;
using SmartSpare.Modules.Fleet.Domain.Machines;
using SmartSpare.Modules.Fleet.Infrastructure.Persistence;
using SmartSpare.Modules.Fleet.Infrastructure.Queries;

namespace SmartSpare.Modules.Fleet.Features.MachineModels;

/// <summary>
/// The machine model catalogue under <c>/api/v1/fleet/machine-models</c> (STAGE_7_PLAN 3.5, PR 7l2a), built by the shared
/// master-data mechanism (ADR 0025). Every role reads it; service engineers and administrators change it, and the
/// database checks the same permissions. An archived brand cannot be chosen (SS500 from the database), and a model that
/// machines still use cannot be archived (SS501, <c>fleet.machine_model_archive_reasons</c>, the trigger's function too).
/// </summary>
internal static class MachineModelCatalog
{
    public static CatalogDefinition<MachineModel, int, MachineModelDto, MachineModelWrite> Definition { get; } = new()
    {
        Route = "/machine-models",
        ApiBase = "/api/v1/fleet",
        Tag = "Machine models",
        Noun = "machine model",
        OperationNoun = "MachineModel",
        ViewPermission = Permissions.Fleet.MachineModel.View,
        CreatePermission = Permissions.Fleet.MachineModel.Create,
        EditPermission = Permissions.Fleet.MachineModel.Edit,
        ArchivePermission = Permissions.Fleet.MachineModel.Archive,
        AuditTable = "fleet." + Infrastructure.Persistence.Configurations.MachineModelConfiguration.Table,
        Projection = m => new MachineModelDto(m.Id, m.Code, m.Name, m.BrandId, m.MachineTypeId, m.IsArchived, Versions.Format(EF.Property<uint>(m, "xmin"))),
        VersionOf = m => m.Version,
        IdOf = m => m.Id.ToString(CultureInfo.InvariantCulture),
        Lookup = m => new CatalogLookupItem(m.Id, m.Code, m.Name, null),
        NormaliseCode = MachineModel.NormaliseCode,
        Create = w => MachineModel.Create(w.Code, w.Name, w.BrandId, w.MachineTypeId),
        Update = (model, w) => model.Update(w.Name, w.BrandId, w.MachineTypeId),
        ArchiveGuard = (services, model, cancellationToken) =>
            MachineModelArchiveReasons.LoadAsync(services.GetRequiredService<FleetDbContext>(), model.Id, cancellationToken),
        Validator = new MachineModelWriteValidator(),
        Csv = new CatalogCsv<MachineModelDto, MachineModelWrite>
        {
            Columns = ["code", "name", "brand_id", "machine_type_id"],
            ToRow = m => [m.Code, m.Name, m.BrandId.ToString(CultureInfo.InvariantCulture), m.MachineTypeId.ToString(CultureInfo.InvariantCulture)],
            FromRow = row => new MachineModelWrite(
                row.Text("code") ?? string.Empty, row.Text("name") ?? string.Empty,
                short.TryParse(row.Text("brand_id"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var brand) ? brand : (short)0,
                short.TryParse(row.Text("machine_type_id"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var type) ? type : (short)0),
            ExampleRow = ["CL-LEX-8900", "Lexion 8900", "1", "1"],
        },
        FieldLabels = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["code"] = "Code",
            ["model_name"] = "Name",
            ["brand_id"] = "Brand",
            ["machine_type_id"] = "Machine type",
        },
        Rules = "Permissions Fleet.MachineModel.View to read and .Create, .Edit, .Archive to change (default roles: every role reads; service engineers "
            + "and administrators change; the database checks the same permissions, SS301). The name is unique per brand. An archived brand cannot be "
            + "chosen (422 SS500), an unknown machine type is 422 Database.ForeignKeyViolation. A model with machines that are not decommissioned "
            + "cannot be archived (409 SS501).",
        Example = new MachineModelDto(4, "CL-LEX-8900", "Lexion 8900", 1, 1, false, "9310"),
        WriteExample = new MachineModelWrite("CL-LEX-8900", "Lexion 8900", 1, 1),
        LookupExample = new CatalogLookupItem(4, "CL-LEX-8900", "Lexion 8900", null),
    };

    public static void Map(IEndpointRouteBuilder v1) =>
        v1.MapCatalog<FleetDbContext, MachineModel, int, MachineModelDto, MachineModelWrite>(Definition);
}
