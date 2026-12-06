using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using NpgsqlTypes;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Domain.LeadTimes;
using SmartSpare.Modules.Forecasting.Domain.Planning;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Runs;

/// <summary>The phases of a forecast run in milliseconds (NFR02, STAGE_8_PLAN 7).</summary>
internal sealed record RunTimings(double ReadMs, double FeaturesMs, double InferenceMs, double PlanMs, double WriteMs)
{
    public double TotalMs => ReadMs + FeaturesMs + InferenceMs + PlanMs + WriteMs;
}

/// <summary>
/// What a run produced: the series forecast, the hub x part rows written, the series the model served, the series skipped and
/// the issues recorded (STAGE_8_PLAN 15.8), whether the model file was unavailable, and the timings.
/// </summary>
internal sealed record ComputationResult(
    int SeriesCount, int PartCount, int ModelServed, RunTimings Timings, int Skipped = 0, int Issues = 0, bool ModelUnavailable = false,
    RecommendationCounts? Recommendations = null);

/// <summary>
/// The computation of a forecast run (STAGE_8_PLAN 5.1-5.2, ADR 0034 decision 7 and amendment 6), timed per phase:
/// <list type="number">
/// <item><b>read</b>: the series of the 104 weeks before the run's week from Forecasting's copies, the latest training's serving
/// decisions, the parts of each series with their 52-week shares, the planning snapshot's maintenance and planner levels, the
/// lead times and the planning policy;</item>
/// <item><b>check</b>, part of read: a series with invalid or unknown input is skipped and listed in <c>forecast.run_issue</c>
/// with a code (<see cref="RunInputCheck"/>, STAGE_8_PLAN 15.8);</item>
/// <item><b>features</b> and <b>inference</b>: the model forecasts the series it serves in one batch (only in classes whose served
/// policy passed the gate), the history features built once per series (15.4); every other series is forecast by its served
/// baseline. A missing or corrupt model file never stops the run: the series it would serve take their best baseline, and the
/// run records it (MODEL_UNAVAILABLE);</item>
/// <item><b>plan</b>: <see cref="RunPlanner"/> splits each series to its parts and computes the interval, safety stock and reorder
/// point;</item>
/// <item><b>write</b>: <c>demand_forecast</c> and <c>series_plan</c> by binary COPY, and the run's timings.</item>
/// </list>
/// The run's lifecycle (claim, lease, status) is the caller's; this only computes and writes the run's rows.
/// </summary>
internal sealed partial class ForecastComputation(
    ForecastingDbContext db, IModelStore store, ILeadTimes leadTimes, ForecastingMetrics metrics, ILogger<ForecastComputation> logger)
{
    /// <summary>The training's direct horizon: the model forecasts weeks 1-12 from the last week of history.</summary>
    private const int ModelHorizon = 12;

    public async Task<ComputationResult> ComputeAsync(long runId, long? snapshotId, DateTimeOffset asOf, CancellationToken cancellationToken)
    {
        var phase = Stopwatch.StartNew();
        var window = TrainingWindow.EndingBefore(asOf);
        var firstWeek = window.WeekStart(window.Weeks);
        var policy = await db.Set<PlanningPolicy>().AsNoTracking().SingleAsync(cancellationToken).ConfigureAwait(false);
        var horizon = (int)policy.HorizonWeeks;
        var serving = await RunServing.LoadAsync(db, cancellationToken).ConfigureAwait(false)
                      ?? throw new RunRefusedException("No training has stored its results yet: run the training (forecasting.train) before the first forecast run.");
        var data = await TrainingData.LoadAsync(db, window, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<IReadOnlyList<double>> values = [.. data.Select(s => (IReadOnlyList<double>)s.Weekly)];
        var classes = values.Select(v => DemandClassifier.Classify(v).Class ?? DemandClass.Intermittent).ToList();
        var members = await MembersAsync(window, cancellationToken).ConfigureAwait(false);
        var maintenance = snapshotId is { } sid ? await MaintenanceAsync(sid, firstWeek, horizon, cancellationToken).ConfigureAwait(false) : [];
        var plannerLevels = snapshotId is { } s2 ? await PlannerLevelsAsync(s2, cancellationToken).ConfigureAwait(false) : [];
        var partIds = members.Values.SelectMany(m => m.Select(x => x.PartId)).Concat(maintenance.Keys.Select(k => k.PartId)).Distinct().ToList();
        var leads = await leadTimes.ForPartsAsync(partIds, cancellationToken).ConfigureAwait(false);
        var served = data.Select((s, i) => serving.For(s.WarehouseId, s.GroupId, classes[i])).ToList();

        // The input check (15.8): a series with invalid or unknown input is skipped and listed, never forecast.
        var seriesInputs = data.Select(s => new RunSeriesInput(s.WarehouseId, s.GroupId, s.Weekly,
            (members.GetValueOrDefault((s.WarehouseId, s.GroupId)) ?? []).Select(m => m.PartId).ToList())).ToList();
        var knownParts = await CopyState.PartsAsync(db, [.. seriesInputs.SelectMany(s => s.Members.Append(s.GroupId)).Distinct()], cancellationToken).ConfigureAwait(false);
        var findings = RunInputCheck.Check(seriesInputs, await CopyState.HubsAsync(db, cancellationToken).ConfigureAwait(false), knownParts);
        var issues = findings.Issues.ToList();
        var revisions = await CopyState.RevisionsAsync(db, cancellationToken).ConfigureAwait(false);
        var hubCount = data.Select(s => s.WarehouseId).Distinct().Count();
        LogInputs(runId, window.FirstWeek, window.Weeks, data.Count, hubCount, partIds.Count, snapshotId,
            serving.TrainingVersionId, revisions.DemandKeyRevision, revisions.DemandWeeksAppliedAt, findings.Skipped.Count);
        var readMs = Lap(phase);

        // The model forecasts every series it serves in one batch; its features need every series (peer demand).
        var modelIndexes = served.Select((s, i) => (s, i)).Where(x => MethodChoices.UsesModel(x.s.Method) && !findings.Skipped.Contains(x.i)).Select(x => x.i).ToList();
        var model = new Dictionary<int, double[]>();
        double featuresMs = 0, inferenceMs = 0;
        var modelUnavailable = false;
        if (modelIndexes.Count > 0)
        {
            var settings = await ModelSettingsAsync(db, serving.TrainingVersionId, cancellationToken).ConfigureAwait(false);
            var calendar = await TrainingData.LoadCalendarAsync(db, cancellationToken).ConfigureAwait(false);
            var contexts = ModelTrainer.Contexts(data, values, [.. classes.Select(c => (DemandClass?)c)], window, calendar, settings.Features);
            var rows = modelIndexes.SelectMany(i => FeatureBuilder.ForecastRows(i, values[i], contexts[i], window.Weeks, ModelHorizon, BacktestDesign.Weekly.SeasonalPeriod)).ToList();
            featuresMs = Lap(phase);
            if (await LoadModelAsync(serving.TrainingVersionId, cancellationToken).ConfigureAwait(false) is { } content)
            {
                var predictions = FastTreeModel.Predict(content, rows);
                for (var k = 0; k < modelIndexes.Count; k++)
                {
                    model[modelIndexes[k]] = [.. predictions.Skip(k * ModelHorizon).Take(ModelHorizon).Select(p => Math.Max(0, (double)p))];
                }
            }
            else
            {
                // A missing or corrupt model file (15.8): each series the model would serve takes its best baseline.
                modelUnavailable = true;
                foreach (var i in modelIndexes)
                {
                    served[i] = serving.Fallback(data[i].WarehouseId, data[i].GroupId, classes[i]);
                }

                issues.AddRange(modelIndexes.GroupBy(i => classes[i]).OrderBy(g => g.Key).Select(g => new RunIssue(RunIssueCode.ModelUnavailable, null, null, null,
                    string.Create(CultureInfo.InvariantCulture,
                        $"The model file of version {serving.TrainingVersionId} is missing or fails its hash check: {g.Count()} {DemandClassifier.Code(g.Key).ToLowerInvariant()} series took their best baseline. Run the training again."))));
            }

            inferenceMs = Lap(phase);
        }

        var planned = new List<(short WarehouseId, PlannedPart Part)>();
        var covered = new HashSet<(short, long)>();
        for (var i = 0; i < data.Count; i++)
        {
            if (findings.Skipped.Contains(i))
            {
                continue;
            }

            var forecast = ForecastMethods.Served(served[i].Method, values[i], horizon, model.GetValueOrDefault(i));
            var parts = members.GetValueOrDefault((data[i].WarehouseId, data[i].GroupId)) ?? [];
            var inputs = parts.Select(p => Inputs(data[i].WarehouseId, p.PartId, p.Share, maintenance, plannerLevels, leads, horizon)).ToList();
            var series = new ServedSeries(data[i].WarehouseId, data[i].GroupId, classes[i], served[i].Method, parts.Count > 1 || parts.Any(p => p.PartId != data[i].GroupId),
                forecast, served[i].Sigma, served[i].Quantiles);
            foreach (var part in RunPlanner.Plan(series, inputs, (double)policy.ServiceLevel, policy.ReviewWeeks))
            {
                planned.Add((data[i].WarehouseId, part));
                covered.Add((data[i].WarehouseId, part.Plan.PartId));
            }
        }

        foreach (var key in maintenance.Keys.Where(k => !covered.Contains((k.WarehouseId, k.PartId))))
        {
            var inputs = Inputs(key.WarehouseId, key.PartId, 1, maintenance, plannerLevels, leads, horizon);
            planned.Add((key.WarehouseId, RunPlanner.MaintenanceOnly(inputs, horizon, (double)policy.ServiceLevel, policy.ReviewWeeks)));
        }

        var planMs = Lap(phase);
        await WriteAsync(runId, firstWeek, planned, policy, cancellationToken).ConfigureAwait(false);
        await WriteIssuesAsync(runId, issues, cancellationToken).ConfigureAwait(false);

        // The recommendations (STAGE_8_PLAN 5.3, 8h) need the run's stock positions: only a run with a planning snapshot has them.
        var recommendations = snapshotId is { } stockSnapshot
            ? await new RecommendationWriter(db).WriteAsync(runId, stockSnapshot, cancellationToken).ConfigureAwait(false)
            : RecommendationCounts.None;
        var writeMs = Lap(phase);
        var timings = new RunTimings(readMs, featuresMs, inferenceMs, planMs, writeMs);
        var forecastCount = data.Count - findings.Skipped.Count;
        var modelServed = modelUnavailable ? 0 : modelIndexes.Count;
        await db.Database.ExecuteSqlRawAsync(
            "UPDATE forecast.forecast_run SET timings = @timings::jsonb, series_count = @series, planning_snapshot_id = @snapshot, first_week = @first, model_version_id = @version WHERE id = @id",
            [
                new NpgsqlParameter<string>("timings", JsonSerializer.Serialize(timings)),
                new NpgsqlParameter<int>("series", forecastCount),
                new NpgsqlParameter("snapshot", (object?)snapshotId ?? DBNull.Value),
                new NpgsqlParameter<DateOnly>("first", firstWeek),
                new NpgsqlParameter<int>("version", serving.TrainingVersionId),
                new NpgsqlParameter<long>("id", runId),
            ],
            cancellationToken).ConfigureAwait(false);
        metrics.Record(timings);
        foreach (var issue in issues)
        {
            LogIssue(runId, RunInputCheck.Code(issue.Code), issue.WarehouseId, issue.PartId, issue.GroupId, issue.Detail);
        }

        var weeklyForecasts = planned.Sum(p => p.Part.Weeks.Count);
        LogOutputs(runId, forecastCount, planned.Count, weeklyForecasts, modelServed, findings.Skipped.Count, issues.Count, modelUnavailable,
            timings.ReadMs, timings.FeaturesMs, timings.InferenceMs, timings.PlanMs, timings.WriteMs, timings.TotalMs);
        LogRecommendations(runId, recommendations.Transfers, recommendations.Purchases, recommendations.NoSupplier, recommendations.Expired);
        return new ComputationResult(forecastCount, planned.Count, modelServed, timings, findings.Skipped.Count, issues.Count, modelUnavailable, recommendations);
    }

    /// <summary>The model file of the training, or null when it is missing or fails its hash check (logged; the run falls back).</summary>
    private async Task<byte[]?> LoadModelAsync(int versionId, CancellationToken cancellationToken)
    {
        try
        {
            return await store.LoadAsync(versionId, cancellationToken).ConfigureAwait(false);
        }
        catch (ModelArtifactException unavailable)
        {
            LogModelUnavailable(unavailable, versionId);
            return null;
        }
    }

    private async Task WriteIssuesAsync(long runId, List<RunIssue> issues, CancellationToken cancellationToken)
    {
        if (issues.Count == 0)
        {
            return;
        }

        db.AddRange(issues.Select((issue, k) => new RunIssueRow
        {
            ForecastRunId = runId,
            IssueNo = k + 1,
            Code = RunInputCheck.Code(issue.Code),
            WarehouseId = issue.WarehouseId,
            PartId = issue.PartId,
            GroupId = issue.GroupId,
            Detail = issue.Detail.Length <= 500 ? issue.Detail : issue.Detail[..500],
        }));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static PartInputs Inputs(
        short warehouseId, long partId, double share, Dictionary<(short WarehouseId, long PartId), double[]> maintenance,
        Dictionary<(short, long), double> plannerLevels, IReadOnlyDictionary<long, LeadTime> leads, int horizon)
    {
        var lead = leads.GetValueOrDefault(partId);
        return new PartInputs(partId, share, maintenance.GetValueOrDefault((warehouseId, partId)) ?? new double[horizon],
            lead is null ? 0 : lead.Days / 7.0, SourceOf(lead), plannerLevels.TryGetValue((warehouseId, partId), out var level) ? level : null);
    }

    /// <summary>Where a lead time came from, as series_plan stores it.</summary>
    private static string SourceOf(LeadTime? lead)
    {
        if (lead is null)
        {
            return "none";
        }

        return lead.Source == LeadTimeSource.PrimarySupplier ? "supplier" : "default";
    }

    /// <summary>The parts of each hub x demand key with demand in the window, and their shares of its last 52 weeks (ADR 0027).</summary>
    private async Task<Dictionary<(short WarehouseId, long GroupId), List<(long PartId, double Share)>>> MembersAsync(TrainingWindow window, CancellationToken cancellationToken)
    {
        var rows = await db.Database.SqlQueryRaw<MemberRow>(
                """
                SELECT c.warehouse_id, c.part_id, coalesce(k.group_id, c.part_id) AS group_id,
                       sum(CASE WHEN c.week_start >= @recent THEN (c.sale_qty + c.repair_qty) * coalesce(k.factor, 1) ELSE 0 END)::float8 AS recent
                FROM forecast.demand_week_copy c
                LEFT JOIN forecast.demand_key_copy k ON k.part_id = c.part_id
                WHERE c.week_start >= @first AND c.week_start < @first + 7 * @weeks
                GROUP BY 1, 2, 3
                HAVING sum(c.sale_qty + c.repair_qty) > 0
                ORDER BY 1, 3, 2
                """,
                new NpgsqlParameter<DateOnly>("first", window.FirstWeek), new NpgsqlParameter<int>("weeks", window.Weeks),
                new NpgsqlParameter<DateOnly>("recent", window.WeekStart(window.Weeks - Pooling.ShareWindow)))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.GroupBy(r => (r.WarehouseId, r.GroupId)).ToDictionary(g => g.Key, g =>
        {
            var total = g.Sum(r => r.Recent);
            var stocked = g.Any(r => r.PartId == g.Key.GroupId) ? g.Key.GroupId : g.Min(r => r.PartId);
            return g.Select(r => (r.PartId, Share(r.Recent, total, r.PartId == stocked))).ToList();
        });
    }

    /// <summary>A part's share of its series: its share of the last 52 weeks, or all of it for the stocked part when none sold.</summary>
    private static double Share(double recent, double total, bool stocked)
    {
        if (total > 0)
        {
            return recent / total;
        }

        return stocked ? 1.0 : 0.0;
    }

    /// <summary>The snapshot's maintenance demand per hub x part and run week.</summary>
    private async Task<Dictionary<(short WarehouseId, long PartId), double[]>> MaintenanceAsync(long snapshotId, DateOnly firstWeek, int horizon, CancellationToken cancellationToken)
    {
        var rows = await db.Set<SnapshotMaintenanceInput>().AsNoTracking()
            .Where(m => m.SnapshotId == snapshotId && m.WeekStart >= firstWeek && m.WeekStart < firstWeek.AddDays(7 * horizon))
            .Select(m => new { m.WarehouseId, m.PartId, m.WeekStart, m.Quantity })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var result = new Dictionary<(short, long), double[]>();
        foreach (var row in rows)
        {
            if (!result.TryGetValue((row.WarehouseId, row.PartId), out var weeks))
            {
                result[(row.WarehouseId, row.PartId)] = weeks = new double[horizon];
            }

            weeks[(row.WeekStart.DayNumber - firstWeek.DayNumber) / 7] += (double)row.Quantity;
        }

        return result;
    }

    /// <summary>The safety stock a planner set ("set by planner", STAGE_8_PLAN 14.2), per hub x part, as captured by the snapshot.</summary>
    private async Task<Dictionary<(short, long), double>> PlannerLevelsAsync(long snapshotId, CancellationToken cancellationToken) =>
        await db.Set<SnapshotStockInput>().AsNoTracking().Where(s => s.SnapshotId == snapshotId && s.LevelsSetByPlanner)
            .ToDictionaryAsync(s => (s.WarehouseId, s.PartId), s => (double)s.SafetyStockQty, cancellationToken).ConfigureAwait(false);

    /// <summary>The hyperparameters and feature groups the training's model was trained with.</summary>
    internal static async Task<FastTreeSettings> ModelSettingsAsync(ForecastingDbContext db, int versionId, CancellationToken cancellationToken)
    {
        var json = await db.Set<MlModelVersion>().AsNoTracking().Where(v => v.Id == versionId).Select(v => v.Hyperparameters).SingleAsync(cancellationToken).ConfigureAwait(false);
        return (json is null ? null : JsonSerializer.Deserialize<FastTreeSettings>(json)) ?? FastTreeSettings.Chosen;
    }

    private async Task WriteAsync(long runId, DateOnly firstWeek, List<(short WarehouseId, PlannedPart Part)> planned, PlanningPolicy policy, CancellationToken cancellationToken)
    {
        await db.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        var connection = (NpgsqlConnection)db.Database.GetDbConnection();
        await using (var forecasts = await connection.BeginBinaryImportAsync(
                         "COPY forecast.demand_forecast (forecast_run_id, warehouse_id, part_id, week_start, forecast_qty, base_qty, maintenance_qty, lower_qty, upper_qty) FROM STDIN (FORMAT BINARY)",
                         cancellationToken).ConfigureAwait(false))
        {
            foreach (var (warehouseId, part) in planned)
            {
                foreach (var week in part.Weeks)
                {
                    await forecasts.StartRowAsync(cancellationToken).ConfigureAwait(false);
                    await forecasts.WriteAsync(runId, NpgsqlDbType.Bigint, cancellationToken).ConfigureAwait(false);
                    await forecasts.WriteAsync(warehouseId, NpgsqlDbType.Smallint, cancellationToken).ConfigureAwait(false);
                    await forecasts.WriteAsync(week.PartId, NpgsqlDbType.Bigint, cancellationToken).ConfigureAwait(false);
                    await forecasts.WriteAsync(firstWeek.AddDays(7 * week.Week), NpgsqlDbType.Date, cancellationToken).ConfigureAwait(false);
                    await forecasts.WriteAsync(Qty(week.Total), NpgsqlDbType.Numeric, cancellationToken).ConfigureAwait(false);
                    await forecasts.WriteAsync(Qty(week.Base), NpgsqlDbType.Numeric, cancellationToken).ConfigureAwait(false);
                    await forecasts.WriteAsync(Qty(week.Maintenance), NpgsqlDbType.Numeric, cancellationToken).ConfigureAwait(false);
                    await forecasts.WriteAsync(Qty(week.Lower), NpgsqlDbType.Numeric, cancellationToken).ConfigureAwait(false);
                    await forecasts.WriteAsync(Qty(week.Upper), NpgsqlDbType.Numeric, cancellationToken).ConfigureAwait(false);
                }
            }

            await forecasts.CompleteAsync(cancellationToken).ConfigureAwait(false);
        }

        await using var plans = await connection.BeginBinaryImportAsync(
            """
            COPY forecast.series_plan (forecast_run_id, warehouse_id, part_id, group_id, pooled, method, demand_class_code, mean_weekly_demand, sigma,
                                       lead_time_weeks, lead_time_source, z, review_weeks, safety_stock_qty, safety_stock_source, reorder_point_qty,
                                       base_over_review, maintenance_over_cover, lead_time_buffer)
            FROM STDIN (FORMAT BINARY)
            """,
            cancellationToken).ConfigureAwait(false);
        foreach (var (warehouseId, part) in planned)
        {
            var p = part.Plan;
            var f = p.Figures;
            await plans.StartRowAsync(cancellationToken).ConfigureAwait(false);
            await plans.WriteAsync(runId, NpgsqlDbType.Bigint, cancellationToken).ConfigureAwait(false);
            await plans.WriteAsync(warehouseId, NpgsqlDbType.Smallint, cancellationToken).ConfigureAwait(false);
            await plans.WriteAsync(p.PartId, NpgsqlDbType.Bigint, cancellationToken).ConfigureAwait(false);
            await WriteNullableAsync(plans, p.GroupId, NpgsqlDbType.Bigint, cancellationToken).ConfigureAwait(false);
            await plans.WriteAsync(p.Pooled, NpgsqlDbType.Boolean, cancellationToken).ConfigureAwait(false);
            await WriteNullableAsync(plans, p.Method is { } m ? Name(ModelTrainer.ToStored(m)) : null, NpgsqlDbType.Text, cancellationToken).ConfigureAwait(false);
            await WriteNullableAsync(plans, p.Class is { } c ? DemandClassifier.Code(c) : null, NpgsqlDbType.Text, cancellationToken).ConfigureAwait(false);
            await plans.WriteAsync(Qty(f.MeanWeeklyDemand), NpgsqlDbType.Numeric, cancellationToken).ConfigureAwait(false);
            await plans.WriteAsync(Qty(p.Sigma), NpgsqlDbType.Numeric, cancellationToken).ConfigureAwait(false);
            await plans.WriteAsync(Qty(p.LeadTimeWeeks), NpgsqlDbType.Numeric, cancellationToken).ConfigureAwait(false);
            await plans.WriteAsync(p.LeadTimeSource, NpgsqlDbType.Text, cancellationToken).ConfigureAwait(false);
            await plans.WriteAsync(Math.Round((decimal)f.Z, 3), NpgsqlDbType.Numeric, cancellationToken).ConfigureAwait(false);
            await plans.WriteAsync(policy.ReviewWeeks, NpgsqlDbType.Smallint, cancellationToken).ConfigureAwait(false);
            await plans.WriteAsync(Qty(f.SafetyStock), NpgsqlDbType.Numeric, cancellationToken).ConfigureAwait(false);
            await plans.WriteAsync(f.SafetyStockSource == SafetyStockSource.Planner ? "planner" : "computed", NpgsqlDbType.Text, cancellationToken).ConfigureAwait(false);
            await plans.WriteAsync(Qty(f.ReorderPoint), NpgsqlDbType.Numeric, cancellationToken).ConfigureAwait(false);
            await plans.WriteAsync(Qty(f.BaseOverReview), NpgsqlDbType.Numeric, cancellationToken).ConfigureAwait(false);
            await plans.WriteAsync(Qty(f.MaintenanceOverCover), NpgsqlDbType.Numeric, cancellationToken).ConfigureAwait(false);
            await plans.WriteAsync(Qty(f.LeadTimeBuffer), NpgsqlDbType.Numeric, cancellationToken).ConfigureAwait(false);
        }

        await plans.CompleteAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task WriteNullableAsync<T>(NpgsqlBinaryImporter importer, T? value, NpgsqlDbType type, CancellationToken cancellationToken)
    {
        if (value is null)
        {
            await importer.WriteNullAsync(cancellationToken).ConfigureAwait(false);
        }
        else
        {
            await importer.WriteAsync(value, type, cancellationToken).ConfigureAwait(false);
        }
    }

    private static decimal Qty(double value) => Math.Round((decimal)Math.Max(0, value), 3);

    /// <summary>The stored name of a method (<c>forecast.forecast_method</c>).</summary>
    internal static string Name(ForecastMethod method) => method == ForecastMethod.TsbFasttree ? "tsb_fasttree" : method.ToString().ToLowerInvariant();

    private static double Lap(Stopwatch watch)
    {
        var ms = watch.Elapsed.TotalMilliseconds;
        watch.Restart();
        return Math.Round(ms, 1);
    }

    // The structured records of 15.8: one for the run's inputs and one for its outputs; the properties are the record.
    [LoggerMessage(EventId = 8101, Level = LogLevel.Information,
        Message = "Forecast run {RunId} inputs: {Weeks} weeks from {FirstWeek}, {Series} series at {Hubs} hubs, {Parts} parts, snapshot {SnapshotId}, training version {ModelVersionId}, demand-key revision {DemandKeyRevision}, demand weeks applied until {DemandWeeksAppliedAt}, {Skipped} series skipped by the input check.")]
    private partial void LogInputs(long runId, DateOnly firstWeek, int weeks, int series, int hubs, int parts, long? snapshotId, int modelVersionId,
        long demandKeyRevision, DateTimeOffset? demandWeeksAppliedAt, int skipped);

    [LoggerMessage(EventId = 8102, Level = LogLevel.Information,
        Message = "Forecast run {RunId} outputs: {Series} series forecast, {Plans} hub x part plans, {Forecasts} weekly forecasts, {ModelServed} served by the model, {Skipped} skipped, {Issues} issues, model unavailable {ModelUnavailable}; read {ReadMs} ms, features {FeaturesMs} ms, inference {InferenceMs} ms, plan {PlanMs} ms, write {WriteMs} ms, total {TotalMs} ms.")]
    private partial void LogOutputs(long runId, int series, int plans, int forecasts, int modelServed, int skipped, int issues, bool modelUnavailable,
        double readMs, double featuresMs, double inferenceMs, double planMs, double writeMs, double totalMs);

    [LoggerMessage(EventId = 8103, Level = LogLevel.Warning,
        Message = "Forecast run {RunId} issue {Code} at hub {WarehouseId}, part {PartId}, demand key {GroupId}: {Detail}")]
    private partial void LogIssue(long runId, string code, short? warehouseId, long? partId, long? groupId, string detail);

    [LoggerMessage(EventId = 8105, Level = LogLevel.Information,
        Message = "Forecast run {RunId} recommendations: {Transfers} transfers, {Purchases} purchases, {NoSupplier} without a supplier; {Expired} open proposals of earlier runs expired.")]
    private partial void LogRecommendations(long runId, int transfers, int purchases, int noSupplier, int expired);

    [LoggerMessage(EventId = 8104, Level = LogLevel.Error,
        Message = "The model file of training version {ModelVersionId} is unavailable; the series it would serve take their best baseline.")]
    private partial void LogModelUnavailable(Exception exception, int modelVersionId);

    internal sealed record MemberRow(short WarehouseId, long PartId, long GroupId, double Recent);
}
