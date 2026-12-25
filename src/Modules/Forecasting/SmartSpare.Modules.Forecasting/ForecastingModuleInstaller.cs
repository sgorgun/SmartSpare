using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SmartSpare.Infrastructure.Jobs;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Infrastructure.Modules;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Contracts;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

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
        services.AddSingleton<Infrastructure.Runs.ForecastingMetrics>();
        services.AddSingleton<Infrastructure.Monitoring.ForecastingMonitor>();
        services.AddHostedService(sp => sp.GetRequiredService<Infrastructure.Monitoring.ForecastingMonitor>());
        services.AddScoped<Infrastructure.Runs.ForecastComputation>();
        services.AddScoped<Infrastructure.Runs.ForecastRunStore>();
        services.AddScoped<Infrastructure.Runs.ForecastRunExecutor>();
        services.AddJob<Features.Runs.ForecastRunJob>();
        services.AddJob<Features.Runs.RunPendingJob>();
        services.TryAddSingleton(TimeProvider.System);   // the trigger's resume pass (also in hosts without the outbox)
        services.AddSingleton<Infrastructure.Runs.ForecastRunTrigger>();
        services.AddHostedService(sp => sp.GetRequiredService<Infrastructure.Runs.ForecastRunTrigger>());
        AddExperimentTracking(services, configuration);
        services.AddScoped<Infrastructure.Ml.ModelTuner>();
        services.AddScoped<Infrastructure.Persistence.ModelVersionStore>();
        services.AddJob<Features.Models.TrainModelsJob>();
        services.AddJob<Features.Models.TuneModelsJob>();
        services.AddScoped<Infrastructure.Persistence.PlanningSnapshotStore>();
        services.AddJob<Features.Planning.PlanningSnapshotJob>();
        services.AddScoped<Infrastructure.Persistence.MaintenanceBacktester>();
        services.AddJob<Features.Planning.MaintenanceBacktestJob>();
        services.AddScoped<Infrastructure.Persistence.PredictionTryStore>();
        services.AddScoped<Infrastructure.Persistence.RecommendationDecisions>();
        services.AddScoped<Infrastructure.Persistence.DecisionScope>();
        services.AddScoped<Features.Recommendations.RecommendationDecider>();
        services.AddScoped<Features.Recommendations.AcceptBatch>();
        Features.Predictions.TrySeriesEndpoint.AddTrySeriesRateLimit(services);
        ForecastingDatabase.Instance.AddTo(services, assembly, configuration.GetConnectionString(PersistenceRegistration.ConnectionStringName), ForecastingDbContext.HistorySchema);
    }

    /// <summary>
    /// MLflow where <c>Forecasting:Tracking:MlflowUrl</c> is set (the AppHost, locally), otherwise the no-op tracker (CI and
    /// production keep the database record only; STAGE_8_PLAN 15.2).
    /// </summary>
    private static void AddExperimentTracking(IServiceCollection services, IConfiguration configuration)
    {
        var section = configuration.GetSection(Infrastructure.Tracking.ExperimentTrackingOptions.Section);
        services.Configure<Infrastructure.Tracking.ExperimentTrackingOptions>(section);
        var url = section.GetValue<Uri?>(nameof(Infrastructure.Tracking.ExperimentTrackingOptions.MlflowUrl));
        if (url is null)
        {
            services.AddSingleton<Infrastructure.Tracking.IExperimentTracker, Infrastructure.Tracking.NullExperimentTracker>();
            return;
        }

        services.AddHttpClient<Infrastructure.Tracking.IExperimentTracker, Infrastructure.Tracking.MlflowExperimentTracker>(client =>
        {
            // Relative API paths resolve under the configured path only with a trailing slash.
            client.BaseAddress = url.AbsoluteUri.EndsWith('/') ? url : new Uri(url.AbsoluteUri + "/");
            client.Timeout = TimeSpan.FromSeconds(30);
        });
    }

    public void MapEndpoints(IEndpointRouteBuilder endpoints)
    {
        var v1 = endpoints.MapGroup($"/api/v1/{Name}").WithTags("Forecasting");
        Features.Models.ModelEndpoints.Map(v1);
        Features.Policy.PlanningPolicyEndpoints.Map(v1);
        Features.Runs.RunEndpoints.Map(v1);
        Features.Predictions.TrySeriesEndpoint.Map(v1);
        Features.Recommendations.RecommendationEndpoints.Map(v1);
        Features.Recommendations.DecideRecommendationEndpoints.Map(v1);
        Features.Recommendations.AcceptBatchEndpoints.Map(v1);
        Features.Recommendations.OverviewEndpoints.Map(v1);
    }
}
