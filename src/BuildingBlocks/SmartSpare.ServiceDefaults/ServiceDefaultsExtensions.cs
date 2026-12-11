using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;

namespace Microsoft.Extensions.Hosting;

/// <summary>
/// Cross-cutting defaults shared by every service: OpenTelemetry, health checks, service discovery
/// and HTTP resilience. Locally the OTLP endpoint is provided by Aspire; in Azure it points to the
/// OpenTelemetry Collector in front of the Grafana stack (ADR 0018).
/// </summary>
public static class ServiceDefaultsExtensions
{
    public const string LivenessPath = "/health/live";
    public const string ReadinessPath = "/health/ready";

    /// <summary>The activity source of the Npgsql driver (what <c>Npgsql.OpenTelemetry</c>'s <c>AddNpgsql()</c> adds).</summary>
    public const string NpgsqlActivitySource = "Npgsql";

    /// <summary>The meter and activity source of SmartSpare's messaging (outbox status, broker publish and process spans).</summary>
    public const string MessagingMeter = "SmartSpare.Messaging";

    public const string GatewayMeter = "SmartSpare.Gateway";

    /// <summary>The Inventory module's meter: archived hubs still in use (ArchivedHubMonitor, ADR 0029).</summary>
    public const string InventoryMeter = "SmartSpare.Inventory";

    /// <summary>The Identity module's meter: rights refreshed and session checks (IdentityMetrics, 7v).</summary>
    public const string IdentityMeter = "SmartSpare.Identity";

    /// <summary>The Procurement module's meter: purchase-order steps (ProcurementMetrics, 7v).</summary>
    public const string ProcurementMeter = "SmartSpare.Procurement";

    /// <summary>Catalogue CSV imports of the shared master-data mechanism (MasterDataMetrics, 7v).</summary>
    public const string MasterDataMeter = "SmartSpare.MasterData";

    /// <summary>The forecast run's duration per phase (NFR02, stage 8: ForecastingMetrics in the Forecasting module).</summary>
    public const string ForecastingMeter = "SmartSpare.Forecasting";

    /// <summary>The read cache's hits, misses and invalidations (ReadCache.MeterName, ADR 0036).</summary>
    public const string CachingMeter = "SmartSpare.Caching";

    private const string LiveTag = "live";

    public static TBuilder AddServiceDefaults<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        builder.ConfigureOpenTelemetry();
        builder.AddDefaultHealthChecks();

        builder.Services.AddServiceDiscovery();
        builder.Services.ConfigureHttpClientDefaults(http =>
        {
            http.AddStandardResilienceHandler(ColdStartTolerance.Configure);
            http.AddServiceDiscovery();
        });

        return builder;
    }

    public static TBuilder ConfigureOpenTelemetry<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        builder.Logging.AddOpenTelemetry(logging =>
        {
            logging.IncludeFormattedMessage = true;
            logging.IncludeScopes = true;
        });

        builder.Services.AddOpenTelemetry()
            .WithMetrics(metrics => metrics
                // Only what a dashboard or an alert rule reads (MetricSelection, STAGE_10_PLAN R26): ASP.NET Core's
                // request duration and active requests, Kestrel's active connections, and the SmartSpare meters below.
                .AddMeter(MetricSelection.FrameworkMeters)
                .AddView(MetricSelection.Select)
                // Outbox and broker metrics of SmartSpare.Infrastructure (OutboxMonitor.MeterName, #31).
                .AddMeter(MessagingMeter)
                // The gateway's warm-up failures (WarmupEndpoint.MeterName, ADR 0018 §4).
                .AddMeter(GatewayMeter)
                // Archived hubs that still have open Fleet records (inventory.v_archived_hub_in_use, ADR 0029).
                .AddMeter(InventoryMeter)
                // Stage 7 business metrics: rights, purchase orders and catalogue imports (7v).
                .AddMeter(IdentityMeter, ProcurementMeter, MasterDataMeter)
                // Stage 8: the forecast run's phases (smartspare.forecast.run.duration).
                .AddMeter(ForecastingMeter)
                // The read cache: smartspare.cache.requests by cache and result, smartspare.cache.invalidations (ADR 0036).
                .AddMeter(CachingMeter))
            .WithTracing(tracing => tracing
                .AddSource(builder.Environment.ApplicationName)
                // Npgsql emits a span per database command under this source (ADR 0018): the SQL text with its
                // parameter placeholders, never the parameter values.
                .AddSource(NpgsqlActivitySource)
                // Publish and process spans of the RabbitMQ transport (IntegrationEventDelivery.ActivitySourceName, ADR 0018).
                .AddSource(MessagingMeter)
                .AddAspNetCoreInstrumentation(options =>
                    options.Filter = context =>
                        !context.Request.Path.StartsWithSegments("/health", StringComparison.OrdinalIgnoreCase))
                .AddHttpClientInstrumentation());

        if (!string.IsNullOrWhiteSpace(builder.Configuration["OTEL_EXPORTER_OTLP_ENDPOINT"]))
        {
            builder.Services.AddOpenTelemetry().UseOtlpExporter();
        }

        return builder;
    }

    public static TBuilder AddDefaultHealthChecks<TBuilder>(this TBuilder builder)
        where TBuilder : IHostApplicationBuilder
    {
        // "self" only proves the process responds; dependency checks (database, blob) are added
        // by the modules that own them and take part in readiness only.
        builder.Services.AddHealthChecks()
            .AddCheck("self", () => HealthCheckResult.Healthy(), [LiveTag]);

        return builder;
    }

    /// <summary>
    /// Maps <c>/health/live</c> (process is up) and <c>/health/ready</c> (all checks, ready for traffic).
    /// Mapped in every environment because Container Apps probes them (ADR 0009). Anonymous, because the probes carry
    /// no credentials and a host's fallback policy may require an authenticated user.
    /// </summary>
    public static WebApplication MapDefaultEndpoints(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        // The probes call these every few seconds on every replica; their request metrics would only add series no
        // dashboard reads and pull the latency figures towards the probes (STAGE_10_PLAN R26).
        app.MapHealthChecks(LivenessPath, new HealthCheckOptions
        {
            Predicate = registration => registration.Tags.Contains(LiveTag),
        }).AllowAnonymous().DisableHttpMetrics();
        app.MapHealthChecks(ReadinessPath).AllowAnonymous().DisableHttpMetrics();

        return app;
    }
}
