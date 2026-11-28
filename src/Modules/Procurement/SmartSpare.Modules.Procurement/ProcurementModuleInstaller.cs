using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SmartSpare.Infrastructure.MasterData;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Infrastructure.Modules;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Procurement.Contracts;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;
using SmartSpare.Modules.Procurement.Features.Ping;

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
        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<Infrastructure.Queries.SupplierContactFunctions>();
        services.AddScoped<Infrastructure.Queries.SupplierPartFunctions>();
        services.AddScoped<Infrastructure.Queries.EmployeeNames>();
        services.TryAddScoped<SmartSpare.Infrastructure.MasterData.IActorNames>(sp => sp.GetRequiredService<Infrastructure.Queries.EmployeeNames>());
        services.AddCatalogCsvRateLimit();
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
    }
}
