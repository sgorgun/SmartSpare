using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;
using SmartSpare.Modules.Forecasting.Infrastructure.Tracking;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Ml;

/// <summary>
/// The version a training registered for one demand class, and whether <c>promote_policy</c> made it active: the class's served
/// per-series policy passed the gate (ADR 0034 amendment 6).
/// </summary>
internal sealed record ClassTraining(DemandClass Class, int ModelVersionId, int SeriesCount, double? ValidationRmsse, bool Promoted);

/// <summary>
/// What a training did: one version per demand class, the model's hash, the series, the time it took, the training data's hash and
/// the permutation importance per class.
/// </summary>
internal sealed record TrainingOutcome(
    IReadOnlyList<ClassTraining> Classes, string ModelSha256, int SeriesCount, TimeSpan Duration, string DataSha256,
    IReadOnlyDictionary<DemandClass, List<FeatureScore>> Importance,
    IReadOnlyDictionary<DemandClass, List<FeatureScore>> GroupImportance,
    PolicyEvaluation Policy,
    IReadOnlyDictionary<int, EnsembleStats>? TreesPerOrigin = null,
    BacktestEvidence? Backtest = null);

/// <summary>
/// The training's backtest as it was scored: every series with its forecasts at every origin, its values and the design with its
/// unscored weeks, so the final test (STAGE_8_PLAN 15.17, ADR 0034 amendment 9) can score the stored choices on the test origins
/// without training again. Only the evaluation job reads it.
/// </summary>
internal sealed record BacktestEvidence(
    IReadOnlyList<SeriesResult> Series, IReadOnlyList<IReadOnlyList<double>> Values, BacktestDesign Design, ExplanationInputs? Explanation = null);

/// <summary>
/// What the local explanation of the evaluation job reads (<see cref="FeatureContributions"/>), read-only: the model of the
/// last validation origin with the rows the permutation importance scores, and the final model with each series' forecast rows
/// from the end of the window. Nothing of it changes the training; only the evaluation job reads it.
/// </summary>
internal sealed record ExplanationInputs(
    byte[] ValidationModel, IReadOnlyList<FeatureVector> ValidationRows, byte[] FinalModel, Func<int, IReadOnlyList<FeatureVector>> FinalRows);

/// <summary>The reproducibility record stored with each version of a training (STAGE_8_PLAN 15.7).</summary>
internal sealed record TrainingRecord(string? GitCommit, string DataSha256, int Seed);

/// <summary>The model's validation RMSSE in one demand class with one set of feature groups (the ablation of STAGE_8_PLAN 15.15).</summary>
internal sealed record AblationScore(FeatureGroups Features, DemandClass Class, int SeriesCount, double Rmsse, double Mase);

/// <summary>The model's validation RMSSE in one demand class with one preprocessing variant (STAGE_8_PLAN 15.12).</summary>
internal sealed record VariantScore(string Variant, DemandClass Class, int SeriesCount, double Rmsse, double Mase);

