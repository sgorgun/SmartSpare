using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.Host.IntegrationTests.Support;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Infrastructure.Security;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// Every service host starts with exactly its own module (STAGE_4_PLAN 4d acceptance): only its routes, internal-token
/// authentication as the only scheme, and its connection pool capped (8.5). No database or broker is needed to start.
/// </summary>
public sealed class ServiceStartTests
{
    public static TheoryData<string> Services => ["identity", "inventory", "fleet", "procurement", "forecasting", "reporting"];

    [Theory]
    [MemberData(nameof(Services))]
    public void A_service_maps_only_its_own_module(string module)
    {
        using var factory = Create(module);

        var routes = factory.Services.GetServices<EndpointDataSource>()
            .SelectMany(s => s.Endpoints).OfType<RouteEndpoint>().Select(e => e.RoutePattern.RawText ?? string.Empty).ToList();

        routes.ShouldContain(r => r.StartsWith($"/api/v1/{module}/", StringComparison.Ordinal), "the module's versioned API");
        routes.ShouldAllBe(r => r.StartsWith($"/api/{module}/", StringComparison.Ordinal)
                                || r.StartsWith($"/api/v1/{module}/", StringComparison.Ordinal)
                                || r.StartsWith($"/internal/v1/{module}/", StringComparison.Ordinal)
                                || r.StartsWith("/health/", StringComparison.Ordinal)
                                || r == SmartSpare.Infrastructure.Http.ApiDocumentation.RoutePattern);
    }

    [Theory]
    [MemberData(nameof(Services))]
    public async Task A_service_publishes_only_its_own_document(string module)
    {
        using var factory = Create(module);
        var other = module == "identity" ? "inventory" : "identity";
        using var client = factory.CreateClient();

        using var own = await client.GetAsync(new Uri($"/openapi/{module}.json", UriKind.Relative), TestContext.Current.CancellationToken);
        using var foreign = await client.GetAsync(new Uri($"/openapi/{other}.json", UriKind.Relative), TestContext.Current.CancellationToken);

        own.StatusCode.ShouldBe(System.Net.HttpStatusCode.OK, "anonymous, like everywhere (ADR 0019)");
        foreign.StatusCode.ShouldBe(System.Net.HttpStatusCode.NotFound);
    }

    [Theory]
    [MemberData(nameof(Services))]
    public async Task A_service_authenticates_internal_tokens_only(string module)
    {
        using var factory = Create(module);

        var schemes = factory.Services.GetRequiredService<Microsoft.AspNetCore.Authentication.IAuthenticationSchemeProvider>();

        (await schemes.GetAllSchemesAsync()).Select(s => s.Name).ShouldBe([InternalTokenDefaults.Scheme]);
    }

    [Fact]
    public void A_service_pools_at_most_four_connections_unless_configured()
    {
        using var factory = Create("inventory", connectionString: "Host=db;Database=smartspare;Username=smartspare_inventory");

        var connectionString = factory.Services.GetRequiredService<IConfiguration>().GetConnectionString(PersistenceRegistration.ConnectionStringName);

        new Npgsql.NpgsqlConnectionStringBuilder(connectionString).MaxPoolSize.ShouldBe(4);
    }

    [Theory]
    [MemberData(nameof(Services))]
    public void Only_the_reporting_image_runs_the_broker_metrics_job(string module)
    {
        using var factory = Create(module);
        using var scope = factory.Services.CreateScope();

        var jobs = scope.ServiceProvider.GetServices<SmartSpare.Infrastructure.Jobs.IJob>().Select(j => j.Name).ToList();

        if (module == "reporting")
        {
            jobs.ShouldContain(SmartSpare.Infrastructure.RabbitMq.BrokerMetricsJob.JobName);
        }
        else
        {
            jobs.ShouldNotContain(SmartSpare.Infrastructure.RabbitMq.BrokerMetricsJob.JobName);
        }
    }

    private static readonly int[] TriedWeeks = [1, 0, 2];

    /// <summary>#567: a service's 429 carries Retry-After, as the BFF hosts' do (the limit of "try a series": 10 a minute).</summary>
    [Fact]
    public async Task A_service_refusal_by_a_rate_limit_carries_retry_after()
    {
        using var factory = Create("forecasting");
        using var client = factory.CreateClient();
        var user = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
            [
                new System.Security.Claims.Claim(AppClaimTypes.Subject, Guid.NewGuid().ToString()),
                new System.Security.Claims.Claim(AppClaimTypes.Name, "limit.planner"),
                new System.Security.Claims.Claim(AppClaimTypes.Permission, Permissions.Forecasting.Prediction.Try),
            ],
            "test"));
        var token = IdentityServiceFactory.GatewayIssuer.CreateToken(user, Guid.NewGuid().ToString("N"));

        HttpResponseMessage? last = null;
        for (var call = 0; call < 11; call++)
        {
            last?.Dispose();
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/v1/forecasting/predictions", UriKind.Relative))
            {
                Content = System.Net.Http.Json.JsonContent.Create(new { weeks = TriedWeeks }),
            };
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
            last = await client.SendAsync(request, TestContext.Current.CancellationToken);
        }

        using (last)
        {
            last!.StatusCode.ShouldBe(System.Net.HttpStatusCode.TooManyRequests, "the eleventh call in a minute");
            last.Headers.RetryAfter.ShouldNotBeNull();
        }
    }

    private static IServiceFactory Create(string module, string? connectionString = null) => module switch
    {
        "identity" => new ServiceFactory<SmartSpare.Services.Identity.IdentityService>(connectionString),
        "inventory" => new ServiceFactory<SmartSpare.Services.Inventory.InventoryService>(connectionString),
        "fleet" => new ServiceFactory<SmartSpare.Services.Fleet.FleetService>(connectionString),
        "procurement" => new ServiceFactory<SmartSpare.Services.Procurement.ProcurementService>(connectionString),
        "forecasting" => new ServiceFactory<SmartSpare.Services.Forecasting.ForecastingService>(connectionString),
        "reporting" => new ServiceFactory<SmartSpare.Services.Reporting.ReportingService>(connectionString),
        _ => throw new ArgumentOutOfRangeException(nameof(module), module, null),
    };

    private interface IServiceFactory : IDisposable
    {
        IServiceProvider Services { get; }

        HttpClient CreateClient();
    }

    /// <summary>
    /// A service host without a database or a broker. With a connection string, the outbox dispatcher is left out of the
    /// started host, so nothing connects.
    /// </summary>
    private sealed class ServiceFactory<TEntryPoint>(string? connectionString) : WebApplicationFactory<TEntryPoint>, IServiceFactory
        where TEntryPoint : class
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting($"{InternalTokenOptions.SectionName}:{nameof(InternalTokenOptions.Jwks)}", IdentityServiceFactory.PublicJwks());
            builder.UseSetting("ConnectionStrings:messaging", "amqp://guest:guest@127.0.0.1:1/");
            if (connectionString is not null)
            {
                builder.UseSetting("ConnectionStrings:smartspare", connectionString);
                builder.ConfigureServices(services =>
                {
                    foreach (var hosted in services.Where(d => d.ServiceType == typeof(IHostedService)).ToList())
                    {
                        services.Remove(hosted);
                    }
                });
            }
        }
    }
}
