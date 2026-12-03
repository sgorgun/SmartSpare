using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Domain.Planning;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

/// <summary>
/// Runs the maintenance backtest (STAGE_8_PLAN 2.3, 14.3, PR 8g1b2): asks for a backtest snapshot at each origin of the base's
/// weekly design (Fleet projects as of that origin), waits for them, and scores each origin and hub with
/// <see cref="MaintenanceBacktest"/> against the planned kits of the demand copy, with and without the attach rate.
/// </summary>
internal sealed class MaintenanceBacktester(ForecastingDbContext db, PlanningSnapshotStore snapshots, IUnitOfWork<ForecastingDbContext> unitOfWork, TimeProvider time)
{
    private const string PlannedSql =
        """
        SELECT warehouse_id, part_id, week_start, planned_kit_qty::float8 AS quantity
        FROM forecast.demand_week_copy
        WHERE week_start >= @first AND week_start < @first + 7 * @weeks AND planned_kit_qty > 0
        """;

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var window = TrainingWindow.EndingBefore(time.GetUtcNow());
        var design = BacktestDesign.Weekly;
        var run = new MaintenanceBacktestRun { FirstWeek = window.FirstWeek, StartedAt = time.GetUtcNow() };
        db.Add(run);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var requested = new List<(int Number, int Origin, long Snapshot)>();
        for (var k = 0; k < design.Origins.Count; k++)
        {
            var asOf = new DateTimeOffset(window.WeekStart(design.Origins[k]).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
            requested.Add((k, design.Origins[k], await snapshots.RequestAsync(asOf, (short)design.Horizon, isBacktest: true, cancellationToken).ConfigureAwait(false)));
        }

        foreach (var (number, _, snapshot) in requested)
        {
            var progress = await snapshots.WaitAsync(snapshot, cancellationToken).ConfigureAwait(false);
            if (progress.Status == SnapshotStatus.TimedOut)
            {
                throw new InvalidOperationException(string.Create(
                    CultureInfo.InvariantCulture, $"The backtest snapshot {snapshot} of origin {number + 1} timed out; see forecast.planning_snapshot.missing."));
            }
        }

        var planned = await PlannedAsync(window, cancellationToken).ConfigureAwait(false);
        foreach (var (number, origin, snapshot) in requested)
        {
            var originWeek = window.WeekStart(origin);
            var projected = await ProjectedAsync(snapshot, originWeek, design.Horizon, cancellationToken).ConfigureAwait(false);
            var hubs = (await db.Set<PlanningSnapshot>().AsNoTracking().Where(s => s.Id == snapshot).Select(s => s.ExpectedHubs)
                .SingleAsync(cancellationToken).ConfigureAwait(false)).Union(planned.Keys).Order();
            foreach (var hub in hubs)
            {
                var series = MaintenanceBacktest.Series(
                    planned.GetValueOrDefault(hub) ?? new Dictionary<long, double[]>(),
                    projected.GetValueOrDefault(hub) ?? new Dictionary<long, (double[], double[])>(), origin, design.Horizon);
                foreach (var score in MaintenanceBacktest.Score(series))
                {
                    db.Add(new MaintenanceBacktestResult
                    {
                        RunId = run.Id,
                        OriginNumber = (short)(number + 1),
                        OriginWeek = originWeek,
                        OriginSet = design.SetOf(number) == OriginSet.Validation ? "validation" : "test",
                        WarehouseId = hub,
                        Variant = score.Variant == MaintenanceVariant.AttachRate ? "attach_rate" : "uncalibrated",
                        Rmsse = Round(score.Rmsse),
                        Mase = Round(score.Mase),
                        Bias = Round(score.Bias),
                        SeriesScored = score.SeriesScored,
                        WeeksScored = score.WeeksScored,
                        SnapshotId = snapshot,
                    });
                }
            }
        }

        run.FinishedAt = time.GetUtcNow();
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return run.Id;
    }

    /// <summary>Each hub's weekly planned kits per part over the window.</summary>
    private async Task<Dictionary<short, IReadOnlyDictionary<long, double[]>>> PlannedAsync(TrainingWindow window, CancellationToken cancellationToken)
    {
        var rows = await db.Database.SqlQueryRaw<PlannedRow>(
                PlannedSql, new NpgsqlParameter<DateOnly>("first", window.FirstWeek), new NpgsqlParameter<int>("weeks", window.Weeks))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.GroupBy(r => r.WarehouseId).ToDictionary(
            h => h.Key,
            h => (IReadOnlyDictionary<long, double[]>)h.GroupBy(r => r.PartId).ToDictionary(p => p.Key, p =>
            {
                var weeks = new double[window.Weeks];
                foreach (var r in p)
                {
                    weeks[(r.WeekStart.DayNumber - window.FirstWeek.DayNumber) / 7] += r.Quantity;
                }

                return weeks;
            }));
    }

    /// <summary>Each hub's projection per part for the horizon weeks after the origin, calibrated and not.</summary>
    private async Task<Dictionary<short, IReadOnlyDictionary<long, (double[] Calibrated, double[] Uncalibrated)>>> ProjectedAsync(
        long snapshot, DateOnly originWeek, int horizon, CancellationToken cancellationToken)
    {
        var rows = await db.Set<SnapshotMaintenanceInput>().AsNoTracking().Where(i => i.SnapshotId == snapshot).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.GroupBy(r => r.WarehouseId).ToDictionary(
            h => h.Key,
            h => (IReadOnlyDictionary<long, (double[], double[])>)h.GroupBy(r => r.PartId).ToDictionary(p => p.Key, p =>
            {
                var calibrated = new double[horizon];
                var uncalibrated = new double[horizon];
                foreach (var r in p)
                {
                    var week = (r.WeekStart.DayNumber - originWeek.DayNumber) / 7;
                    if (week >= 0 && week < horizon)
                    {
                        calibrated[week] += (double)r.Quantity;
                        uncalibrated[week] += (double)r.UncalibratedQty;
                    }
                }

                return (calibrated, uncalibrated);
            }));
    }

    private static decimal? Round(double? value) => value is { } v ? decimal.Round((decimal)v, 4, MidpointRounding.AwayFromZero) : null;

    private sealed record PlannedRow(short WarehouseId, long PartId, DateOnly WeekStart, double Quantity);
}
