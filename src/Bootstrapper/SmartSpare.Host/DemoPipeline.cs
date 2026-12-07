using SmartSpare.Infrastructure.Jobs;
using SmartSpare.Infrastructure.Messaging.Outbox;

namespace SmartSpare.Host;

/// <summary>
/// The forecasting pipeline after the demo dataset is loaded (STAGE_8_PLAN section 8, 15.37; docs/operations/DEMO_REFRESH.md):
/// the jobs that would otherwise run on their schedules, in order, each through <see cref="JobRunner"/>, with the outbox
/// drained after each so the next one finds what the last one published. <c>inventory.demand-publish</c> fills Forecasting's
/// demand copies, <c>forecasting.train</c> trains and promotes per class, <c>forecasting.forecast-run</c> takes the planning
/// snapshot and proposes the recommendations. The demo decisions follow as <c>db/testdata/T002__demo_decisions.sql</c>.
/// Run by <c>--demo-pipeline</c> (the AppHost's "Load demo data" and "Refresh demo data") and by the tests' demo fixtures.
/// </summary>
public static class DemoPipeline
{
    /// <summary>The jobs, in the order they run.</summary>
    public static IReadOnlyList<string> Jobs { get; } = ["inventory.demand-publish", "forecasting.train", "forecasting.forecast-run"];

    private static readonly TimeSpan DrainLimit = TimeSpan.FromMinutes(5);

    /// <summary>Runs the jobs in order and stops at the first that fails; returns its exit code or <see cref="JobRunner.Succeeded"/>.</summary>
    public static async Task<int> RunAsync(IServiceProvider services, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(services);
        var outbox = services.GetServices<IHostedService>().OfType<OutboxDispatcher>().Single();
        foreach (var job in Jobs)
        {
            var exitCode = await JobRunner.RunAsync(services, job, cancellationToken).ConfigureAwait(false);
            if (exitCode != JobRunner.Succeeded)
            {
                return exitCode;
            }

            await outbox.DrainAsync(DrainLimit, cancellationToken).ConfigureAwait(false);
        }

        return JobRunner.Succeeded;
    }
}
