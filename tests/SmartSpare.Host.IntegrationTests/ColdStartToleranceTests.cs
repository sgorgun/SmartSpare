using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Options;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// Every HTTP call between the apps tolerates a service starting from zero (ADR 0009 amendment 4): with the standard
/// handler's 30 s a cold Identity made the gateway answer the sign-in with 503 in Azure.
/// </summary>
public sealed class ColdStartToleranceTests
{
    [Fact]
    public void A_call_to_another_app_waits_for_a_cold_start()
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder();
        builder.AddServiceDefaults();
        using var host = builder.Build();

        // ConfigureHttpClientDefaults registers one standard pipeline, named "-standard", that every named client uses.
        var options = host.Services.GetRequiredService<IOptionsMonitor<HttpStandardResilienceOptions>>().Get("-standard");

        options.AttemptTimeout.Timeout.ShouldBe(TimeSpan.FromSeconds(60));
        options.TotalRequestTimeout.Timeout.ShouldBe(TimeSpan.FromSeconds(90));
        options.CircuitBreaker.SamplingDuration.ShouldBeGreaterThanOrEqualTo(options.AttemptTimeout.Timeout * 2);
    }
}
