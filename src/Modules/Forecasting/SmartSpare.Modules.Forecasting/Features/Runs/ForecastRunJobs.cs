using SmartSpare.Infrastructure.Jobs;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Infrastructure.Monitoring;
using SmartSpare.Modules.Forecasting.Infrastructure.Runs;

namespace SmartSpare.Modules.Forecasting.Features.Runs;

/// <summary>
/// The weekly forecast run (ADR 0035, STAGE_8_PLAN 5.1): stores a scheduler run unless one is active, then claims and executes
/// runs until none is left. Quartz in the single host (Monday 05:00); <c>--job forecasting.forecast-run</c> from the Forecasting
/// image as a Container Apps cron job in the services topology (#85), which also recovers a run whose worker stopped. It
/// refreshes the pipeline's gauges before it ends (8m), so a job process reports the run it made before it exits. It fails
/// when a run it executed ended Failed (STAGE_8_PLAN 15.41 item 4), so the Container Apps job shows the failure.
/// </summary>
internal sealed class ForecastRunJob(ForecastRunStore runs, ForecastRunExecutor executor, ForecastingMonitor monitor) : IJob
{
    public const string JobName = "forecasting.forecast-run";

    public string Name => JobName;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        ForecastRunDrain drain;
        try
        {
            await runs.ScheduleAsync(cancellationToken).ConfigureAwait(false);
            drain = await executor.DrainAsync(cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await monitor.RefreshAsync(CancellationToken.None).ConfigureAwait(false);
        }

        ForecastRunFailedException.ThrowIfFailed(drain);
    }
}

/// <summary>
/// Executes the runs that are waiting (ADR 0035): pending ones, and running ones whose lease expired. Run by the module's
/// <see cref="ForecastRunTrigger"/> after a request and once when the host starts; it never creates a run by itself. Like the
/// weekly job, it fails when a run it executed ended Failed.
/// </summary>
internal sealed class RunPendingJob(ForecastRunExecutor executor) : IJob
{
    public const string JobName = "forecasting.run-pending";

    public string Name => JobName;

    public async Task RunAsync(CancellationToken cancellationToken) =>
        ForecastRunFailedException.ThrowIfFailed(await executor.DrainAsync(cancellationToken).ConfigureAwait(false));
}

/// <summary>A forecast run executed by a job ended Failed: the job's exit code says so, and the run keeps the planner's error.</summary>
#pragma warning disable S3871 // Internal like everything in a module (ADR 0002): JobRunner logs it and returns the failed exit code.
internal sealed class ForecastRunFailedException(string message) : Exception(message)
#pragma warning restore S3871
{
    public static void ThrowIfFailed(ForecastRunDrain drain)
    {
        ArgumentNullException.ThrowIfNull(drain);
        if (drain.FailureMessage is { } message)
        {
            throw new ForecastRunFailedException(message);
        }
    }
}
