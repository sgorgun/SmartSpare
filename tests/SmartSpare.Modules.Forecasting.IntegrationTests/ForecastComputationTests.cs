using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Features.Predictions;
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
            -- The parts are known to Forecasting's part copy, as PartCatalogChanged leaves them (the run's input check, 15.8).
            INSERT INTO forecast.part_snapshot (part_id, brand_code, oem_part_number, description, unit_of_measure, is_active, source_occurred_at)
            SELECT -9000 - n, 'TST', 'T-' || n, 'Test part ' || n, 'pcs', true, now() FROM generate_series(1, 8) AS n
            ON CONFLICT (part_id) DO NOTHING;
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
            DELETE FROM forecast.prediction_try;
            DELETE FROM forecast.forecast_run; DELETE FROM forecast.planning_snapshot WHERE id IN (SELECT id FROM forecast.planning_snapshot WHERE horizon_weeks = 11);
            DELETE FROM forecast.ml_model_version;
            DELETE FROM forecast.demand_week_copy; DELETE FROM forecast.demand_week_revision;
            DELETE FROM forecast.demand_key_copy; DELETE FROM forecast.demand_key_revision;
            DELETE FROM forecast.route_copy WHERE from_warehouse_id IN (91, 92);
            DELETE FROM forecast.primary_supplier_copy WHERE part_id BETWEEN -9008 AND -9001;
            DELETE FROM forecast.warehouse_copy WHERE warehouse_id IN (91, 92);
            DELETE FROM forecast.part_snapshot WHERE part_id BETWEEN -9008 AND -9001;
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

    [Fact]
    public async Task A_serving_decision_built_from_a_training_equals_the_one_read_back_from_the_database()
    {
        await TrainAsync();
        await using var context = database.CreateContext();
        var window = TrainingWindow.EndingBefore(Now);
        var data = await TrainingData.LoadAsync(context, window, Ct);
        data.Count.ShouldBeGreaterThan(0);

        var stored = (await RunServing.LoadAsync(context, Ct)).ShouldNotBeNull();
        var direct = RunServing.FromTraining(TrainingComputation.Backtest(data, window, await TrainingData.LoadCalendarAsync(context, Ct), Small, BacktestDesign.Weekly));

        // The simulation serves without a database (SIMULATION_PROTOCOL.md): the same gate, methods, σ and quantiles to the last digit.
        foreach (var demandClass in Enum.GetValues<DemandClass>())
        {
            direct.Passed(demandClass).ShouldBe(stored.Passed(demandClass), $"the gate of {demandClass}");
            ShouldBeSame(direct.Unseen(demandClass), stored.Unseen(demandClass));
            foreach (var series in data)
            {
                ShouldBeSame(direct.For(series.WarehouseId, series.GroupId, demandClass), stored.For(series.WarehouseId, series.GroupId, demandClass));
                ShouldBeSame(direct.Fallback(series.WarehouseId, series.GroupId, demandClass), stored.Fallback(series.WarehouseId, series.GroupId, demandClass));
            }
        }

        static void ShouldBeSame(SeriesServing actual, SeriesServing expected)
        {
            (actual.Method, actual.Choice, actual.Sigma).ShouldBe((expected.Method, expected.Choice, expected.Sigma));
            actual.Quantiles.OrderBy(q => q.Key.Class).ThenBy(q => q.Key.Band).ShouldBe(expected.Quantiles.OrderBy(q => q.Key.Class).ThenBy(q => q.Key.Band));
        }
    }

    [Fact]
    public async Task Invalid_or_unknown_input_skips_its_series_with_a_code_and_a_corrupt_model_falls_back_to_the_baselines()
    {
        await TrainAsync();
        var window = TrainingWindow.EndingBefore(Now);

        // After the training: a hub the warehouse copy does not know (93), a part the part copy lost (-9007) and a demand key that
        // points to a part it never knew (-9006 now pools into -9100). Every class serves its choice, two series chose the TSB +
        // model mean, so the model is needed, and the model file no longer matches its hash.
        await database.ExecuteAsync(
            """
            DELETE FROM forecast.part_snapshot WHERE part_id = -9007;
            SELECT forecast.apply_demand_keys(2, ARRAY[-9002, -9006]::bigint[], ARRAY[-9002, -9006]::bigint[], ARRAY[-9001, -9100]::bigint[], ARRAY[1, 1]::numeric[]);
            UPDATE forecast.policy_gate SET passed = true;
            UPDATE forecast.backtest_series SET selected_method = 'tsb_fasttree' WHERE group_id IN (-9001, -9005);
            UPDATE forecast.ml_model_artifact SET sha256 = repeat('0', 64);
            """);
        foreach (var week in new[] { 100, 101, 102 })
        {
            await database.ExecuteAsync(
                "SELECT forecast.apply_demand_week(93::smallint, @week, 1, ARRAY[-9005]::bigint[], ARRAY[2]::numeric[], ARRAY[0]::numeric[], ARRAY[0]::numeric[])",
                ("week", window.WeekStart(week)));
        }

        var run = await NewRunAsync();
        var result = await ComputeAsync(run, null);

        await using var context = database.CreateContext();
        var issues = await context.Set<RunIssueRow>().AsNoTracking().Where(i => i.ForecastRunId == run).OrderBy(i => i.IssueNo).ToListAsync(Ct);
        var skipped = issues.Where(i => i.Code != "MODEL_UNAVAILABLE").Select(i => (i.Code, i.WarehouseId, i.PartId, i.GroupId)).ToList();
        skipped.ShouldBe<(string, short?, long?, long?)>(
        [
            ("UNKNOWN_KEY_PART", (short?)91, (long?)-9100, (long?)-9100),
            ("UNKNOWN_PART", 91, -9007, -9007),
            ("UNKNOWN_KEY_PART", 92, -9100, -9100),
            ("UNKNOWN_PART", 92, -9007, -9007),
            ("UNKNOWN_HUB", 93, null, -9005),
        ], ignoreOrder: true);
        issues.Select(i => i.IssueNo).ShouldBe([.. Enumerable.Range(1, issues.Count)]);
        var plans = await context.Set<SeriesPlanRow>().AsNoTracking().Where(p => p.ForecastRunId == run).ToListAsync(Ct);
        plans.ShouldNotContain(p => p.WarehouseId == 93 || p.PartId == -9007 || p.PartId == -9006, "a skipped series has no plan");
        plans.ShouldContain(p => p.PartId == -9005 && p.WarehouseId == 91, "the other series are forecast as usual");
        result.Skipped.ShouldBe(5);

        // The corrupt model: no series is served by the model; each series that would be takes its stored best baseline.
        result.ModelUnavailable.ShouldBeTrue();
        result.ModelServed.ShouldBe(0);
        plans.Where(p => p.Method is not null).ShouldAllBe(p => p.Method != "fasttree" && p.Method != "tsb_fasttree");
        var series = await context.Set<BacktestSeries>().AsNoTracking().ToListAsync(Ct);
        var needed = series.Where(s => s.SelectedMethod is ForecastMethod.Fasttree or ForecastMethod.TsbFasttree).ToList();
        needed.ShouldNotBeEmpty();
        foreach (var s in needed.Where(s => plans.Any(p => p.WarehouseId == s.WarehouseId && p.PartId == s.GroupId)))
        {
            var plan = plans.Single(p => p.WarehouseId == s.WarehouseId && p.PartId == s.GroupId);
            plan.Method.ShouldBe(s.FallbackMethod!.Value.ToString().ToLowerInvariant(), "the series' best baseline from the training");
        }

        issues.Where(i => i.Code == "MODEL_UNAVAILABLE").ShouldNotBeEmpty();
        issues.Where(i => i.Code == "MODEL_UNAVAILABLE").ShouldAllBe(i => i.WarehouseId == null && i.Detail.Contains("best baseline"));
        result.Issues.ShouldBe(issues.Count);
    }

    /// <summary>A run as a claim leaves it, in a scope of its own (one active run per scope, ADR 0035).</summary>
    private async Task<long> NewRunAsync() =>
        await database.ScalarAsync<long>(
            """
            INSERT INTO forecast.forecast_run (status, horizon_weeks, first_week, triggered_by, started_at, lease_owner, lease_expires_at, attempts, scope)
            VALUES ('running', 12, DATE '2026-12-07', 'scheduler', now(), 'test', now() + interval '1 hour', 1, @scope) RETURNING id
            """,
            ("scope", "test-" + Guid.NewGuid().ToString("N")[..8]));

    [Fact]
    public async Task A_typed_in_series_is_served_by_its_class_baseline_with_the_model_beside_it_and_the_call_is_recorded()
    {
        double[] weeks = [0, 2, 0, 0, 3, 0, 1, 0, 0, 4, 0, 2, 0, 0, 1, 0, 0, 3, 0, 1];
        var request = new PredictionRequest([.. weeks.Select(w => (decimal)w)], "ta", null, 2);
        await using (var before = database.CreateContext())
        {
            var refused = await HandlerFor(before, "Forecasting.Prediction.Try").Handle(new TrySeriesCommand(request), Ct);
            refused.Error.ShouldBe(TrySeriesHandler.NoTraining, "no model and no class baseline before the first training");
        }

        await TrainAsync();
        await database.ExecuteAsync("UPDATE forecast.policy_gate SET passed = false");   // no class promoted: the baseline serves
        await using var context = database.CreateContext();
        var result = (await HandlerFor(context, "Forecasting.Prediction.Try").Handle(new TrySeriesCommand(request), Ct)).Value;

        result.DemandClass.ShouldBe(SeriesTrial.Classify(weeks).ToString());
        var expected = (await RunServing.LoadAsync(context, Ct))!.Unseen(SeriesTrial.Classify(weeks)).Method;
        result.Method.ShouldBe(ForecastComputation.Name(ModelTrainer.ToStored(expected)), "the class's most common best baseline, as for a series a run has not seen");
        MethodChoices.UsesModel(expected).ShouldBeFalse();
        result.Weeks.Select(w => w.Week).ShouldBe([.. Enumerable.Range(1, 12)]);
        result.Weeks[0].WeekStart.ShouldBe(new DateOnly(2026, 12, 7), "week 1 is the current week, after the last complete week sent");
        result.Weeks.ShouldAllBe(w => w.Lower <= w.Forecast && w.Forecast <= w.Upper);
        result.Plan.ShouldNotBeNull().LeadTimeWeeks.ShouldBe(2m);
        result.Plan.ReorderPoint.ShouldBeGreaterThanOrEqualTo(result.Plan.SafetyStock);

        var comparison = result.Comparison.ShouldNotBeNull("the model scores every typed-in series, for comparison");
        (comparison.Label, comparison.Promoted).ShouldBe((TrySeriesHandler.NotPromoted, false));
        comparison.Model.Count.ShouldBe(12);
        var tsb = ForecastMethods.Forecast(ForecastMethodKind.Tsb, weeks, 12, BacktestDesign.Weekly.SeasonalPeriod);
        comparison.TsbModelMean.Select((m, h) => Math.Abs((double)m - ((tsb[h] + (double)comparison.Model[h]) / 2))).Max().ShouldBeLessThan(0.002, "the mean of TSB and the model");
        result.Limitations.ShouldContain(l => l.Contains("peer demand", StringComparison.Ordinal));

        // The call is recorded for the user (the DB twin), never the series.
        var recorded = await context.Set<PredictionTryRow>().AsNoTracking().SingleAsync(Ct);
        (recorded.UserId, recorded.Weeks, recorded.DemandClassCode, recorded.Method, recorded.ModelCompared)
            .ShouldBe((User, (short)weeks.Length, DemandClassifier.Code(SeriesTrial.Classify(weeks)), ModelTrainer.ToStored(expected), true));

        // Where the gate promoted the class, its choice serves: here the model itself, which the comparison then equals.
        await database.ExecuteAsync("UPDATE forecast.policy_gate SET passed = true; UPDATE forecast.backtest_series SET selected_method = 'fasttree';");
        await using var promotedContext = database.CreateContext();
        var promoted = (await HandlerFor(promotedContext, "Forecasting.Prediction.Try").Handle(new TrySeriesCommand(request with { LeadTimeWeeks = null }), Ct)).Value;
        (promoted.Method, promoted.Comparison!.Label, promoted.Plan).ShouldBe(("fasttree", TrySeriesHandler.PromotedLabel, (PredictionPlan?)null));
        promoted.Weeks.Select(w => w.Forecast).ShouldBe(promoted.Comparison.Model);
    }

    [Fact]
    public async Task Try_a_series_refuses_an_unknown_hub_in_plain_language_needs_its_permission_in_the_database_and_keeps_records_90_days()
    {
        await TrainAsync();
        await using var context = database.CreateContext();
        var unknown = await HandlerFor(context, "Forecasting.Prediction.Try").Handle(new TrySeriesCommand(new PredictionRequest([1, 0, 2], "XYZ")), Ct);
        unknown.Error.Code.ShouldBe("Forecasting.UnknownHub");
        unknown.Error.Description.ShouldContain("does not know a hub with the code 'XYZ'");
        var unknownCategory = await HandlerFor(context, "Forecasting.Prediction.Try").Handle(new TrySeriesCommand(new PredictionRequest([1, 0, 2], null, "NOPE")), Ct);
        unknownCategory.Error.Code.ShouldBe("Forecasting.UnknownCategory");

        // The API checks the permission; the database checks it again when the call is recorded (SS301).
        await using var withoutPermission = database.CreateContext();
        var refused = await Should.ThrowAsync<PostgresException>(() =>
            HandlerFor(withoutPermission, "Forecasting.Run.Start").Handle(new TrySeriesCommand(new PredictionRequest([1, 0, 2])), Ct));
        refused.SqlState.ShouldBe("SS301");
        (await database.ScalarAsync<long>("SELECT count(*) FROM forecast.prediction_try")).ShouldBe(0L, "nothing is recorded without the permission");

        // The retention: never less than 90 days, whatever the caller asks.
        await database.ExecuteAsync(
            """
            INSERT INTO forecast.prediction_try (user_id, tried_at, weeks, demand_class_code, method, model_compared)
            VALUES (gen_random_uuid(), now() - interval '91 days', 3, 'LUMPY', 'tsb', true),
                   (gen_random_uuid(), now() - interval '60 days', 3, 'LUMPY', 'tsb', true);
            """);
        (await database.ScalarAsync<int>("SELECT forecast.purge_prediction_tries(30)")).ShouldBe(1);
        (await database.ScalarAsync<long>("SELECT count(*) FROM forecast.prediction_try")).ShouldBe(1L, "the call of 60 days ago is kept");
    }

    [Fact]
    public async Task A_run_with_a_snapshot_proposes_transfers_and_purchases_expires_older_proposals_and_explains_each()
    {
        await TrainAsync();
        await database.ExecuteAsync(
            """
            INSERT INTO forecast.route_copy (from_warehouse_id, to_warehouse_id, distance_km, transit_hours, transport_cost_eur)
            VALUES (91, 92, 120, 8, 30), (92, 91, 120, 30, 30);
            INSERT INTO forecast.primary_supplier_copy (part_id, supplier_id, lead_time_days, source_occurred_at, moq, pack_size, unit_price, currency_code)
            VALUES (-9003, 77, 14, now(), 10, 5, 2.50, 'EUR');
            """);
        var snapshot = await database.ScalarAsync<long>(
            """
            INSERT INTO forecast.planning_snapshot (as_of, horizon_weeks, is_backtest, expected_hubs, status, requested_at, finished_at)
            VALUES (@now, 11, false, ARRAY[91, 92]::smallint[], 'complete', @now, @now) RETURNING id
            """,
            ("now", Now));
        // Hub TA holds plenty of -9005 and TB none: a transfer over the 8-hour route. -9003 has stock nowhere: a purchase from
        // supplier 77 (MOQ 10, packs of 5); -9004 has no supplier: flagged.
        await database.ExecuteAsync(
            """
            INSERT INTO forecast.snapshot_stock_input (snapshot_id, warehouse_id, part_id, available_qty, in_transit_qty, safety_stock_qty, levels_set_by_planner)
            VALUES (@s, 91, -9005, 200, 0, 0, false), (@s, 92, -9005, 0, 0, 0, false);
            """,
            ("s", snapshot));

        var first = await NewRunAsync();
        var result = await ComputeAsync(first, snapshot);

        await using var context = database.CreateContext();
        var proposals = await context.Set<Recommendation>().AsNoTracking().Where(r => r.ForecastRunId == first).ToListAsync(Ct);
        var counts = result.Recommendations.ShouldNotBeNull();
        (counts.Transfers + counts.Purchases + counts.NoSupplier).ShouldBe(proposals.Count);
        var transfer = proposals.Single(r => r.WarehouseId == 92 && r.PartId == -9005);
        (transfer.Kind, transfer.DonorWarehouseId, transfer.TransitHours, transfer.EstimatedCostEur).ShouldBe((RecommendationKind.Transfer, (short?)91, (decimal?)8m, (decimal?)30m));
        transfer.RecommendedQty.ShouldBe(transfer.ShortageQty!.Value, "TA's surplus covers the whole shortage");
        var purchase = proposals.Single(r => r.WarehouseId == 91 && r.PartId == -9003);
        (purchase.Kind, purchase.SupplierId, purchase.NoSupplier, purchase.UnitPriceEur).ShouldBe((RecommendationKind.Purchase, (int?)77, false, (decimal?)2.5m));
        (purchase.RecommendedQty >= 10 && purchase.RecommendedQty % 5 == 0).ShouldBeTrue("at least the MOQ, in whole packs");
        purchase.EstimatedCostEur.ShouldBe(purchase.RecommendedQty * 2.5m);
        var flagged = proposals.Single(r => r.WarehouseId == 91 && r.PartId == -9004);
        (flagged.NoSupplier, flagged.SupplierId).ShouldBe((true, (int?)null));
        proposals.ShouldAllBe(r => r.Status == RecommendationStatus.Open && r.NetPositionQty < 0);

        // The explanation, from Forecasting's own tables.
        var explanation = (await new RecommendationExplanationQueryHandler(context).Handle(new GetRecommendationExplanationQuery(transfer.Id), Ct)).Value;
        explanation.Drivers.Select(d => d.Code).ShouldBe(["a", "b", "c", "d"]);
        explanation.NetPosition.ShouldBe(explanation.Available + explanation.InTransit - explanation.TotalRequirement);
        (explanation.Kind, explanation.Hub, explanation.Source.DonorHub, explanation.Source.TransitHours).ShouldBe(("Transfer", "TB", "TA", (decimal?)8m));
        explanation.Forecast.Count.ShouldBe(await database.ScalarAsync<short>("SELECT horizon_weeks FROM forecast.planning_policy"));
        explanation.Policy.ShouldNotBeNull().LeadTimeSource.ShouldNotBeNullOrEmpty();
        explanation.Method.Method.ShouldNotBeNull();
        explanation.History.ShouldNotBeEmpty();
        (await new RecommendationExplanationQueryHandler(context).Handle(new GetRecommendationExplanationQuery(-1), Ct)).Error
            .ShouldBe(RecommendationExplanationQueryHandler.NotFound);

        // A newer run covering the same hubs and parts expires the open proposals of the first.
        var second = await NewRunAsync();
        var again = await ComputeAsync(second, snapshot);
        again.Recommendations!.Expired.ShouldBe(proposals.Count);
        (await database.ScalarAsync<long>("SELECT count(*) FROM forecast.recommendation WHERE forecast_run_id = @r AND status = 'expired'", ("r", first)))
            .ShouldBe(proposals.Count);
    }

    private static readonly Guid User = new("00000000-0000-0000-0000-00000000f8d2");

    /// <summary>The handler on a context whose session carries the user and one permission, as the EF interceptor sets them.</summary>
    private static TrySeriesHandler HandlerFor(ForecastingDbContext context, string permission)
    {
        context.Database.OpenConnection();
        context.Database.ExecuteSqlRaw(
            "SELECT set_config('app.user_id', {0}, false), set_config('app.user_permissions', {1}, false)", User.ToString(), permission);
        return new TrySeriesHandler(
            new PredictionTryStore(context, new DatabaseModelStore(context), NullLogger<PredictionTryStore>.Instance),
            new FakeTimeProvider(Now), NullLogger<TrySeriesHandler>.Instance);
    }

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
