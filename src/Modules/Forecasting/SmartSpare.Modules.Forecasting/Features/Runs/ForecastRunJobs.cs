using SmartSpare.Infrastructure.Jobs;
using SmartSpare.Modules.Forecasting.Infrastructure.Runs;

namespace SmartSpare.Modules.Forecasting.Features.Runs;

/// <summary>
/// The weekly forecast run (ADR 0035, STAGE_8_PLAN 5.1): stores a scheduler run unless one is active, then claims and executes
/// runs until none is left. Quartz in the single host (Monday 05:00); <c>--job forecasting.forecast-run</c> from the Forecasting
/// image as a Container Apps cron job in the services topology (#85), which also recovers a run whose worker stopped.
/// </summary>
internal sealed class ForecastRunJob(ForecastRunStore runs, ForecastRunExecutor executor) : IJob
{
    public const string JobName = "forecasting.forecast-run";

    public string Name => JobName;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await runs.ScheduleAsync(cancellationToken).ConfigureAwait(false);
        await executor.DrainAsync(cancellationToken).ConfigureAwait(false);
    }
}

/// <summary>
/// Executes the runs that are waiting (ADR 0035): pending ones, and running ones whose lease expired. Run by the module's
/// <see cref="ForecastRunTrigger"/> after a request and once when the host starts; it never creates a run by itself.
/// </summary>
internal sealed class RunPendingJob(ForecastRunExecutor executor) : IJob
{
    public const string JobName = "forecasting.run-pending";

    public string Name => JobName;

    public Task RunAsync(CancellationToken cancellationToken) => executor.DrainAsync(cancellationToken);
}
