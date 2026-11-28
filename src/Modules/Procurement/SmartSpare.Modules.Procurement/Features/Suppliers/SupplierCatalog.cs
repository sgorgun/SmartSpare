using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.ApiContracts.Procurement;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.MasterData;
using SmartSpare.Modules.Procurement.Domain.Suppliers;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;
using SmartSpare.Modules.Procurement.Infrastructure.Queries;

namespace SmartSpare.Modules.Procurement.Features.Suppliers;

/// <summary>
/// The supplier catalogue under <c>/api/v1/procurement/suppliers</c> (STAGE_7_PLAN 3.4, PR 7k2), built by the shared
/// master-data mechanism (ADR 0025). Every role reads suppliers; only the Administrator creates, changes and archives
/// them by default (ADR 0030 decision 6), and the database checks the same permissions. Archiving is refused with the
/// reasons of <c>procurement.supplier_archive_reasons</c>, which the trigger checks too (SS501).
/// </summary>
internal static class SupplierCatalog
{
    public static CatalogDefinition<Supplier, int, SupplierDto, SupplierWrite> Definition { get; } = new()
    {
        Route = "/suppliers",
        ApiBase = "/api/v1/procurement",
        Tag = "Suppliers",
        Noun = "supplier",
        OperationNoun = "Supplier",
        ViewPermission = Permissions.Procurement.Supplier.View,
        CreatePermission = Permissions.Procurement.Supplier.Create,
        EditPermission = Permissions.Procurement.Supplier.Edit,
        ArchivePermission = Permissions.Procurement.Supplier.Archive,
        AuditTable = "procurement." + Infrastructure.Persistence.Configurations.SupplierConfiguration.Table,
        Projection = s => new SupplierDto(s.Id, s.Code, s.Name, s.CountryCode, s.OrderEmail, s.DefaultLeadTimeDays, s.CurrencyCode, s.IsArchived,
            Versions.Format(EF.Property<uint>(s, "xmin"))),
        VersionOf = s => s.Version,
        IdOf = s => s.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
        Lookup = s => new CatalogLookupItem(s.Id, s.Code, s.Name, s.CurrencyCode),
        NormaliseCode = Supplier.NormaliseCode,
        Create = w => Supplier.Create(w.Code, w.Name, Terms(w)),
        Update = (supplier, w) => supplier.Update(w.Name, Terms(w)),
        ArchiveGuard = (services, supplier, cancellationToken) =>
            SupplierArchiveReasons.LoadAsync(services.GetRequiredService<ProcurementDbContext>(), supplier.Id, cancellationToken),
        Validator = new SupplierWriteValidator(),
        Csv = new CatalogCsv<SupplierDto, SupplierWrite>
        {
            Columns = ["code", "name", "country_code", "order_email", "default_lead_time_days", "currency_code"],
            ToRow = s => [s.Code, s.Name, s.CountryCode, s.OrderEmail, s.DefaultLeadTimeDays.ToString(System.Globalization.CultureInfo.InvariantCulture), s.CurrencyCode],
            FromRow = row => new SupplierWrite(
                row.Text("code") ?? string.Empty, row.Text("name") ?? string.Empty, row.Text("country_code") ?? string.Empty, row.Text("order_email"),
                short.TryParse(row.Text("default_lead_time_days"), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var days) ? days : (short)0,
                row.Text("currency_code") ?? "EUR"),
            ExampleRow = ["CLAAS-PL", "CLAAS Parts Logistics", "DE", "orders@claas-parts.example", "28", "EUR"],
        },
        FieldLabels = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["code"] = "Code",
            ["name"] = "Name",
            ["country_code"] = "Country",
            ["order_email"] = "Order mailbox",
            ["default_lead_time_days"] = "Default lead time (days)",
            ["currency_code"] = "Currency",
        },
        Rules = "Permissions Procurement.Supplier.View to read and .Create, .Edit, .Archive to change (default roles: every role reads; only the Administrator changes, "
            + "so whoever creates purchase orders does not maintain suppliers; the database checks the same permissions, SS301). The currency is an ISO 4217 code "
            + "of the reference list (ref.currency); another code is 422 Database.ForeignKeyViolation. A supplier with open purchase orders (draft, pending approval, approved) or that is the primary supplier of "
            + "an active part cannot be archived (409 SS501 with every reason).",
        Example = new SupplierDto(1, "CLAAS-PL", "CLAAS Parts Logistics", "DE", "orders@claas-parts.example", 28, "EUR", false, "7710"),
        WriteExample = new SupplierWrite("CLAAS-PL", "CLAAS Parts Logistics", "DE", "orders@claas-parts.example", 28, "EUR"),
        LookupExample = new CatalogLookupItem(1, "CLAAS-PL", "CLAAS Parts Logistics", "EUR"),
    };

    public static void Map(IEndpointRouteBuilder v1) =>
        v1.MapCatalog<ProcurementDbContext, Supplier, int, SupplierDto, SupplierWrite>(Definition);

    private static SupplierTerms Terms(SupplierWrite write) =>
        new(write.CountryCode, write.OrderEmail, write.DefaultLeadTimeDays, write.CurrencyCode);
}