/// <summary>
/// Trains and evaluates the forecasting model (STAGE_8_PLAN 3.2, 4; ADR 0034 decisions 3–4 and amendments 3–4):
/// <list type="number">
/// <item>reads the series from Forecasting's copies (<see cref="TrainingData"/>) and classifies them;</item>
/// <item>backtests the eight baselines and the model on the rolling origins: the model is retrained at every origin on the
/// periods before it, single-threaded and seeded, and forecasts every series in one batch;</item>
/// <item>chooses per series on the validation origins (a short series takes its class's best) and summarises per class;</item>
/// <item>trains the final model on every week;</item>
/// <item>in one transaction stores, per demand class, a model version with the model file, the benchmark rows of validation
/// and test, the series' choices and fallbacks, and the served policy's score on the nested origins; then lets the gate decide per
/// class on that policy (<c>promote_policy</c>, ADR 0034 amendment 6) and applies the
/// retention rule (the active model, pinned ones and the last five per class keep their file);</item>
/// <item>mirrors the training to the experiment tracker (STAGE_8_PLAN 15.2; MLflow where configured, which never fails it).</item>
/// </list>
/// </summary>
internal sealed partial class ModelTrainer(
    ForecastingDbContext db,
    EfUnitOfWork<ForecastingDbContext> unitOfWork,
    IModelStore store,
    IExperimentTracker tracker,
    TimeProvider clock,
    ILogger<ModelTrainer> logger)
{
    /// <summary>How many recent candidates per class keep their model file besides the active and pinned ones.</summary>
    public const int RetainedPerClass = 5;

    public static readonly IReadOnlyList<ForecastMethodKind> Methods =
        [.. ForecastMethods.Baselines, ForecastMethodKind.FastTree, ForecastMethodKind.TsbFastTree];

    /// <summary>The ablation's feature sets: all groups, each group left out, and the 8f1b set (STAGE_8_PLAN 15.15).</summary>
    public static readonly IReadOnlyList<FeatureGroups> AblationSets =
    [
        FeatureGroups.All, FeatureGroups.All & ~FeatureGroups.Category, FeatureGroups.All & ~FeatureGroups.Calendar,
        FeatureGroups.All & ~FeatureGroups.PeerDemand, FeatureGroups.None,
    ];

    /// <summary>
    /// The features dropped by the feature-selection variant (STAGE_8_PLAN 15.12), fixed before it was measured: every feature
    /// whose permutation importance on the recorded validation rows (`importance.csv`), averaged over the classes weighted by
    /// their series as of origin 1, is zero or below.
    /// </summary>
    public static readonly IReadOnlyList<string> LowImportanceFeatures = ["LagSeason", "Lag13", "Lag1", "Brand", "SeasonPhase"];

    /// <summary>The preprocessing variants of 15.12, each against the served model (the ablation's "All" row).</summary>
    public static IReadOnlyList<(string Name, FastTreeSettings Settings)> PreprocessingVariants(FastTreeSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return
        [
            ("categorical splits", settings with { CategoricalSplit = true }),
            ("without the 5 lowest-importance features", settings with { ExcludedFeatures = LowImportanceFeatures }),
        ];
    }

    /// <param name="settings">The hyperparameters and feature groups.</param>
    /// <param name="unscoredWeeks">
    /// Weeks (Mondays) of the window whose errors are not scored at any origin, for any method (ADR 0034 amendment 7 point 3: the
    /// censored go-live weeks of E1, set by the evaluation job only); none for the weekly training.
    /// </param>
    /// <param name="cancellationToken">Cancels the training.</param>
    public async Task<TrainingOutcome> TrainAsync(FastTreeSettings settings, CancellationToken cancellationToken, IReadOnlyCollection<DateOnly>? unscoredWeeks = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var started = Stopwatch.GetTimestamp();
        var startedAt = clock.GetUtcNow();
        var window = TrainingWindow.EndingBefore(startedAt);
        var design = BacktestDesign.Weekly with { Unscored = UnscoredPeriods(window, unscoredWeeks) };
        var data = await TrainingData.LoadAsync(db, window, cancellationToken).ConfigureAwait(false);
        var calendar = await TrainingData.LoadCalendarAsync(db, cancellationToken).ConfigureAwait(false);
        var nonZeroWeeks = data.Sum(s => s.Weekly.Count(x => x > 0));
        var revisions = await CopyState.RevisionsAsync(db, cancellationToken).ConfigureAwait(false);
        var hubCount = data.Select(s => s.WarehouseId).Distinct().Count();
        LogInputs(window.FirstWeek, window.Weeks, data.Count, hubCount, nonZeroWeeks,
            revisions.DemandKeyRevision, revisions.DemandWeeksAppliedAt, settings.Seed);
        if (data.Count == 0)
        {
            throw new InvalidOperationException("No demand in Forecasting's copy for the training window: nothing to train on.");
        }

        IReadOnlyList<IReadOnlyList<double>> values = [.. data.Select(s => (IReadOnlyList<double>)s.Weekly)];
        // The serving class from the whole window (R3) for the final model and what is stored per series; the class as of each
        // origin, from the weeks before it, for the features at that origin and the grouping of what is scored (ADR 0034
        // amendment 7 R1, R2).
        var classes = values.Select(v => DemandClassifier.Classify(v).Class ?? DemandClass.Intermittent).ToList();
        var classesByOrigin = values.Select(v => DemandClassifier.ClassesAt(v, design.Origins)).ToList();
        var originNumber = design.Origins.Select((o, n) => (o, n)).ToDictionary(x => x.o, x => x.n);
        var contexts = Contexts(data, values, [.. classes.Select(c => (DemandClass?)c)], window, calendar, settings.Features);
        List<SeriesContext> ContextsAt(int origin) =>
            Contexts(data, values, [.. classesByOrigin.Select(c => c[originNumber[origin]])], window, calendar, settings.Features);

        var keyRevision = await db.Set<DemandKeyRevision>().AsNoTracking().Select(r => r.Revision).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var dataSha256 = Reproducibility.DataHash(data, window, keyRevision);
        var lastValidation = design.Origins[design.ValidationOrigins - 1];
        var (predictions, validationModel, treesPerOrigin) = BacktestPredictions(values, ContextsAt, design.Origins, design, settings, keep: lastValidation);
        var results = values.Select((v, i) => new SeriesResult(data[i].WarehouseId, data[i].GroupId, classes[i],
            RollingOrigin.Run(v, design, Methods, extra: ModelForecasters(predictions, i, design)), classesByOrigin[i])).ToList();
        results = BacktestSummary.WithClassFallback(results, values, design, Methods);
        var scores = BacktestSummary.ByClass(results, Methods);

        // The gate on the served policy (ADR 0034 amendment 6): chosen on validation origins 1-4, judged on 5-6.
        var policy = PolicyGate.Evaluate(results, values, design, Methods);

        // What a forecast run needs for each serving policy: σ per series and the interval's error quantiles (STAGE_8_PLAN 5.1).
        var uncertainty = new Uncertainty(
            ServingUncertainty.Compute(results, i => results[i].Backtest.Selected ?? policy.Fallbacks[i]),
            ServingUncertainty.Compute(results, i => policy.Fallbacks[i]));

        // Permutation importance on the validation rows of the last validation origin, per demand class (15.3), with that
        // origin's features; grouped like every validation table by the class at the first validation origin (R2), so a series
        // without demand before it is left out.
        var validationContexts = ContextsAt(lastValidation);
        var importanceRows = values.SelectMany((v, i) => results[i].ClassAt(0) is null
            ? []
            : FeatureBuilder.ForecastRows(i, v, validationContexts[i], lastValidation, design.Horizon, design.SeasonalPeriod)).ToList();
        var importance = FeatureImportance.Compute(validationModel!, importanceRows,
            [.. importanceRows.Select(r => values[r.SeriesIndex][r.Time + r.Horizon - 1])], k => results[importanceRows[k].SeriesIndex].ClassAt(0)!.Value, settings.Seed);
        var groupImportance = FeatureImportance.ComputeGroups(validationModel!, importanceRows,
            [.. importanceRows.Select(r => values[r.SeriesIndex][r.Time + r.Horizon - 1])], k => results[importanceRows[k].SeriesIndex].ClassAt(0)!.Value, settings.Seed);

        var final = FastTreeModel.Train(FeatureBuilder.TrainingRows(values, contexts, window.Weeks, design.Horizon, design.SeasonalPeriod, settings.Seed), settings);
        treesPerOrigin[window.Weeks] = final.Ensemble;
        var record = new TrainingRecord(Reproducibility.GitCommit, dataSha256, settings.Seed);
        var versions = await unitOfWork.ExecuteInTransactionAsync(
            ct => StoreAsync(results, scores, policy, uncertainty, importance, record, final, window, design, ct), _ => true, cancellationToken).ConfigureAwait(false);

        var outcome = new List<ClassTraining>();
        foreach (var (demandClass, versionId) in versions)
        {
            var promoted = await PromoteAsync(versionId, cancellationToken).ConfigureAwait(false);
            outcome.Add(new ClassTraining(demandClass, versionId, results.Count(r => r.Class == demandClass),
                scores.FirstOrDefault(s => s.Class == demandClass && s.Method == ForecastMethodKind.FastTree && s.Set == OriginSet.Validation)?.Rmsse, promoted));
        }

        var removed = await ApplyRetentionAsync(cancellationToken).ConfigureAwait(false);
        var duration = Stopwatch.GetElapsedTime(started);
        var promotedCount = outcome.Count(c => c.Promoted);
        var modelChosen = results.Count(r => r.Backtest.Selected is { } m && MethodChoices.UsesModel(m));
        LogOutputs(final.Sha256, dataSha256, final.TrainingRows, final.Ensemble.Trees, outcome.Count, promotedCount, modelChosen, removed, duration.TotalSeconds);

        var choices = results.Where(r => r.Backtest.Selected is not null)
            .Select(r => new MethodChoice(r.Class, r.Backtest.Selected!.Value, r.Backtest.SelectedByClassFallback)).ToList();
        await tracker.TrackAsync(TrainingRun.Build(new TrainingRunInput(settings, window, design, record, final.Sha256, data.Count, outcome, scores,
            BacktestSummary.ByOrigin(results, Methods), MethodChoices.Shares(choices), importance, groupImportance, startedAt, startedAt + duration)),
            cancellationToken).ConfigureAwait(false);
        return new TrainingOutcome(outcome, final.Sha256, data.Count, duration, dataSha256, importance, groupImportance, policy, treesPerOrigin,
            new BacktestEvidence(results, values, design, new ExplanationInputs(validationModel!, importanceRows, final.Content,
                i => FeatureBuilder.ForecastRows(i, values[i], contexts[i], window.Weeks, design.Horizon, design.SeasonalPeriod))));
    }

    /// <summary>The window's period indices of <paramref name="weeks"/>; every week must be a Monday inside the window.</summary>
    internal static List<int> UnscoredPeriods(TrainingWindow window, IReadOnlyCollection<DateOnly>? weeks)
    {
        ArgumentNullException.ThrowIfNull(window);
        var periods = new List<int>();
        foreach (var week in weeks ?? [])
        {
            var days = week.DayNumber - window.FirstWeek.DayNumber;
            if (days % 7 != 0 || days < 0 || days / 7 >= window.Weeks)
            {
                throw new ArgumentException($"The unscored week {week:yyyy-MM-dd} is not a week start inside the training window.", nameof(weeks));
            }

            periods.Add(days / 7);
        }

        return periods;
    }

    /// <summary>
    /// The ablation (STAGE_8_PLAN 15.15): the model's validation scores per demand class with each set of feature groups, on the
    /// validation origins only, so no decision taken from it sees the test origins. Nothing is stored; the CI backtest job
    /// reports it and ML_REPORT.md records it.
    /// </summary>
    public async Task<IReadOnlyList<AblationScore>> AblateAsync(FastTreeSettings settings, IReadOnlyList<FeatureGroups> sets, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(sets);
        var scores = await ValidationScoresAsync([.. sets.Select(f => settings with { Features = f })], cancellationToken).ConfigureAwait(false);
        return [.. scores.SelectMany((list, k) => list.Select(s => new AblationScore(sets[k], s.Class, s.SeriesCount, s.Rmsse, s.Mase)))];
    }

    /// <summary>The preprocessing ablation (STAGE_8_PLAN 15.12): like <see cref="AblateAsync"/>, one row per variant and class.</summary>
    public async Task<IReadOnlyList<VariantScore>> AblateVariantsAsync(IReadOnlyList<(string Name, FastTreeSettings Settings)> variants, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(variants);
        var scores = await ValidationScoresAsync([.. variants.Select(v => v.Settings)], cancellationToken).ConfigureAwait(false);
        return [.. scores.SelectMany((list, k) => list.Select(s => new VariantScore(variants[k].Name, s.Class, s.SeriesCount, s.Rmsse, s.Mase)))];
    }

    /// <summary>The model's validation scores per class for each of <paramref name="variants"/>, on the validation origins only.</summary>
    private async Task<List<IReadOnlyList<MethodScore>>> ValidationScoresAsync(IReadOnlyList<FastTreeSettings> variants, CancellationToken cancellationToken)
    {
        var window = TrainingWindow.EndingBefore(clock.GetUtcNow());
        var design = BacktestDesign.Weekly;
        var validation = design with { Origins = [.. design.Origins.Take(design.ValidationOrigins)] };
        var data = await TrainingData.LoadAsync(db, window, cancellationToken).ConfigureAwait(false);
        var calendar = await TrainingData.LoadCalendarAsync(db, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<IReadOnlyList<double>> values = [.. data.Select(s => (IReadOnlyList<double>)s.Weekly)];
        var classes = values.Select(v => DemandClassifier.Classify(v).Class ?? DemandClass.Intermittent).ToList();
        var classesByOrigin = values.Select(v => DemandClassifier.ClassesAt(v, validation.Origins)).ToList();
        var originNumber = validation.Origins.Select((o, n) => (o, n)).ToDictionary(x => x.o, x => x.n);
        IReadOnlyList<ForecastMethodKind> model = [ForecastMethodKind.FastTree];

        var scores = new List<IReadOnlyList<MethodScore>>();
        foreach (var variant in variants)
        {
            List<SeriesContext> ContextsAt(int origin) =>
                Contexts(data, values, [.. classesByOrigin.Select(c => c[originNumber[origin]])], window, calendar, variant.Features);
            var (predictions, _, _) = BacktestPredictions(values, ContextsAt, validation.Origins, validation, variant);
            var results = values.Select((v, i) => new SeriesResult(data[i].WarehouseId, data[i].GroupId, classes[i],
                RollingOrigin.Run(v, validation, model, extra: ModelForecasters(predictions, i, validation)), classesByOrigin[i])).ToList();
            scores.Add(BacktestSummary.ByClass(results, model));
        }

        return scores;
    }

    /// <summary>
    /// What the model knows of each series with the given feature groups: a group that is off enters as a constant (the
    /// category "ALL", no peers, no calendar), which no tree splits on. A null class (no demand yet at an origin) is "NONE".
    /// </summary>
    internal static List<SeriesContext> Contexts(
        IReadOnlyList<TrainingSeries> data, IReadOnlyList<IReadOnlyList<double>> values, IReadOnlyList<DemandClass?> classes, TrainingWindow window,
        AgroCalendar calendar, FeatureGroups features)
    {
        var peers = features.HasFlag(FeatureGroups.PeerDemand) ? PeerDemand.Build(values, [.. data.Select(s => (s.Hub, s.Category))]) : null;
        return
        [
            .. data.Select((s, i) => new SeriesContext(
                s.Hub, features.HasFlag(FeatureGroups.Category) ? s.Category : "ALL", s.Brand, classes[i], window.FirstSeasonPosition,
                peers?[i], features.HasFlag(FeatureGroups.Calendar) ? calendar : null)),
        ];
    }

    /// <summary>The model and the TSB + model combination as forecasters of one series, from the model's backtest forecasts.</summary>
    internal static Dictionary<ForecastMethodKind, Func<IReadOnlyList<double>, int, double[]>> ModelForecasters(
        Dictionary<(int Series, int Origin), double[]> predictions, int series, BacktestDesign design) => new()
        {
            [ForecastMethodKind.FastTree] = (history, _) => predictions[(series, history.Count)],
            [ForecastMethodKind.TsbFastTree] = (history, horizon) =>
                ForecastMethods.Combine(
                    ForecastMethods.Forecast(ForecastMethodKind.Tsb, history, horizon, design.SeasonalPeriod), predictions[(series, history.Count)]),
        };

    /// <summary>
    /// The model's forecasts of every series at the given origins, keyed by (series, origin), from one model per origin, each with
    /// what was known at its origin (<paramref name="contextsAt"/>, ADR 0034 amendment 7 R1); and the model of origin
    /// <paramref name="keep"/>, if given (for the importance on the validation rows); and what each origin's ensemble holds.
    /// </summary>
    internal static (Dictionary<(int Series, int Origin), double[]> Predictions, byte[]? Kept, Dictionary<int, EnsembleStats> Trees) BacktestPredictions(
        IReadOnlyList<IReadOnlyList<double>> values, Func<int, List<SeriesContext>> contextsAt, IReadOnlyList<int> origins, BacktestDesign design,
        FastTreeSettings settings, int? keep = null)
    {
        var predictions = new Dictionary<(int, int), double[]>();
        var trees = new Dictionary<int, EnsembleStats>();
        byte[]? kept = null;
        foreach (var origin in origins)
        {
            var contexts = contextsAt(origin);
            var model = FastTreeModel.Train(FeatureBuilder.TrainingRows(values, contexts, origin, design.Horizon, design.SeasonalPeriod, settings.Seed), settings);
            trees[origin] = model.Ensemble;
            if (origin == keep)
            {
                kept = model.Content;
            }

            var rows = values.SelectMany((v, i) => FeatureBuilder.ForecastRows(i, v, contexts[i], origin, design.Horizon, design.SeasonalPeriod)).ToList();
            var forecast = FastTreeModel.Predict(model.Content, rows);
            for (var i = 0; i < values.Count; i++)
            {
                predictions[(i, origin)] = [.. forecast.Skip(i * design.Horizon).Take(design.Horizon).Select(f => (double)f)];
            }
        }

        return (predictions, kept, trees);
    }

    private async Task<List<(DemandClass Class, int VersionId)>> StoreAsync(
        IReadOnlyList<SeriesResult> results, IReadOnlyList<MethodScore> scores, PolicyEvaluation policy, Uncertainty uncertainty,
        Dictionary<DemandClass, List<FeatureScore>> importance,
        TrainingRecord record, TrainedModel final, TrainingWindow window, BacktestDesign design, CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();

        // (algorithm, version_label) is unique: one label per class of a training, "v{training}.{class}", the training one
        // above the highest major version so far (any earlier label, the demo's included).
        var training = (await db.Database.SqlQueryRaw<int>(
                """
                SELECT coalesce(max(split_part(substr(version_label, 2), '.', 1)::int), 0) + 1 AS "Value"
                FROM forecast.ml_model_version WHERE algorithm = 'fasttree'
                """).ToListAsync(cancellationToken).ConfigureAwait(false)).Single();
        var testFrom = window.WeekStart(design.Origins[design.ValidationOrigins]);
        var versions = new List<(DemandClass, MlModelVersion)>();
        foreach (var demandClass in results.Select(r => r.Class).Distinct().Order())
        {
            var version = new MlModelVersion
            {
                Algorithm = ForecastMethod.Fasttree,
                VersionLabel = string.Create(CultureInfo.InvariantCulture, $"v{training}.{(int)demandClass + 1}"),
                DemandClassCode = DemandClassifier.Code(demandClass),
                TrainingFrom = window.FirstWeek,
                TrainingTo = testFrom.AddDays(-1),
                HoldoutFrom = testFrom,
                HoldoutTo = window.WeekStart(window.Weeks - 1).AddDays(6),
                Hyperparameters = JsonSerializer.Serialize(final.Settings),
                GitCommit = record.GitCommit,
                DataSha256 = record.DataSha256,
                Seed = record.Seed,
            };
            db.Add(version);
            versions.Add((demandClass, version));
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        foreach (var (demandClass, version) in versions)
        {
            var validation = scores.FirstOrDefault(s => s.Class == demandClass && s.Method == ForecastMethodKind.FastTree && s.Set == OriginSet.Validation);
            store.Add(version.Id, final);
            version.ArtifactUri = string.Create(CultureInfo.InvariantCulture, $"db:forecast.ml_model_artifact/{version.Id}");
            version.ArtifactSha256 = final.Sha256;
            version.TrainedAt = now;
            version.Rmsse = validation is null ? null : Round(validation.Rmsse);
            version.Mase = validation is null ? null : Round(validation.Mase);
            version.Status = validation is null ? ModelStatus.Rejected : ModelStatus.Candidate;
            db.AddRange(scores.Where(s => s.Class == demandClass).Select(s => new BenchmarkResult
            {
                ModelVersionId = version.Id,
                Method = ToStored(s.Method),
                DemandClassCode = DemandClassifier.Code(demandClass),
                SeriesCount = s.SeriesCount,
                Rmsse = Round(s.Rmsse),
                Mase = Round(s.Mase),
                Bias = s.Bias is { } bias ? Round(bias) : null,
                OriginSet = s.Set == OriginSet.Validation ? "validation" : "test",
            }));
            db.AddRange(policy.Nested.Where(n => n.Class == demandClass).Select(n => new BenchmarkResult
            {
                ModelVersionId = version.Id,
                Method = ToStored(n.Method),
                DemandClassCode = DemandClassifier.Code(demandClass),
                SeriesCount = n.SeriesCount,
                Rmsse = Round(n.Rmsse),
                Mase = Round(n.Mase),
                Bias = Round(n.Bias),
                OriginSet = "nested",
            }));
            if (policy.Classes.FirstOrDefault(c => c.Class == demandClass) is { } gate)
            {
                db.Add(new PolicyGateRow
                {
                    ModelVersionId = version.Id,
                    SeriesCount = gate.SeriesCount,
                    PolicyRmsse = Round(gate.Rmsse),
                    ServedShare = Math.Round((decimal)gate.ServedShare, 4),
                });
            }

            db.AddRange(CalibrationRows(version.Id, demandClass, IntervalCalibrationRow.Choice, uncertainty.Choice));
            db.AddRange(CalibrationRows(version.Id, demandClass, IntervalCalibrationRow.Fallback, uncertainty.Fallback));
            db.AddRange((importance.GetValueOrDefault(demandClass) ?? []).Select((f, k) => new FeatureImportanceRow
            {
                ModelVersionId = version.Id,
                Feature = f.Feature,
                Rank = k + 1,
                RmseIncrease = Round(f.RmseIncrease),
                RmseIncreaseStd = Round(f.RmseIncreaseStd),
            }));
            db.AddRange(results.Select((r, i) => (r, Fallback: policy.Fallbacks[i], SigmaChoice: uncertainty.Choice.Sigma[i], SigmaFallback: uncertainty.Fallback.Sigma[i]))
                .Where(x => x.r.Class == demandClass && x.r.Backtest.Selected is not null).Select(x => new BacktestSeries
                {
                    ModelVersionId = version.Id,
                    WarehouseId = x.r.WarehouseId,
                    GroupId = x.r.GroupId,
                    DemandClassCode = DemandClassifier.Code(demandClass),
                    SelectedMethod = ToStored(x.r.Backtest.Selected!.Value),
                    ByClassFallback = x.r.Backtest.SelectedByClassFallback,
                    ValidationRmsse = Round(x.r.Backtest.ValidationRmsse),
                    TestRmsse = Round(x.r.Backtest.TestRmsse),
                    TestMase = Round(x.r.Backtest.TestMase),
                    TestBias = Round(x.r.Backtest.TestBias),
                    FallbackMethod = ToStored(x.Fallback),
                    SigmaChoice = Round(x.SigmaChoice),
                    SigmaFallback = Round(x.SigmaFallback),
                }));
        }

        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return [.. versions.Where(v => v.Item2.Status == ModelStatus.Candidate).Select(v => (v.Item1, v.Item2.Id))];
    }

    private async Task<bool> PromoteAsync(int versionId, CancellationToken cancellationToken) =>
        (await db.Database.SqlQueryRaw<bool>("SELECT forecast.promote_policy(@id) AS \"Value\"", new NpgsqlParameter<int>("id", versionId))
            .ToListAsync(cancellationToken).ConfigureAwait(false)).Single();

    /// <summary>Deletes the model files the retention rule no longer keeps (ADR 0034 amendment 4); returns how many.</summary>
    private Task<int> ApplyRetentionAsync(CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync(
            """
            DELETE FROM forecast.ml_model_artifact a
            USING forecast.ml_model_version v
            WHERE a.model_version_id = v.id AND v.status <> 'active' AND NOT v.is_pinned
              AND v.id NOT IN (SELECT r.id FROM (SELECT id, row_number() OVER (PARTITION BY demand_class_code ORDER BY created_at DESC, id DESC) AS n
                                                 FROM forecast.ml_model_version WHERE algorithm = 'fasttree') r
                               WHERE r.n <= @keep)
            """,
            [new NpgsqlParameter<int>("keep", RetainedPerClass)],
            cancellationToken);

    /// <summary>The stored method of a domain method (<c>forecast.forecast_method</c>).</summary>
    /// <summary>The interval calibration of one class and policy: one row per horizon band the backtest scored.</summary>
    private static IEnumerable<IntervalCalibrationRow> CalibrationRows(int versionId, DemandClass demandClass, string policy, ServingUncertaintyResult result) =>
        result.Quantiles.Where(q => q.Key.Class == demandClass).OrderBy(q => q.Key.Band).Select(q => new IntervalCalibrationRow
        {
            ModelVersionId = versionId,
            Policy = policy,
            Band = (short)((int)q.Key.Band + 1),
            LowerError = Round(q.Value.Lower),
            UpperError = Round(q.Value.Upper),
        });

    /// <summary>σ and interval calibration of both serving policies: each series' choice, and each series' fallback baseline.</summary>
    private sealed record Uncertainty(ServingUncertaintyResult Choice, ServingUncertaintyResult Fallback);

    /// <summary>The domain method of a stored one (the inverse of <see cref="ToStored"/>).</summary>
    public static ForecastMethodKind Kind(ForecastMethod stored) =>
        Enum.GetValues<ForecastMethodKind>().First(m => ToStored(m) == stored);

    public static ForecastMethod ToStored(ForecastMethodKind method) => method switch
    {
        ForecastMethodKind.Zero => ForecastMethod.Zero,
        ForecastMethodKind.Naive => ForecastMethod.Naive,
        ForecastMethodKind.SeasonalNaive => ForecastMethod.Snaive,
        ForecastMethodKind.Ma3 => ForecastMethod.Ma3,
        ForecastMethodKind.Ses => ForecastMethod.Ses,
        ForecastMethodKind.Croston => ForecastMethod.Croston,
        ForecastMethodKind.Sba => ForecastMethod.Sba,
        ForecastMethodKind.Tsb => ForecastMethod.Tsb,
        ForecastMethodKind.FastTree => ForecastMethod.Fasttree,
        ForecastMethodKind.TsbFastTree => ForecastMethod.TsbFasttree,
        _ => throw new ArgumentOutOfRangeException(nameof(method), method, null),
    };

    private static decimal Round(double value) => Math.Round((decimal)Math.Clamp(value, -9999, 9999), 4);

    private static decimal? Round(double? value) => value is { } v ? Round(v) : null;

    // The structured records of STAGE_8_PLAN 15.8: one for the training's inputs and one for its outputs.
    [LoggerMessage(EventId = 8001, Level = LogLevel.Information,
        Message = "Training inputs: {Weeks} weeks from {FirstWeek}, {Series} series at {Hubs} hubs, {NonZeroWeeks} weeks with demand, demand-key revision {DemandKeyRevision}, demand weeks applied until {DemandWeeksAppliedAt}, seed {Seed}.")]
    private partial void LogInputs(DateOnly firstWeek, int weeks, int series, int hubs, int nonZeroWeeks, long demandKeyRevision, DateTimeOffset? demandWeeksAppliedAt, int seed);

    [LoggerMessage(EventId = 8002, Level = LogLevel.Information,
        Message = "Training outputs: model {Sha256} on data {DataSha256}, {TrainingRows} training rows, {Trees} trees, {Classes} class versions, {Promoted} promoted, {ModelChosen} series chose a method that uses the model, {Removed} old model files removed, {Seconds:0.0} s.")]
    private partial void LogOutputs(string sha256, string dataSha256, int trainingRows, int trees, int classes, int promoted, int modelChosen, int removed, double seconds);
}
