using System.Globalization;
using Microsoft.Extensions.Logging;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Domain.Planning;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Runs;

/// <summary>A run that cannot be computed for a reason the planner can act on; its message is the run's error.</summary>
#pragma warning disable S3871 // Internal like everything in a module (ADR 0002): the executor turns it into the run's error; it never crosses the module boundary.
internal sealed class RunRefusedException(string message) : Exception(message);
#pragma warning restore S3871

/// <summary>
/// Claims and executes forecast runs (ADR 0035): for each run it holds, it removes what an interrupted attempt left, asks for a
/// planning snapshot and waits for it, computes the run (<see cref="ForecastComputation"/>) and finishes it as succeeded or
/// failed with a plain-language error. A heartbeat on its own connection renews the lease while it works; when the lease is
/// lost, another worker owns the run, so this one stops without finishing it.
/// </summary>
internal sealed partial class ForecastRunExecutor(
    ForecastRunStore runs, PlanningSnapshotStore snapshots, ForecastComputation computation, TimeProvider time, ILogger<ForecastRunExecutor> logger)
{
    /// <summary>The snapshot's horizon: the longest a run may forecast (the planning policy's horizon is at most 12 weeks).</summary>
    private const short SnapshotHorizon = 12;

    /// <summary>Executes runs until none is left to claim; returns how many it executed and which of them ended Failed.</summary>
    public async Task<ForecastRunDrain> DrainAsync(CancellationToken cancellationToken)
    {
        var owner = string.Create(CultureInfo.InvariantCulture, $"{Environment.MachineName}:{Guid.NewGuid():N}");
        var executed = 0;
        var failed = new List<FailedRun>();
        while (await runs.ClaimAsync(owner, cancellationToken).ConfigureAwait(false) is { } runId)
        {
            if (await ExecuteAsync(runId, owner, cancellationToken).ConfigureAwait(false) is { } failure)
            {
                failed.Add(failure);
            }

            executed++;
        }

        return new ForecastRunDrain(executed, failed);
    }

    /// <summary>Executes one run; returns it as failed when this worker finished it with an error, otherwise null.</summary>
    private async Task<FailedRun?> ExecuteAsync(long runId, string owner, CancellationToken cancellationToken)
    {
        using var lost = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var stopHeartbeat = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var heartbeat = HeartbeatAsync(runs.ConnectionString, runId, owner, lost, stopHeartbeat.Token);
        string? error = null;
        try
        {
            LogClaimed(runId, owner);
            await runs.ClearOutputsAsync(runId, lost.Token).ConfigureAwait(false);
            var asOf = time.GetUtcNow();
            var snapshotId = await snapshots.RequestAsync(asOf, SnapshotHorizon, isBacktest: false, lost.Token).ConfigureAwait(false);
            var progress = await snapshots.WaitAsync(snapshotId, lost.Token).ConfigureAwait(false);
            if (progress.Status == SnapshotStatus.TimedOut)
            {
                throw new RunRefusedException(string.Create(CultureInfo.InvariantCulture,
                    $"Inventory or Fleet did not answer the planning snapshot within {SnapshotCompleteness.Timeout.TotalMinutes:0} minutes ({progress.Missing.Count} answers missing); start the run again when the services are up."));
            }

            await computation.ComputeAsync(runId, snapshotId, asOf, lost.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (lost.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            LogLeaseLost(runId);
            return null;
        }
        catch (RunRefusedException refused)
        {
            error = refused.Message;
        }
#pragma warning disable CA1031 // A run must end as failed whatever went wrong; the log has the exception, the run a plain message.
        catch (Exception unexpected) when (unexpected is not OperationCanceledException)
#pragma warning restore CA1031
        {
            LogFailed(unexpected, runId);
            error = "The run failed unexpectedly; the service's log has the details. Start the run again, and tell the administrator if it fails again.";
        }
        finally
        {
            await stopHeartbeat.CancelAsync().ConfigureAwait(false);
            await heartbeat.ConfigureAwait(false);
        }

        var finished = await runs.FinishAsync(runId, owner, error, cancellationToken).ConfigureAwait(false);
        if (!finished)
        {
            LogLeaseLost(runId);
        }

        // The retention of the try-a-series records (8g2d): 90 days, applied by every run.
        var purged = await runs.PurgePredictionTriesAsync(cancellationToken).ConfigureAwait(false);
        LogTriesPurged(purged);
        return finished && error is not null ? new FailedRun(runId, error) : null;
    }

    private async Task HeartbeatAsync(string connectionString, long runId, string owner, CancellationTokenSource lost, CancellationToken stop)
    {
        using var timer = new PeriodicTimer(ForecastRunStore.Heartbeat, time);
        try
        {
            while (await timer.WaitForNextTickAsync(stop).ConfigureAwait(false))
            {
                if (!await ForecastRunStore.RenewAsync(connectionString, runId, owner, stop).ConfigureAwait(false))
                {
                    await lost.CancelAsync().ConfigureAwait(false);
                    return;
                }
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // The run ended: no more heartbeats.
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Forecast run {RunId} claimed by {Owner}.")]
    private partial void LogClaimed(long runId, string owner);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Forecast run {RunId}: the lease was lost (another worker claimed the run after an interruption); this worker stops.")]
    private partial void LogLeaseLost(long runId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Try-a-series records older than 90 days deleted: {Removed}.")]
    private partial void LogTriesPurged(int removed);

    [LoggerMessage(Level = LogLevel.Error, Message = "Forecast run {RunId} failed unexpectedly.")]
    private partial void LogFailed(Exception exception, long runId);
}
