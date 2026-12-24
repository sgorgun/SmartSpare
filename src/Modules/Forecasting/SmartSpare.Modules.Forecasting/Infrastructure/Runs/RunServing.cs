using Microsoft.EntityFrameworkCore;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Runs;

/// <summary>How one series is served in a run: the method, whether it is the class's choice or the fallback, σ and the quantiles.</summary>
internal sealed record SeriesServing(
    ForecastMethodKind Method, bool Choice, double Sigma, IReadOnlyDictionary<(DemandClass Class, HorizonBand Band), ErrorQuantiles> Quantiles);

/// <summary>
/// What the latest training decided for serving (ADR 0034 amendment 6): per class whether its served policy passed the gate, per
/// series its choice and fallback with their σ, and the interval calibration of both policies. A series the training has not
/// seen (new since) takes its class's most common fallback with the class-median σ.
/// </summary>
internal sealed class RunServing
{
    private readonly Dictionary<DemandClass, bool> _passed;
    private readonly Dictionary<(short, long), BacktestSeries> _series;
    private readonly Dictionary<string, Dictionary<(DemandClass, HorizonBand), ErrorQuantiles>> _quantiles;
    private readonly Dictionary<DemandClass, (ForecastMethodKind Method, double Sigma)> _unseen;
    private readonly Dictionary<DemandClass, (ForecastMethodKind Method, double Sigma)> _unseenChoice;

    private RunServing(
        int trainingVersionId,
        Dictionary<DemandClass, bool> passed,
        Dictionary<(short, long), BacktestSeries> series,
        Dictionary<string, Dictionary<(DemandClass, HorizonBand), ErrorQuantiles>> quantiles)
    {
        TrainingVersionId = trainingVersionId;
        _passed = passed;
        _series = series;
        _quantiles = quantiles;
        _unseen = series.Values.GroupBy(s => DemandClassifier.Parse(s.DemandClassCode)).ToDictionary(
            g => g.Key,
            g => (ModelTrainer.Kind(g.Where(s => s.FallbackMethod is not null).GroupBy(s => s.FallbackMethod!.Value).OrderByDescending(m => m.Count()).ThenBy(m => m.Key)
                     .Select(m => m.Key).FirstOrDefault(ForecastMethod.Ses)),
                  ForecastUncertainty.Median([.. g.Where(s => s.SigmaFallback is not null).Select(s => (double)s.SigmaFallback!.Value)])));
        _unseenChoice = series.Values.GroupBy(s => DemandClassifier.Parse(s.DemandClassCode)).ToDictionary(
            g => g.Key,
            g => (ModelTrainer.Kind(g.GroupBy(s => s.SelectedMethod).OrderByDescending(m => m.Count()).ThenBy(m => m.Key).First().Key),
                  ForecastUncertainty.Median([.. g.Where(s => s.SigmaChoice is not null).Select(s => (double)s.SigmaChoice!.Value)])));
    }

    /// <summary>A version of the latest training: every class version shares its model file.</summary>
    public int TrainingVersionId { get; }

    /// <summary>The serving decisions of the latest training, or null when no training has stored its series yet.</summary>
    public static async Task<RunServing?> LoadAsync(ForecastingDbContext db, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var versions = await db.Database.SqlQueryRaw<VersionRow>(
                """
                WITH latest AS (
                    SELECT max(split_part(substr(v.version_label, 2), '.', 1)::int) AS training
                    FROM forecast.ml_model_version v
                    WHERE v.algorithm = 'fasttree' AND EXISTS (SELECT 1 FROM forecast.backtest_series s WHERE s.model_version_id = v.id))
                SELECT v.id, v.demand_class_code, coalesce(g.passed, false) AS passed
                FROM forecast.ml_model_version v
                JOIN latest l ON split_part(substr(v.version_label, 2), '.', 1)::int = l.training
                LEFT JOIN forecast.policy_gate g ON g.model_version_id = v.id
                WHERE v.algorithm = 'fasttree' AND v.demand_class_code IS NOT NULL
                ORDER BY v.id
                """)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        if (versions.Count == 0)
        {
            return null;
        }

        var ids = versions.Select(v => v.Id).ToList();
        var series = await db.Set<BacktestSeries>().AsNoTracking().Where(s => ids.Contains(s.ModelVersionId))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var calibration = await db.Set<IntervalCalibrationRow>().AsNoTracking().Where(c => ids.Contains(c.ModelVersionId))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return Build(versions, series, calibration);
    }

