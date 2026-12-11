using Microsoft.AspNetCore.HttpOverrides;
using SmartSpare.Bff;
using SmartSpare.Gateway;
using SmartSpare.Gateway.Components;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Modules.Identity.Contracts;
using SmartSpare.Web.Client;

var builder = WebApplication.CreateBuilder(args);

builder.AddServiceDefaults();
builder.Services.AddSmartSpareProblemDetails();
builder.Services.Configure<ForwardedHeadersOptions>(options => GatewayForwardedHeaders.Configure(options, builder.Configuration));
builder.Services.AddGatewayDataProtection(builder.Configuration);

// The BFF of stage 3 (ADR 0014), with the cookie as the only scheme (ADR 0016 section 4). Credentials and sessions are
// checked by the Identity service over HTTP, as the gateway itself (section 4 of the stage 4 plan).
builder.Services.AddBff();
builder.Services.AddApiResponseCompression();
builder.Services.AddGatewayAuthentication();
builder.Services.AddTransient<ServiceTokenHandler>();
builder.Services.AddHttpClient<ICredentialVerifier, HttpCredentialVerifier>(GatewayClients.Identity, client => client.BaseAddress = new Uri("http://identity"))
    .AddHttpMessageHandler<ServiceTokenHandler>();
builder.Services.AddHttpClient<IRolePermissions, HttpRolePermissions>(GatewayClients.Identity, client => client.BaseAddress = new Uri("http://identity"))
    .AddHttpMessageHandler<ServiceTokenHandler>();

builder.Services.AddGatewayProxy();

// The /bff endpoints are the gateway's own, so it generates their document itself; module documents are proxied (ADR 0019).
builder.Services.AddBffDocument();
builder.Services.AddWarmup();

// A signed-in session wakes every service in the background, so module pages don't each wait for a cold start (ADR 0009
// amendment 4).
builder.Services.AddHttpClient(ServiceWakeUp.HttpClientName, client => client.Timeout = TimeSpan.FromSeconds(90));
builder.Services.AddSingleton<IBffSessionObserver, ServiceWakeUp>();

builder.Services.AddRazorComponents()
    .AddInteractiveWebAssemblyComponents()
    .AddAuthenticationStateSerialization(ClientAuthenticationState.Configure);
builder.Services.AddSmartSpareClient();
builder.Services.AddAuthorization(AuthenticatedOrResourceCollectionRequirement.UseAsFallback);

var app = builder.Build();

app.UseForwardedHeaders();
app.UseSmartSpareProblemDetails();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseSecurityHeaders();
app.UseRequestLocalization(options => options.SetDefaultCulture("en-US").AddSupportedCultures("en-US").AddSupportedUICultures("en-US"));
app.UseApiResponseCompression();
app.MapStaticAssets().AllowAnonymous();

app.UseBff();
app.UseAntiforgery();

app.MapDefaultEndpoints();
app.MapBff();
app.MapWarmup();
app.MapApiDocuments().CacheOutput(ApiDocumentation.Policy).RequireRateLimiting(ApiDocumentation.Policy);
app.MapApiReference([BffEndpoints.DocumentName, .. GatewayRoutes.Modules]);
app.MapGatewayProxy();

app.MapRazorComponents<App>()
    .AddInteractiveWebAssemblyRenderMode()
    .AddAdditionalAssemblies(typeof(SmartSpare.Web.Client.Routes).Assembly)
    // Every lazily loaded area of the client (ADR 0037): the server prerenders, routes deep links and refreshes into them.
    .AddAdditionalAssemblies([.. SmartSpare.Web.Client.LazyAreas.All.Select(a => System.Reflection.Assembly.Load(a.AssemblyName))]);

await app.RunAsync().ConfigureAwait(false);
