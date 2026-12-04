namespace SmartSpare.Modules.Forecasting.Domain.Forecasting;

/// <summary>One method's scores in one demand class and backtest set: means over the series that could be scored.</summary>
internal sealed record MethodScore(DemandClass Class, ForecastMethodKind Method, OriginSet Set, int SeriesCount, double Rmsse, double Mase, double? Bias);

/// <summary>One method's mean RMSSE in one demand class at one origin, over the series that origin could score.</summary>
internal sealed record OriginScore(DemandClass Class, ForecastMethodKind Method, int OriginNumber, OriginSet Set, int SeriesCount, double Rmsse);

/// <summary>A series of a training: its key, class and backtest.</summary>
internal sealed record SeriesResult(short WarehouseId, long GroupId, DemandClass Class, SeriesBacktest Backtest);

/// <summary>
/// The per-class view of a training's backtest (STAGE_8_PLAN 4.3, 4.4): for every class, method and set, the series-weighted
/// mean of each series' mean score over that set's origins, as <c>benchmark_result</c> stores it and <c>promote_model</c>
/// reads it. Series without a scale (constant history) are left out of a mean and so out of its count.
/// </summary>
internal static class BacktestSummary
{
    public static List<MethodScore> ByClass(IReadOnlyList<SeriesResult> series, IReadOnlyList<ForecastMethodKind> methods)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(methods);
        var scores = new List<MethodScore>();
        foreach (var group in series.GroupBy(s => s.Class).OrderBy(g => g.Key))
        {
            foreach (var method in methods)
            {
                foreach (var set in Enum.GetValues<OriginSet>())
                {
                    var perSeries = group
                        .Select(s => s.Backtest.Results.Where(r => r.Method == method && r.Set == set && r.Score.Rmsse is not null).ToList())
                        .Where(r => r.Count > 0)
                        .Select(r => (Rmsse: r.Average(x => x.Score.Rmsse!.Value), Mase: r.Average(x => x.Score.Mase!.Value), Bias: r.Average(x => x.Score.Bias!.Value)))
                        .ToList();
                    if (perSeries.Count > 0)
                    {
                        scores.Add(new MethodScore(group.Key, method, set, perSeries.Count,
                            perSeries.Average(x => x.Rmsse), perSeries.Average(x => x.Mase), perSeries.Average(x => x.Bias)));
                    }
                }
            }
        }

        return scores;
    }

    /// <summary>
    /// The scores per origin (STAGE_8_PLAN 15.2: the experiment tracker's metrics with one step per origin): for every class,
    /// method and origin, the mean RMSSE of the series that origin could score, so a reader sees how stable a method is across
    /// the origins, not only its mean. Ordered by class, method and origin.
    /// </summary>
    public static List<OriginScore> ByOrigin(IReadOnlyList<SeriesResult> series, IReadOnlyList<ForecastMethodKind> methods)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(methods);
        var wanted = methods.ToHashSet();
        return
        [
            .. series
                .SelectMany(s => s.Backtest.Results.Where(r => wanted.Contains(r.Method) && r.Score.Rmsse is not null).Select(r => (s.Class, Result: r)))
                .GroupBy(x => (x.Class, x.Result.Method, x.Result.OriginNumber, x.Result.Set))
                .OrderBy(g => g.Key.Class).ThenBy(g => g.Key.Method).ThenBy(g => g.Key.OriginNumber)
                .Select(g => new OriginScore(g.Key.Class, g.Key.Method, g.Key.OriginNumber, g.Key.Set, g.Count(), g.Average(x => x.Result.Score.Rmsse!.Value))),
        ];
    }

    /// <summary>The method of <paramref name="among"/> with the lowest validation RMSSE in a class, or null if none was scored.</summary>
    public static ForecastMethodKind? BestOnValidation(IReadOnlyList<MethodScore> scores, DemandClass demandClass, IEnumerable<ForecastMethodKind> among)
    {
        ArgumentNullException.ThrowIfNull(scores);
        ArgumentNullException.ThrowIfNull(among);
        var allowed = among.ToHashSet();
        return scores
            .Where(s => s.Class == demandClass && s.Set == OriginSet.Validation && allowed.Contains(s.Method))
            .OrderBy(s => s.Rmsse).ThenBy(s => s.Method)
            .Select(s => (ForecastMethodKind?)s.Method)
            .FirstOrDefault();
    }

    /// <summary>
    /// Gives every series that is too short to choose for itself its class's best method on validation (STAGE_8_PLAN 4.2), in
    /// place of its own choice.
    /// </summary>
    public static List<SeriesResult> WithClassFallback(
        IReadOnlyList<SeriesResult> series, IReadOnlyList<IReadOnlyList<double>> values, BacktestDesign design, IReadOnlyList<ForecastMethodKind> methods)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(values);
        var scores = ByClass([.. series.Where((_, i) => RollingOrigin.HasEnoughHistory(values[i], design))], methods);
        return
        [
            .. series.Select((s, i) => RollingOrigin.HasEnoughHistory(values[i], design) || BestOnValidation(scores, s.Class, methods) is not { } best
                ? s
                : s with { Backtest = RollingOrigin.Choose(s.Backtest, best, byClassFallback: true) }),
        ];
    }
}
