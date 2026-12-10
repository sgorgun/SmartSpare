using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.Jobs;
using SmartSpare.Infrastructure.Messaging.Outbox;
using SmartSpare.Infrastructure.Modules;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Infrastructure.RabbitMq;
using SmartSpare.Infrastructure.Security;

namespace SmartSpare.Services;

/// <summary>
/// The composition root of every <c>SmartSpare.Services.&lt;Module&gt;</c> host (ADR 0015, STAGE_4_PLAN section 3), linked
/// into each service project. One module, the RabbitMQ transport, internal-token authentication only, no Blazor, no
/// migrations at start-up. <c>--job &lt;name&gt;</c> runs one job and exits instead of serving HTTP.
/// </summary>
internal static partial class ServiceHost
{
    /// <summary>
    /// Connections per replica (STAGE_4_PLAN 8.5): six services share one Burstable server, so each pools at most four
    /// unless the connection string sets its own limit.
    /// </summary>
    public const int MaxPoolSize = 4;

    /// <summary>Longest a job waits for its outbox to drain after the job itself (#85).</summary>
    private static readonly TimeSpan OutboxDrainLimit = TimeSpan.FromMinutes(2);

    /// <param name="args">Command line; <c>--job &lt;name&gt;</c> selects job mode.</param>
    /// <param name="module">The service's module.</param>
    /// <param name="configure">More registrations of this service only, for example a job that lives outside the module.</param>
    public static WebApplication Build(string[] args, IModuleInstaller module, Action<IServiceCollection>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(module);
        var builder = WebApplication.CreateBuilder(args);
        LimitConnectionPool(builder.Configuration);

        builder.AddServiceDefaults();
        builder.Services.AddSmartSpareProblemDetails();

        builder.Services.AddRabbitMqTransport(builder.Configuration, $"smartspare-{module.Name}");
        builder.Services.AddModules(builder.Configuration, [module], Topology.Services);
        builder.Services.AddModuleDocuments([module]);
        builder.Services.AddServiceAuthentication();

        // Endpoint rate limits of a module (the CSV import, STAGE_5_PLAN section 5), per user once authenticated.
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.OnRejected = RateLimitRejection.AddRetryAfter;   // as in the BFF hosts (#567)
        });
        configure?.Invoke(builder.Services);

        var app = builder.Build();
        app.UseSmartSpareProblemDetails();
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseRateLimiter();

        app.MapDefaultEndpoints();
        app.MapModules([module]);

        // Anonymous, like everywhere (ADR 0019); the gateway proxies it as /openapi/{module}.json and caches it.
        app.MapApiDocuments();
        return app;
    }

    public static async Task<int> RunAsync(string[] args, IModuleInstaller module, Action<IServiceCollection>? configure = null)
    {
        var app = Build(args, module, configure);
        await using (app.ConfigureAwait(false))
        {
            if (JobRunner.JobName(args) is { } job)
            {
                return await RunJobAsync(app, job).ConfigureAwait(false);
            }

            await app.RunAsync().ConfigureAwait(false);
            return 0;
        }
    }

    /// <summary>
    /// Job mode never starts the host, and the OpenTelemetry providers are normally created by a hosted service at start.
    /// So they are created here, before the job, and flushed after it: a job's metrics, traces and logs leave the process
    /// before it exits (a cron job lives for seconds).
    /// </summary>
    private static async Task<int> RunJobAsync(WebApplication app, string job)
    {
        var meters = app.Services.GetService<MeterProvider>();
        var tracers = app.Services.GetService<TracerProvider>();
        var loggers = app.Services.GetService<LoggerProvider>();

        // Job mode never starts the host, so the outbox dispatcher (a hosted service) is started here for the job's duration
        // (#85): a job's events must leave while it runs, because some jobs wait for the answers (the forecast run's planning
        // snapshot), and the service that would otherwise deliver them scales to zero and is not woken by an outbox row.
        var outbox = app.Services.GetServices<IHostedService>().OfType<OutboxDispatcher>().SingleOrDefault();
        if (outbox is not null)
        {
            await outbox.StartAsync(app.Lifetime.ApplicationStopping).ConfigureAwait(false);
        }

        var exitCode = await JobRunner.RunAsync(app.Services, job, app.Lifetime.ApplicationStopping).ConfigureAwait(false);
        if (outbox is not null)
        {
            await outbox.StopAsync(CancellationToken.None).ConfigureAwait(false);
            if (!await DrainOutboxAsync(app, outbox).ConfigureAwait(false))
            {
                exitCode = 1;
            }
        }

        const int FlushTimeoutMilliseconds = 10_000;
        meters?.ForceFlush(FlushTimeoutMilliseconds);
        tracers?.ForceFlush(FlushTimeoutMilliseconds);
        loggers?.ForceFlush(FlushTimeoutMilliseconds);
        return exitCode;
    }

    /// <summary>
    /// Delivers what the job wrote after the dispatcher's last pass, before the process exits; even after a failed job,
    /// events of transactions it committed go out. False when the outbox could not be read (the events stay in the outbox
    /// for the service's dispatcher, and the execution shows as failed).
    /// </summary>
    private static async Task<bool> DrainOutboxAsync(WebApplication app, OutboxDispatcher outbox)
    {
        try
        {
            var claimed = await outbox.DrainAsync(OutboxDrainLimit, app.Lifetime.ApplicationStopping).ConfigureAwait(false);
            LogOutboxDrained(app.Logger, claimed);
            return true;
        }
#pragma warning disable CA1031 // Reported through the exit code; the events stay in the outbox.
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            LogOutboxDrainFailed(app.Logger, ex);
            return false;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Job outbox drained: {Count} message(s) claimed.")]
    private static partial void LogOutboxDrained(ILogger logger, int count);

    [LoggerMessage(Level = LogLevel.Error, Message = "The job's outbox could not be drained; the service's dispatcher delivers it when the service runs.")]
    private static partial void LogOutboxDrainFailed(ILogger logger, Exception exception);

    private static void LimitConnectionPool(ConfigurationManager configuration)
    {
        var key = $"ConnectionStrings:{PersistenceRegistration.ConnectionStringName}";
        if (configuration[key] is { Length: > 0 } connectionString)
        {
            var builder = new NpgsqlConnectionStringBuilder(connectionString);
            if (!connectionString.Contains("Maximum Pool Size", StringComparison.OrdinalIgnoreCase)
                && !connectionString.Contains("MaxPoolSize", StringComparison.OrdinalIgnoreCase))
            {
                builder.MaxPoolSize = MaxPoolSize;
                configuration[key] = builder.ConnectionString;
            }
        }
    }
}
