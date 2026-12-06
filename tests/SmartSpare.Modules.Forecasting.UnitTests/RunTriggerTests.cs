using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using SmartSpare.Modules.Forecasting.Infrastructure.Runs;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// The pass over the waiting forecast runs (ADR 0035, plan 12.1 F21): one when the host starts and one more when a stopped
/// worker's lease has run out, so a run interrupted by a rolling update resumes without waiting for a new request.
/// </summary>
public sealed class RunTriggerTests
{
    [Fact]
    public async Task A_second_pass_follows_once_a_stopped_workers_lease_has_run_out()
    {
        var time = new FakeTimeProvider();
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:smartspare"] = "Host=unused" })
            .Build();
        // No job is registered, so each pass ends at once with JobRunner's "unknown job" code; only the passes are counted.
        using var services = new ServiceCollection().AddLogging().BuildServiceProvider();
        using var trigger = new ForecastRunTrigger(services, configuration, time, NullLogger<ForecastRunTrigger>.Instance);
        var ct = TestContext.Current.CancellationToken;

        await trigger.StartAsync(ct);
        await WaitForPassesAsync(trigger, 1, ct);

        time.Advance(ForecastRunStore.Lease);
        await Task.Delay(200, ct);
        trigger.Passes.ShouldBe(1, "a stopped worker may still hold its lease");

        time.Advance(ForecastRunTrigger.ResumeAfter - ForecastRunStore.Lease);
        await WaitForPassesAsync(trigger, 2, ct);

        await trigger.StopAsync(ct);
    }

    private static async Task WaitForPassesAsync(ForecastRunTrigger trigger, int passes, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        while (trigger.Passes < passes)
        {
            await Task.Delay(20, timeout.Token);
        }
    }
}
