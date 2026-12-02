namespace SmartSpare.Modules.Forecasting.Domain.Forecasting;

/// <summary>Whether an origin belongs to the validation set (choices are made on it) or the held-out test set (reported only).</summary>
internal enum OriginSet
{
    Validation,
    Test,
}

/// <summary>
/// The rolling-origin design of STAGE_8_PLAN 4.2 and section 15: origins as period indices (the forecast starts at the
/// origin), the horizon, the seasonal period, and how many of the origins are validation; the rest are the test set.
/// </summary>
internal sealed record BacktestDesign(IReadOnlyList<int> Origins, int Horizon, int SeasonalPeriod, int ValidationOrigins)
{
    /// <summary>The weekly design: 104 weeks, origins at weeks 64, 68, …, 92, horizon 12, validation 1–6, test 7–8.</summary>
    public static BacktestDesign Weekly { get; } = new(Every(64, 4, 8), 12, 52, 6);

    /// <summary>
    /// The monthly design for Car Parts (15.10): 51 months, 8 origins every 2 months ending with the last full horizon
    /// (25, 27, …, 39), horizon 12, period 12, validation 1–6, test 7–8.
    /// </summary>
    public static BacktestDesign Monthly { get; } = new(Every(25, 2, 8), 12, 12, 6);

    public OriginSet SetOf(int originNumber) => originNumber < ValidationOrigins ? OriginSet.Validation : OriginSet.Test;

    private static List<int> Every(int first, int step, int count) => Enumerable.Range(0, count).Select(i => first + (step * i)).ToList();
}

/// <summary>One method's forecast at one origin, with its score against what followed.</summary>
internal sealed record OriginResult(int OriginNumber, int Origin, OriginSet Set, ForecastMethodKind Method, double[] Forecast, double[] Actual, AccuracyScore Score);

/// <summary>A series' backtest: every method at every origin, the method chosen on validation, and its test score.</summary>
internal sealed record SeriesBacktest(
    IReadOnlyList<OriginResult> Results,
    ForecastMethodKind? Selected,
    bool SelectedByClassFallback,
    double? ValidationRmsse,
    double? TestRmsse,
    double? TestMase,
    double? TestBias)
{
    /// <summary>The mean validation RMSSE of a method, or null if no validation origin could be scored.</summary>
    public double? ValidationRmsseOf(ForecastMethodKind method) => MeanRmsse(method, OriginSet.Validation);

    /// <summary>The mean test RMSSE of a method, or null.</summary>
    public double? TestRmsseOf(ForecastMethodKind method) => MeanRmsse(method, OriginSet.Test);

    private double? MeanRmsse(ForecastMethodKind method, OriginSet set)
    {
        var scores = Results.Where(r => r.Method == method && r.Set == set && r.Score.Rmsse is not null).Select(r => r.Score.Rmsse!.Value).ToList();
        return scores.Count == 0 ? null : scores.Average();
    }
}

/// <summary>
/// The rolling-origin backtest of one series (STAGE_8_PLAN 4.2, section 15): at each origin every method is refit on the
/// periods before it (the training set, an expanding window) and forecasts the horizon after it. The method is chosen per
/// series by the lowest mean RMSSE on the **validation** origins; the **test** origins only report how the choice does.
/// A series with fewer than <see cref="MinNonZeroForSelection"/> non-zero periods before the first origin takes its class's
/// best method (the class fallback) instead.
/// </summary>
internal static class RollingOrigin
{
    public const int MinNonZeroForSelection = 4;

