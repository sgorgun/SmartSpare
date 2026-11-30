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
using SmartSpare.Modules.Fleet.Domain.Maintenance;
using SmartSpare.Modules.Fleet.Infrastructure.Persistence;
using SmartSpare.Modules.Fleet.Infrastructure.Queries;

namespace SmartSpare.Modules.Fleet.Features.ServiceWorks;

/// <summary>
/// The service work catalogue under <c>/api/v1/fleet/service-works</c> (STAGE_7_PLAN 3.5, PR 7m1), built by the shared
/// master-data mechanism (ADR 0025): operation code, name, norm hours, the model or brand it applies to, and the whole
/// standard kit in one write. Every role reads it; service engineers and administrators change it, and the database
/// checks the same permissions, refuses archived models and brands and inactive parts (SS500) and archiving a work that
/// is still used (SS501, <c>fleet.service_work_archive_reasons</c>).
/// </summary>
internal static class ServiceWorkCatalog
{
    private const string Models = "model";
    private const string Brands = "brand";
    private const string Parts = "part";

    public static CatalogDefinition<ServiceWork, int, ServiceWorkDto, ServiceWorkWrite> Definition { get; } = new()
    {
        Route = "/service-works",
        ApiBase = "/api/v1/fleet",
        Tag = "Service works",
        Noun = "service work",
        OperationNoun = "ServiceWork",
        ViewPermission = Permissions.Fleet.ServiceWork.View,
        CreatePermission = Permissions.Fleet.ServiceWork.Create,
        EditPermission = Permissions.Fleet.ServiceWork.Edit,
        ArchivePermission = Permissions.Fleet.ServiceWork.Archive,
        AuditTable = "fleet." + Infrastructure.Persistence.Configurations.ServiceWorkConfiguration.Table,
        Projection = w => new ServiceWorkDto(w.Id, w.Code, w.Name, w.NormHours, w.ModelId, w.BrandId,
            w.Parts.OrderBy(p => p.PartId).Select(p => new ServiceWorkPartDto(p.PartId, p.Quantity)).ToList(),
            w.IsArchived, Versions.Format(EF.Property<uint>(w, "xmin")), w.NormHoursReview),
        VersionOf = w => w.Version,
        IdOf = w => w.Id.ToString(CultureInfo.InvariantCulture),
        Lookup = w => new CatalogLookupItem(w.Id, w.Code, w.Name, null),
        NormaliseCode = ServiceWork.NormaliseCode,
        Create = w => ServiceWork.Create(w.Code, w.Name, w.NormHours, w.ModelId, w.BrandId, KitOf(w)),
        Update = (work, w) => work.Update(w.Name, w.NormHours, w.ModelId, w.BrandId, KitOf(w)),
        ArchiveGuard = (services, work, cancellationToken) =>
            ServiceWorkArchiveReasons.LoadAsync(services.GetRequiredService<FleetDbContext>(), work.Id, cancellationToken),
        Validator = new ServiceWorkWriteValidator(),
        Csv = new CatalogCsv<ServiceWorkDto, ServiceWorkWrite>
        {
            Columns = ["code", "name", "norm_hours", "model_code", "brand_code", "kit"],
            LoadReferences = async (services, cancellationToken) =>
            {
                var db = services.GetRequiredService<FleetDbContext>();
                var models = await db.Set<MachineModel>().AsNoTracking().Select(m => new { m.Code, m.Id }).ToListAsync(cancellationToken).ConfigureAwait(false);
                var brands = await db.Set<BrandSnapshot>().AsNoTracking().Select(b => new { b.Code, b.BrandId }).ToListAsync(cancellationToken).ConfigureAwait(false);
                var parts = await db.Set<PartSnapshot>().AsNoTracking().Select(p => new { p.BrandCode, p.OemPartNumber, p.PartId })
                    .ToListAsync(cancellationToken).ConfigureAwait(false);
                return new CsvReferences()
                    .With(Models, models.Select(m => new KeyValuePair<string, long>(m.Code, m.Id)))
                    .With(Brands, brands.Select(b => new KeyValuePair<string, long>(b.Code, b.BrandId)))
                    .With(Parts, parts.Select(p => new KeyValuePair<string, long>(ServiceWorkKitCsv.PartKey(p.BrandCode, p.OemPartNumber), p.PartId)));
            },
            ToRowWithReferences = (w, references) =>
            [
                w.Code, w.Name, w.NormHours.ToString(CultureInfo.InvariantCulture),
                w.ModelId is { } model ? references.Code(Models, model) : string.Empty,
                w.BrandId is { } brand ? references.Code(Brands, brand) : string.Empty,
                ServiceWorkKitCsv.Format(w.Kit, id => references.Code(Parts, id)),
            ],
            FromRowWithReferences = (row, references) => new ServiceWorkWrite(
                row.Text("code") ?? string.Empty,
                row.Text("name") ?? string.Empty,
                row.Number("norm_hours") ?? 0,
                (int?)Optional(row, references, "model_code", Models),
                (short?)Optional(row, references, "brand_code", Brands),
                ServiceWorkKitCsv.Parse(row.Text("kit"), key => references.Id(Parts, key), (code, message) => row.Error("kit", code, message))),
            ExampleRow = ["ENG-OIL-LX", "Engine oil and filter change", "2.5", "CLAAS-LEXION-8700", "", "CLAAS/0011534571*1; CLAAS/0001970050*30"],
        },
        FieldLabels = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["code"] = "Operation code",
            ["name"] = "Name",
            ["norm_hours"] = "Norm hours",
            ["model_id"] = "Model",
            ["brand_id"] = "Brand",
        },
        Rules = "Permissions Fleet.ServiceWork.View to read and .Create, .Edit, .Archive to change (default roles: every role reads; service engineers "
            + "and administrators change; the database checks the same permissions, SS301). Norm hours are above 0 and at most 999.99. A work applies "
            + "to one model or one brand, or to any machine when neither is set. The write carries the whole standard kit, which replaces the stored "
            + "one: at most 50 lines, each part once, quantities above 0. An archived model or brand and an inactive part cannot be chosen (422 SS500). "
            + "A work that maintenance plans still use cannot be archived (409 SS501). A changed kit applies to the next service orders, never to "
            + "existing ones. In the CSV the model and brand are codes and the kit is BRAND/OEM-NUMBER*QUANTITY entries separated by semicolons.",
        Example = new ServiceWorkDto(12, "ENG-OIL-LX", "Engine oil and filter change", 2.5m, 4, null,
            [new ServiceWorkPartDto(1203, 1), new ServiceWorkPartDto(1210, 30)], false, "9411"),
        WriteExample = new ServiceWorkWrite("ENG-OIL-LX", "Engine oil and filter change", 2.5m, 4, null,
            [new ServiceWorkPartDto(1203, 1), new ServiceWorkPartDto(1210, 30)]),
        LookupExample = new CatalogLookupItem(12, "ENG-OIL-LX", "Engine oil and filter change", null),
    };

    public static void Map(IEndpointRouteBuilder v1) =>
        v1.MapCatalog<FleetDbContext, ServiceWork, int, ServiceWorkDto, ServiceWorkWrite>(Definition);

    private static IEnumerable<KitLine> KitOf(ServiceWorkWrite write) => (write.Kit ?? []).Select(l => new KitLine(l.PartId, l.Quantity));

    /// <summary>An optional reference column: empty is none, an unknown code is UNKNOWN_REF on the row.</summary>
    private static long? Optional(CsvRow row, CsvReferences references, string column, string set) =>
        row.Text(column) is null ? null : references.Resolve(row, column, set);
}