    /// <summary>
    /// The serving decisions of a training that was not stored (the inventory simulation, SIMULATION_PROTOCOL.md): the rows and the
    /// gate's verdict exactly as the training would have stored them, so it serves what <see cref="LoadAsync"/> would read back.
    /// </summary>
    /// <param name="backtest">The training.</param>
    /// <param name="passes">Replaces the gate's verdict per class (a comparison without the gate); null applies the gate.</param>
    public static RunServing FromTraining(PolicyBacktest backtest, Func<DemandClass, bool>? passes = null)
    {
        ArgumentNullException.ThrowIfNull(backtest);
        var versions = backtest.Results.Select(r => r.Class).Distinct().Order()
            .Select((c, k) => (Class: c, Row: new VersionRow(k + 1, DemandClassifier.Code(c), passes?.Invoke(c) ?? ServingRows.Passes(c, backtest)))).ToList();
        return Build(
            [.. versions.Select(v => v.Row)],
            [.. versions.SelectMany(v => ServingRows.Series(v.Row.Id, v.Class, backtest))],
            [.. versions.SelectMany(v => ServingRows.Calibration(v.Row.Id, v.Class, backtest))]);
    }

    private static RunServing Build(List<VersionRow> versions, List<BacktestSeries> series, List<IntervalCalibrationRow> calibration)
    {
        var classOf = versions.ToDictionary(v => v.Id, v => DemandClassifier.Parse(v.DemandClassCode));
        var quantiles = calibration.GroupBy(c => c.Policy).ToDictionary(
            g => g.Key,
            g => g.ToDictionary(c => (classOf[c.ModelVersionId], (HorizonBand)(c.Band - 1)), c => new ErrorQuantiles((double)c.LowerError, (double)c.UpperError)));
        return new RunServing(versions[0].Id, versions.ToDictionary(v => DemandClassifier.Parse(v.DemandClassCode), v => v.Passed),
            series.ToDictionary(s => (s.WarehouseId, s.GroupId)), quantiles);
    }

    /// <summary>Whether a class serves each series' own choice (its policy passed the gate).</summary>
    public bool Passed(DemandClass demandClass) => _passed.GetValueOrDefault(demandClass);

    /// <summary>How the series of <paramref name="warehouseId"/> and <paramref name="groupId"/>, of class <paramref name="demandClass"/> now, is served.</summary>
    public SeriesServing For(short warehouseId, long groupId, DemandClass demandClass)
    {
        var choice = Passed(demandClass);
        var policy = choice ? IntervalCalibrationRow.Choice : IntervalCalibrationRow.Fallback;
        var quantiles = _quantiles.GetValueOrDefault(policy) ?? [];
        if (_series.TryGetValue((warehouseId, groupId), out var row) && row.FallbackMethod is { } fallback)
        {
            return choice
                ? new SeriesServing(ModelTrainer.Kind(row.SelectedMethod), true, (double)(row.SigmaChoice ?? 0), quantiles)
                : new SeriesServing(ModelTrainer.Kind(fallback), false, (double)(row.SigmaFallback ?? 0), quantiles);
        }

        return Unseen(demandClass);
    }

    /// <summary>
    /// The series' best baseline with its σ and the fallback calibration, as a class that failed the gate serves it: what a series
    /// the model would serve takes when the model file is missing or corrupt (STAGE_8_PLAN 15.8, ADR 0034 amendment 4).
    /// </summary>
    public SeriesServing Fallback(short warehouseId, long groupId, DemandClass demandClass)
    {
        var quantiles = _quantiles.GetValueOrDefault(IntervalCalibrationRow.Fallback) ?? [];
        return _series.TryGetValue((warehouseId, groupId), out var row) && row.FallbackMethod is { } fallback
            ? new SeriesServing(ModelTrainer.Kind(fallback), false, (double)(row.SigmaFallback ?? 0), quantiles)
            : Unseen(demandClass);
    }

    /// <summary>
    /// How a series typed in by a planner is served ("try a series", 8g2d, STAGE_8_PLAN 15.36): as its class serves. In a class
    /// whose served policy passed the gate, the class's most common choice with the class-median σ of the choice and the choice's
    /// calibration; otherwise what a run gives a series the training has not seen: the class's most common best baseline.
    /// </summary>
    public SeriesServing ForTypedSeries(DemandClass demandClass) =>
        Passed(demandClass) && _unseenChoice.TryGetValue(demandClass, out var choice)
            ? new SeriesServing(choice.Method, true, choice.Sigma, _quantiles.GetValueOrDefault(IntervalCalibrationRow.Choice) ?? [])
            : Unseen(demandClass);

    /// <summary>The class's most common best baseline, as for a series the training has not seen.</summary>
    public SeriesServing Unseen(DemandClass demandClass)
    {
        var (method, sigma) = _unseen.GetValueOrDefault(demandClass, (ForecastMethodKind.Ses, 0));
        return new SeriesServing(method, false, sigma, _quantiles.GetValueOrDefault(IntervalCalibrationRow.Fallback) ?? []);
    }

    internal sealed record VersionRow(int Id, string DemandClassCode, bool Passed);
}