    /// <summary>Backtests the baselines (and any extra forecaster, such as the ML model) on one series.</summary>
    /// <param name="series">The whole series, oldest period first.</param>
    /// <param name="design">Origins, horizon, seasonal period and the validation/test split.</param>
    /// <param name="methods">The methods to compare, simplest first (ties go to the earlier one).</param>
    /// <param name="classFallback">The class's best method, used when the series has too little history to choose.</param>
    /// <param name="extra">Further methods by kind, each forecasting the horizon from the history before an origin.</param>
    public static SeriesBacktest Run(
        IReadOnlyList<double> series,
        BacktestDesign design,
        IReadOnlyList<ForecastMethodKind> methods,
        ForecastMethodKind? classFallback = null,
        IReadOnlyDictionary<ForecastMethodKind, Func<IReadOnlyList<double>, int, double[]>>? extra = null)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(methods);
        var results = new List<OriginResult>();
        for (var number = 0; number < design.Origins.Count; number++)
        {
            var origin = design.Origins[number];
            if (origin + design.Horizon > series.Count)
            {
                throw new ArgumentException($"Origin {origin} needs {design.Horizon} periods after it; the series has {series.Count}.", nameof(series));
            }

            var history = Slice(series, 0, origin);
            var actual = Slice(series, origin, design.Horizon);
            foreach (var method in methods)
            {
                var forecast = extra is not null && extra.TryGetValue(method, out var forecaster)
                    ? forecaster(history, design.Horizon)
                    : ForecastMethods.Forecast(method, history, design.Horizon, design.SeasonalPeriod);
                results.Add(new OriginResult(number, origin, design.SetOf(number), method, forecast, actual, Accuracy.Score(history, actual, forecast)));
            }
        }

        var backtest = new SeriesBacktest(results, null, false, null, null, null, null);
        if (!HasEnoughHistory(series, design) && classFallback is not null)
        {
            return Choose(backtest, classFallback.Value, byClassFallback: true);
        }

        var selected = Select(backtest, methods);
        return selected is null ? backtest : Choose(backtest, selected.Value, byClassFallback: false);
    }

    /// <summary>Whether a series can choose its own method: at least <see cref="MinNonZeroForSelection"/> demands before the first origin.</summary>
    public static bool HasEnoughHistory(IReadOnlyList<double> series, BacktestDesign design)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(design);
        return series.Take(design.Origins[0]).Count(x => x > 0) >= MinNonZeroForSelection;
    }

    /// <summary>The backtest with <paramref name="method"/> chosen, its validation RMSSE and its test scores.</summary>
    public static SeriesBacktest Choose(SeriesBacktest backtest, ForecastMethodKind method, bool byClassFallback)
    {
        ArgumentNullException.ThrowIfNull(backtest);
        var test = backtest.Results.Where(r => r.Method == method && r.Set == OriginSet.Test).ToList();
        return backtest with
        {
            Selected = method,
            SelectedByClassFallback = byClassFallback,
            ValidationRmsse = backtest.ValidationRmsseOf(method),
            TestRmsse = Mean(test.Select(r => r.Score.Rmsse)),
            TestMase = Mean(test.Select(r => r.Score.Mase)),
            TestBias = Mean(test.Select(r => r.Score.Bias)),
        };
    }

    /// <summary>The method with the lowest mean validation RMSSE; ties go to the earlier, simpler method of the list.</summary>
    public static ForecastMethodKind? Select(SeriesBacktest backtest, IReadOnlyList<ForecastMethodKind> methods)
    {
        ArgumentNullException.ThrowIfNull(backtest);
        ArgumentNullException.ThrowIfNull(methods);
        ForecastMethodKind? best = null;
        var bestScore = double.MaxValue;
        foreach (var method in methods)
        {
            if (backtest.ValidationRmsseOf(method) is { } score && score < bestScore - 1e-12)
            {
                best = method;
                bestScore = score;
            }
        }

        return best;
    }

    private static double? Mean(IEnumerable<double?> values)
    {
        var list = values.Where(v => v is not null).Select(v => v!.Value).ToList();
        return list.Count == 0 ? null : list.Average();
    }

    private static double[] Slice(IReadOnlyList<double> series, int start, int length)
    {
        var slice = new double[length];
        for (var i = 0; i < length; i++)
        {
            slice[i] = series[start + i];
        }

        return slice;
    }
}