/// <summary>
/// The kit column of the service work CSV: <c>BRAND/OEM-NUMBER*QUANTITY</c> entries separated by semicolons, e.g.
/// <c>CLAAS/0011534571*1; CLAAS/0001970050*30</c>. An OEM number alone is not unique across brands, so the brand code
/// comes first.
/// </summary>
internal static class ServiceWorkKitCsv
{
    /// <summary>The key a part is named by in the kit column.</summary>
    public static string PartKey(string brandCode, string oemPartNumber) => $"{brandCode}/{oemPartNumber}";

    public static string Format(IEnumerable<ServiceWorkPartDto> kit, Func<long, string> partKey) =>
        string.Join("; ", kit.Select(l => $"{partKey(l.PartId)}*{l.Quantity.ToString("0.###", CultureInfo.InvariantCulture)}"));

    /// <summary>
    /// The kit lines of <paramref name="text"/>; a malformed entry or an unknown part is reported through
    /// <paramref name="error"/> and left out, so the row fails the import with every problem named.
    /// </summary>
    public static IReadOnlyList<ServiceWorkPartDto> Parse(string? text, Func<string, long?> partId, Action<string, string> error)
    {
        ArgumentNullException.ThrowIfNull(partId);
        ArgumentNullException.ThrowIfNull(error);
        var lines = new List<ServiceWorkPartDto>();
        if (string.IsNullOrWhiteSpace(text))
        {
            return lines;
        }

        foreach (var entry in text.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var star = entry.LastIndexOf('*');
            if (star <= 0 || !decimal.TryParse(entry[(star + 1)..].Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var quantity))
            {
                error("INVALID", $"'{entry}' is not BRAND/OEM-NUMBER*QUANTITY.");
                continue;
            }

            var key = entry[..star].Trim();
            if (partId(key) is { } id)
            {
                lines.Add(new ServiceWorkPartDto(id, quantity));
            }
            else
            {
                error("UNKNOWN_REF", $"The part {key} is not in the catalogue.");
            }
        }

        return lines;
    }
}
