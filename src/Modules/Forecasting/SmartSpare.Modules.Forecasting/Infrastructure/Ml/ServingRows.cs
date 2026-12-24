using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Ml;

/// <summary>
/// What a training stores for serving, in the stored form and precision (four decimals): the series' choices with their σ, the
/// interval calibration and the gate's verdict. <see cref="ModelTrainer"/> writes these rows, and a serving decision built
/// straight from a training (<c>RunServing.FromTraining</c>) reads the same ones, so both serve the same numbers.
/// </summary>
internal static class ServingRows
{
    /// <summary>The series of one class with a choice, as <c>forecast.backtest_series</c> keeps them.</summary>
    public static IEnumerable<BacktestSeries> Series(int versionId, DemandClass demandClass, PolicyBacktest backtest)
    {
        ArgumentNullException.ThrowIfNull(backtest);
        return backtest.Results
            .Select((r, i) => (r, Fallback: backtest.Policy.Fallbacks[i], SigmaChoice: backtest.Choice.Sigma[i], SigmaFallback: backtest.Fallback.Sigma[i]))
            .Where(x => x.r.Class == demandClass && x.r.Backtest.Selected is not null).Select(x => new BacktestSeries
            {
                ModelVersionId = versionId,
                WarehouseId = x.r.WarehouseId,
                GroupId = x.r.GroupId,
                DemandClassCode = DemandClassifier.Code(demandClass),
                SelectedMethod = ModelTrainer.ToStored(x.r.Backtest.Selected!.Value),
                ByClassFallback = x.r.Backtest.SelectedByClassFallback,
                ValidationRmsse = Round(x.r.Backtest.ValidationRmsse),
                TestRmsse = Round(x.r.Backtest.TestRmsse),
                TestMase = Round(x.r.Backtest.TestMase),
                TestBias = Round(x.r.Backtest.TestBias),
                FallbackMethod = ModelTrainer.ToStored(x.Fallback),
                SigmaChoice = Round(x.SigmaChoice),
                SigmaFallback = Round(x.SigmaFallback),
            });
    }

    /// <summary>The interval calibration of one class for both serving policies: one row per horizon band the backtest scored.</summary>
    public static IEnumerable<IntervalCalibrationRow> Calibration(int versionId, DemandClass demandClass, PolicyBacktest backtest)
    {
        ArgumentNullException.ThrowIfNull(backtest);
        return Calibration(versionId, demandClass, IntervalCalibrationRow.Choice, backtest.Choice)
            .Concat(Calibration(versionId, demandClass, IntervalCalibrationRow.Fallback, backtest.Fallback));
    }

    /// <summary>
    /// The verdict <c>forecast.promote_policy</c> takes from the stored rows: the class's policy at least 10 % below the best of the
    /// BA's five benchmarks on the nested origins, on the stored four decimals. A class without a validation score of the model is
    /// never a candidate, so it does not pass.
    /// </summary>
    public static bool Passes(DemandClass demandClass, PolicyBacktest backtest)
    {
        ArgumentNullException.ThrowIfNull(backtest);
        var benchmarks = backtest.Policy.Nested.Where(n => n.Class == demandClass && PolicyGate.Benchmarks.Contains(n.Method)).Select(n => Round(n.Rmsse)).ToList();
        return ValidationOfModel(demandClass, backtest.Scores) is not null
               && backtest.Policy.Classes.FirstOrDefault(c => c.Class == demandClass) is { } gate
               && benchmarks.Count > 0
               && Round(gate.Rmsse) <= benchmarks.Min() * (1 - (decimal)PolicyGate.MinImprovement);
    }

    /// <summary>The model's own validation score in a class, or null when no series of it could be scored.</summary>
    public static MethodScore? ValidationOfModel(DemandClass demandClass, IReadOnlyList<MethodScore> scores) =>
        scores.FirstOrDefault(s => s.Class == demandClass && s.Method == ForecastMethodKind.FastTree && s.Set == OriginSet.Validation);

    /// <summary>A figure in the stored precision.</summary>
    public static decimal Round(double value) => Math.Round((decimal)Math.Clamp(value, -9999, 9999), 4);

    /// <summary>A figure in the stored precision, or null.</summary>
    public static decimal? Round(double? value) => value is { } v ? Round(v) : null;

    private static IEnumerable<IntervalCalibrationRow> Calibration(int versionId, DemandClass demandClass, string policy, ServingUncertaintyResult result) =>
        result.Quantiles.Where(q => q.Key.Class == demandClass).OrderBy(q => q.Key.Band).Select(q => new IntervalCalibrationRow
        {
            ModelVersionId = versionId,
            Policy = policy,
            Band = (short)((int)q.Key.Band + 1),
            LowerError = Round(q.Value.Lower),
            UpperError = Round(q.Value.Upper),
        });
}
