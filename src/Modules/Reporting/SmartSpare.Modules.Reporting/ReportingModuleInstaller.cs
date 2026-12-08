using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartSpare.Infrastructure.Jobs;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Infrastructure.Modules;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Reporting.Contracts;
using SmartSpare.Modules.Reporting.Infrastructure.Jobs;
using SmartSpare.Modules.Reporting.Infrastructure.Persistence;
using SmartSpare.Modules.Reporting.Features.Ping;

namespace SmartSpare.Modules.Reporting;

/// <summary>Registers the Reporting module in the host. The only public type of the module.</summary>
public sealed class ReportingModuleInstaller : IModuleInstaller
{
    public string Name => ReportingModule.Name;

    public IModuleDatabase Database => ReportingDatabase.Instance;

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        var assembly = typeof(ReportingModuleInstaller).Assembly;
        services.AddHandlersFromAssembly(assembly);
        ReportingDatabase.Instance.AddTo(services, assembly, configuration.GetConnectionString(PersistenceRegistration.ConnectionStringName), outboxSchema: null);
        services.AddJob<AuditPurgeJob>();
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup($"/api/{Name}").WithTags("Reporting");
        PingEndpoint.Map(group);
        var v1 = endpoints.MapGroup($"/api/v1/{Name}").WithTags("Reporting");
        Features.Kpis.KpiEndpoints.Map(v1);
        Features.Audit.AuditEndpoints.Map(v1);
    }
}
