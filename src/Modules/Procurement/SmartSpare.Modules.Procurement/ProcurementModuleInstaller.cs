using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SmartSpare.Infrastructure.Jobs;
using SmartSpare.Infrastructure.MasterData;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Infrastructure.Modules;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Procurement.Contracts;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;
using SmartSpare.Modules.Procurement.Features.Ping;
using SmartSpare.Modules.Procurement.Infrastructure.Monitoring;

namespace SmartSpare.Modules.Procurement;

/// <summary>Registers the Procurement module in the host. The only public type of the module.</summary>
public sealed class ProcurementModuleInstaller : IModuleInstaller
{
    public string Name => ProcurementModule.Name;

    public IModuleDatabase Database => ProcurementDatabase.Instance;

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        var assembly = typeof(ProcurementModuleInstaller).Assembly;
        services.AddHandlersFromAssembly(assembly);
        services.AddSingleton<ProcurementMetrics>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<Infrastructure.Queries.SupplierContactFunctions>();
        services.AddScoped<Infrastructure.Queries.SupplierPartFunctions>();
        services.AddScoped<Features.PartSuppliers.PartSupplierCsv>();
        services.AddScoped<Features.SupplierPrices.SupplierPriceCsv>();
        services.AddScoped<Infrastructure.Queries.EmployeeNames>();
        services.AddScoped<Features.PurchaseOrders.PurchaseOrderReader>();   // PR 7o1b: the commands answer with the order as read
        services.AddScoped<Infrastructure.Queries.GoodsReceiptReader>();   // PR 7q1
        services.TryAddScoped<SmartSpare.Infrastructure.MasterData.IActorNames>(sp => sp.GetRequiredService<Infrastructure.Queries.EmployeeNames>());
        services.AddCatalogCsvRateLimit();
        services.AddJob<Features.LeadTimes.LeadTimePublishJob>();
        ProcurementDatabase.Instance.AddTo(services, assembly, configuration.GetConnectionString(PersistenceRegistration.ConnectionStringName), ProcurementDbContext.HistorySchema);
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup($"/api/{Name}").WithTags("Procurement");
        PingEndpoint.Map(group);

        // The versioned business API (ADR 0012), described in the module's OpenAPI document (ADR 0019).
        var v1 = endpoints.MapGroup($"/api/v1/{Name}").WithTags("Procurement");
        Features.Suppliers.SupplierCatalog.Map(v1);
        Features.SupplierContacts.SupplierContactEndpoints.Map(v1);
        Features.PartSuppliers.PartSupplierEndpoints.Map(v1);
        Features.SupplierPrices.SupplierPriceEndpoints.Map(v1);
        Features.LeadTimes.LeadTimePolicyEndpoints.Map(v1);
        Features.ApprovalThresholds.ApprovalThresholdEndpoints.Map(v1);   // PR 7o1a, plan 14.12
        Features.PurchaseOrders.PurchaseOrderEndpoints.Map(v1);   // PR 7o1b
        Features.PurchaseOrders.PurchaseOrderStepEndpoints.Map(v1);   // PR 7o2
        Features.GoodsReceipts.GoodsReceiptEndpoints.Map(v1);   // PR 7q1
        Features.SupplierResponsibles.SupplierResponsibleEndpoints.Map(v1);
        Features.Csv.ProcurementCsv.Map<Features.PartSuppliers.PartSupplierCsv>(v1, "supplier-parts", "part suppliers", "SupplierParts",
            "Columns supplier_code, brand_code, oem_part_number, moq, pack_size, lead_time_days, primary (supplier_part_number optional). A row creates the "
            + "part supplier or changes its conditions; primary is authoritative (true makes it the part's primary and demotes the previous one, false demotes "
            + "it; one primary per part in the file). The export holds the active part suppliers; an import never archives or restores, and an archived part "
            + "supplier in the file is ARCHIVED.");
        Features.Csv.ProcurementCsv.Map<Features.SupplierPrices.SupplierPriceCsv>(v1, "supplier-prices", "supplier prices", "SupplierPrices",
            "Columns supplier_code, brand_code, oem_part_number, valid_from (YYYY-MM-DD), unit_price (currency_code optional: empty is the supplier's). The "
            + "export holds the whole history. An import only adds prices: a row equal to a stored price is unchanged; a different price on a day that has one "
            + "is RULE (a price is never changed: correct it with a new price from today), and a new price never starts in the past (RULE).");
    }
}
