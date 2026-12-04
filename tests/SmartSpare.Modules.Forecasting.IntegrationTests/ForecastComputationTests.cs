using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;
using SmartSpare.Modules.Forecasting.Infrastructure.Runs;
using SmartSpare.Modules.Forecasting.Infrastructure.Tracking;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// The forecast run's computation on PostgreSQL (STAGE_8_PLAN 5.1-5.2, PR 8g2b1): it refuses to run before any training, then
/// serves each series as the latest training decided (choice or fallback, ADR 0034 amendment 6), splits pooled series to their
/// parts, adds the snapshot's maintenance, uses a planner's level and writes demand_forecast, series_plan and the run's timings.
/// Every expectation is read from the stored source rows, never hard-coded.
/// </summary>
[Trait("Category", "Integration")]
[Collection(ForecastingDatabaseGroup.Name)]
public sealed class ForecastComputationTests(ForecastingDatabaseFixture database) : IAsyncLifetime
{
    /// <summary>Monday 7 December 2026: the run's week; the history is the 104 weeks before it.</summary>
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 6, 0, 0, TimeSpan.Zero);

    private static readonly FastTreeSettings Small = FastTreeSettings.Default with { Trees = 20, MinExamplesPerLeaf = 5 };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        var window = TrainingWindow.EndingBefore(Now);
        await database.ExecuteAsync(
            """
            DELETE FROM forecast.forecast_run; DELETE FROM forecast.ml_model_version;
            DELETE FROM forecast.demand_week_copy; DELETE FROM forecast.demand_week_revision;
            DELETE FROM forecast.demand_key_copy; DELETE FROM forecast.demand_key_revision;
            INSERT INTO forecast.warehouse_copy (warehouse_id, code, name, is_central_hub, is_archived, source_occurred_at)
            VALUES (91, 'TA', 'Test hub A', false, false, now()), (92, 'TB', 'Test hub B', false, false, now())
            ON CONFLICT (warehouse_id) DO NOTHING;
            -- -9002 is interchangeable with -9001: one demand key, so the two are pooled and split back by share.
            SELECT forecast.apply_demand_keys(1, ARRAY[-9002]::bigint[], ARRAY[-9002]::bigint[], ARRAY[-9001]::bigint[], ARRAY[1]::numeric[]);
            """);

        var random = new Random(11);
        for (var week = 0; week < window.Weeks; week++)
        {
            var parts = new List<long>();
            var sale = new List<decimal>();
            foreach (var part in Enumerable.Range(1, 8))
            {
                if (random.NextDouble() < (part <= 4 ? 0.3 : 0.8))
                {
                    parts.Add(-9000 - part);
                    sale.Add(random.Next(1, part <= 4 ? 4 : 9));
                }
            }

            foreach (var hub in new short[] { 91, 92 })
            {
                await database.ExecuteAsync(
                    "SELECT forecast.apply_demand_week(@hub, @week, 1, @parts, @sale, @zero, @zero)",
                    ("hub", hub), ("week", window.WeekStart(week)), ("parts", parts.ToArray()), ("sale", sale.ToArray()),
                    ("zero", parts.Select(_ => 0m).ToArray()));
            }
        }
    }

    public async ValueTask DisposeAsync() =>
        await database.ExecuteAsync(
            """
            DELETE FROM forecast.forecast_run; DELETE FROM forecast.planning_snapshot WHERE id IN (SELECT id FROM forecast.planning_snapshot WHERE horizon_weeks = 11);
            DELETE FROM forecast.ml_model_version;
            DELETE FROM forecast.demand_week_copy; DELETE FROM forecast.demand_week_revision;
            DELETE FROM forecast.demand_key_copy; DELETE FROM forecast.demand_key_revision;
            DELETE FROM forecast.warehouse_copy WHERE warehouse_id IN (91, 92);
            """);

    [Fact]
    public async Task A_run_serves_what_the_training_decided_and_writes_every_part_s_forecast_and_plan()
    {
        var before = await NewRunAsync();
        (await Should.ThrowAsync<RunRefusedException>(() => ComputeAsync(before, null))).Message.ShouldContain("No training");

        await TrainAsync();
        var firstWeek = TrainingWindow.EndingBefore(Now).WeekStart(104);
        var snapshot = await database.ScalarAsync<long>(
            """
            INSERT INTO forecast.planning_snapshot (as_of, horizon_weeks, is_backtest, expected_hubs, status, requested_at, finished_at)
            VALUES (@now, 11, false, ARRAY[91, 92]::smallint[], 'complete', @now, @now) RETURNING id
            """,
            ("now", Now));
        await database.ExecuteAsync(
            """
            INSERT INTO forecast.snapshot_maintenance_input (snapshot_id, warehouse_id, part_id, week_start, source, quantity, uncalibrated_qty, attach_rate, machine_count, machine_model_ids)
            VALUES (@s, 91, -9003, @w0, 'projected', 4, 4, 1, 1, ARRAY[1]), (@s, 91, -9999, @w1, 'projected', 2, 2, 1, 1, ARRAY[1]);
            INSERT INTO forecast.snapshot_stock_input (snapshot_id, warehouse_id, part_id, available_qty, in_transit_qty, safety_stock_qty, levels_set_by_planner)
            VALUES (@s, 92, -9005, 10, 0, 30, true);
            """,
            ("s", snapshot), ("w0", (object)firstWeek), ("w1", firstWeek.AddDays(7)));
        var run = await NewRunAsync();

        var result = await ComputeAsync(run, snapshot);

        await using var context = database.CreateContext();
        var forecasts = await context.Set<DemandForecast>().AsNoTracking().Where(f => f.ForecastRunId == run).ToListAsync(Ct);
        var plans = await context.Set<SeriesPlanRow>().AsNoTracking().Where(p => p.ForecastRunId == run).ToListAsync(Ct);
        var horizon = await database.ScalarAsync<short>("SELECT horizon_weeks FROM forecast.planning_policy");
        forecasts.Count.ShouldBe(plans.Count * horizon, "one row per planned hub x part and week");
        result.PartCount.ShouldBe(plans.Count);
        forecasts.ShouldAllBe(f => f.ForecastQty == f.BaseQty + f.MaintenanceQty && f.LowerQty <= f.UpperQty);
        forecasts.Single(f => f.WarehouseId == 91 && f.PartId == -9003 && f.WeekStart == firstWeek).MaintenanceQty.ShouldBe(4m);
        var maintenanceOnly = plans.Single(p => p.WarehouseId == 91 && p.PartId == -9999);
        (maintenanceOnly.Method, maintenanceOnly.GroupId).ShouldBe(((string?)null, (long?)null), "a part with maintenance demand and no history");
        forecasts.Where(f => f.PartId == -9999).Sum(f => f.ForecastQty).ShouldBe(2m);
        var planned = plans.Single(p => p.WarehouseId == 92 && p.PartId == -9005);
        (planned.SafetyStockQty, planned.SafetyStockSource).ShouldBe((30m, "planner"));
        plans.Where(p => p.PartId is -9001 or -9002).ShouldAllBe(p => p.Pooled && p.GroupId == -9001, "the interchangeable parts share one series");

        // What served each series is what the training stored for it: the choice where the class passed, else the fallback.
        var series = await context.Set<BacktestSeries>().AsNoTracking().ToListAsync(Ct);
        var passed = await context.Set<PolicyGateRow>().AsNoTracking().Join(context.Set<MlModelVersion>(), g => g.ModelVersionId, v => v.Id,
            (g, v) => new { v.DemandClassCode, g.Passed }).ToDictionaryAsync(x => x.DemandClassCode!, x => x.Passed == true, Ct);
        foreach (var plan in plans.Where(p => p.Method is not null && p.PartId == p.GroupId))
        {
            var stored = series.Single(s => s.WarehouseId == plan.WarehouseId && s.GroupId == plan.GroupId);
            var expected = passed[stored.DemandClassCode] ? stored.SelectedMethod : stored.FallbackMethod!.Value;
            plan.Method.ShouldBe(expected == ForecastMethod.TsbFasttree ? "tsb_fasttree" : expected.ToString().ToLowerInvariant());
        }

        var row = await context.Set<ForecastRun>().AsNoTracking().SingleAsync(r => r.Id == run, Ct);
        (row.SeriesCount, row.PlanningSnapshotId, row.FirstWeek).ShouldBe((result.SeriesCount, snapshot, firstWeek));
        row.ModelVersionId.ShouldNotBeNull();
        row.Timings.ShouldNotBeNull().ShouldContain("WriteMs");
    }

    /// <summary>A run as a claim leaves it, in a scope of its own (one active run per scope, ADR 0035).</summary>
    private async Task<long> NewRunAsync() =>
        await database.ScalarAsync<long>(
            """
            INSERT INTO forecast.forecast_run (status, horizon_weeks, first_week, triggered_by, started_at, lease_owner, lease_expires_at, attempts, scope)
            VALUES ('running', 12, DATE '2026-12-07', 'scheduler', now(), 'test', now() + interval '1 hour', 1, @scope) RETURNING id
            """,
            ("scope", "test-" + Guid.NewGuid().ToString("N")[..8]));

    private async Task TrainAsync()
    {
        await using var context = database.CreateContext();
        var trainer = new ModelTrainer(context, new EfUnitOfWork<ForecastingDbContext>(context), new DatabaseModelStore(context),
            new NullExperimentTracker(), new FakeTimeProvider(Now), NullLogger<ModelTrainer>.Instance);
        await trainer.TrainAsync(Small, Ct);
    }

    private async Task<ComputationResult> ComputeAsync(long run, long? snapshot)
    {
        await using var context = database.CreateContext();
        var metrics = new ForecastingMetrics(new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<System.Diagnostics.Metrics.IMeterFactory>());
        var computation = new ForecastComputation(context, new DatabaseModelStore(context), new LeadTimes(context), metrics, NullLogger<ForecastComputation>.Instance);
        return await computation.ComputeAsync(run, snapshot, Now, Ct);
    }
}
