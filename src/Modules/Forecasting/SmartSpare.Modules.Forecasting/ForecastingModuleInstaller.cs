using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartSpare.Infrastructure.Jobs;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Infrastructure.Modules;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Contracts;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Features.Ping;

namespace SmartSpare.Modules.Forecasting;

/// <summary>Registers the Forecasting module in the host. The only public type of the module.</summary>
public sealed class ForecastingModuleInstaller : IModuleInstaller
{
    public string Name => ForecastingModule.Name;

    public IModuleDatabase Database => ForecastingDatabase.Instance;

    public void AddServices(IServiceCollection services, IConfiguration configuration)
    {
        var assembly = typeof(ForecastingModuleInstaller).Assembly;
        services.AddHandlersFromAssembly(assembly);
        services.AddScoped<Domain.LeadTimes.ILeadTimes, Infrastructure.Queries.LeadTimes>();
        services.AddScoped<Infrastructure.Persistence.IModelStore, Infrastructure.Persistence.DatabaseModelStore>();
        services.AddScoped<Infrastructure.Ml.ModelTrainer>();
        services.AddScoped<Infrastructure.Ml.ModelTuner>();
        services.AddScoped<Infrastructure.Persistence.ModelVersionStore>();
        services.AddJob<Features.Models.TrainModelsJob>();
        services.AddJob<Features.Models.TuneModelsJob>();
        services.AddScoped<Infrastructure.Persistence.PlanningSnapshotStore>();
        services.AddJob<Features.Planning.PlanningSnapshotJob>();
        services.AddScoped<Infrastructure.Persistence.MaintenanceBacktester>();
        services.AddJob<Features.Planning.MaintenanceBacktestJob>();
        ForecastingDatabase.Instance.AddTo(services, assembly, configuration.GetConnectionString(PersistenceRegistration.ConnectionStringName), ForecastingDbContext.HistorySchema);
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var group = endpoints.MapGroup($"/api/{Name}").WithTags("Forecasting");
        PingEndpoint.Map(group);
        var v1 = endpoints.MapGroup($"/api/v1/{Name}").WithTags("Forecasting");
        Features.Models.ModelEndpoints.Map(v1);
    }
}
