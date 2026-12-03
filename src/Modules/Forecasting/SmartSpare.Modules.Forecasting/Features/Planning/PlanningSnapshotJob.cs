using System.Globalization;
using SmartSpare.Infrastructure.Jobs;
using SmartSpare.Modules.Forecasting.Domain.Planning;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

namespace SmartSpare.Modules.Forecasting.Features.Planning;

/// <summary>
/// Asks for a planning snapshot and waits until every active hub has answered (STAGE_8_PLAN 2.2, PR 8g1a2). Not scheduled: the
/// forecast run of 8g2 takes a snapshot itself; run on demand (<c>--job forecasting.planning-snapshot</c>) it checks the path
/// across the services after a deployment (#85) and fails, naming the hubs, when an answer did not arrive within 10 minutes.
/// </summary>
internal sealed class PlanningSnapshotJob(PlanningSnapshotStore snapshots, TimeProvider time) : IJob
{
    public const string JobName = "forecasting.planning-snapshot";

    /// <summary>The horizon of a forecast run (ADR 0034: 12 weeks).</summary>
    public const short HorizonWeeks = 12;

    public string Name => JobName;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var id = await snapshots.RequestAsync(time.GetUtcNow(), HorizonWeeks, isBacktest: false, cancellationToken).ConfigureAwait(false);
        var progress = await snapshots.WaitAsync(id, cancellationToken).ConfigureAwait(false);
        if (progress.Status == SnapshotStatus.TimedOut)
        {
            throw new InvalidOperationException(string.Create(
                CultureInfo.InvariantCulture,
                $"Planning snapshot {id} timed out after {SnapshotCompleteness.Timeout.TotalMinutes:0} minutes; missing: {progress.Missing.Count} answer(s), see forecast.planning_snapshot.missing."));
        }
    }
}
