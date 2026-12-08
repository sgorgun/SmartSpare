using SmartSpare.Modules.Forecasting.Domain.Forecasting;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Ml;

/// <summary>
/// A backtest on an external dataset: each series' result, the series, the design and the served-policy gate; with cleaning,
/// the periods removed as exceptional before the last origin and the series that had at least one (otherwise 0).
/// </summary>
internal sealed record ExternalBacktestResult(
    IReadOnlyList<SeriesResult> Series, IReadOnlyList<IReadOnlyList<double>> Values, BacktestDesign Design, PolicyEvaluation Policy,
    int MonthsRemoved, int SeriesCleaned);

/// <summary>
/// The pipeline on a dataset outside the application (ADR 0034 amendment 10, the Car Parts check of STAGE_8_PLAN 15.10), with
/// nothing stored: the eight baselines, the FastTree model and the TSB + model mean on every origin of the design, each series'
/// choice on the validation origins (a short series its class's best), and the gate on the served policy. The model is the
/// frozen configuration of E1; the dataset has no hub, brand or category, so those features are constant, and the agricultural
/// calendar, which is weekly, is left out. Nothing here is tuned on the dataset.
/// </summary>
internal static class ExternalBacktest
{
    /// <summary>Every feature group but the agricultural calendar (amendment 10 point 2).</summary>
    public static FeatureGroups Features { get; } = FeatureGroups.All & ~FeatureGroups.Calendar;

    private const string None = "ALL";

    /// <param name="values">The series, oldest period first, all of the design's length.</param>
    /// <param name="design">Origins, horizon and seasonal period (the monthly design for Car Parts).</param>
    /// <param name="settings">The frozen model settings; the feature groups are set here.</param>
    /// <param name="cleanExceptional">
    /// Whether every method and the model see the history before each origin without its exceptional periods
    /// (<see cref="ExceptionalDemand"/>); the scores use the raw actuals either way.
    /// </param>
    public static ExternalBacktestResult Run(
        IReadOnlyList<IReadOnlyList<double>> values, BacktestDesign design, FastTreeSettings settings, bool cleanExceptional)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(settings);
        var model = settings with { Features = Features };
        var classes = values.Select(v => DemandClassifier.Classify(v).Class ?? DemandClass.Intermittent).ToList();
        var classesByOrigin = values.Select(v => DemandClassifier.ClassesAt(v, design.Origins)).ToList();
        var originNumber = design.Origins.Select((o, n) => (o, n)).ToDictionary(x => x.o, x => x.n);
        var keys = values.Select(_ => (None, None)).ToList();

        // One model per origin, trained on what was known before it (cleaned, with the sensitivity).
        var predictions = new Dictionary<(int Series, int Origin), double[]>();
        foreach (var origin in design.Origins)
        {
            IReadOnlyList<IReadOnlyList<double>> input = cleanExceptional
                ? [.. values.Select(v => (IReadOnlyList<double>)CleanBefore(v, origin))]
                : values;
            var peers = PeerDemand.Build(input, keys);
            List<SeriesContext> ContextsAt(int o) =>
                [.. input.Select((_, i) => new SeriesContext(None, None, None, classesByOrigin[i][originNumber[o]], 0, peers[i]))];
            var (byOrigin, _, _) = ModelTrainer.BacktestPredictions(input, ContextsAt, [origin], design, model);
            foreach (var (key, forecast) in byOrigin)
            {
                predictions[key] = forecast;
            }
        }

        Func<IReadOnlyList<double>, IReadOnlyList<double>>? filter = cleanExceptional ? h => ExceptionalDemand.Clean(h).Cleaned : null;
        var results = values.Select((v, i) => new SeriesResult(0, i, classes[i],
            RollingOrigin.Run(v, design, ModelTrainer.Methods, extra: ModelTrainer.ModelForecasters(predictions, i, design), historyFilter: filter),
            classesByOrigin[i])).ToList();
        results = BacktestSummary.WithClassFallback(results, values, design, ModelTrainer.Methods);
        var policy = PolicyGate.Evaluate(results, values, design, ModelTrainer.Methods);

        var removed = 0;
        var cleaned = 0;
        if (cleanExceptional)
        {
            foreach (var v in values)
            {
                var count = ExceptionalDemand.Clean([.. v.Take(design.Origins[^1])]).Removed;
                removed += count;
                cleaned += count > 0 ? 1 : 0;
            }
        }

        return new ExternalBacktestResult(results, values, design, policy, removed, cleaned);
    }

    /// <summary>The series with its history before <paramref name="origin"/> cleaned and the rest unchanged.</summary>
    private static double[] CleanBefore(IReadOnlyList<double> series, int origin)
    {
        var (history, _) = ExceptionalDemand.Clean([.. series.Take(origin)]);
        return [.. history, .. series.Skip(origin)];
    }
}
