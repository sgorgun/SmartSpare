namespace SmartSpare.Modules.Forecasting.Domain.Forecasting;

/// <summary>One method's scores in one demand class and backtest set: means over the series that could be scored.</summary>
internal sealed record MethodScore(DemandClass Class, ForecastMethodKind Method, OriginSet Set, int SeriesCount, double Rmsse, double Mase, double? Bias);

/// <summary>One method's mean RMSSE in one demand class at one origin, over the series that origin could score.</summary>
internal sealed record OriginScore(DemandClass Class, ForecastMethodKind Method, int OriginNumber, OriginSet Set, int SeriesCount, double Rmsse);

/// <summary>
/// A series of a training: its key, its serving class (from the whole window, ADR 0034 amendment 7 R3), its backtest and, where
/// known, its class as of each origin (from the weeks before it; null without demand yet). What is scored is grouped by the class
/// at the first scored origin of its set (R2); without <see cref="ClassByOrigin"/> every set uses <see cref="Class"/>.
/// </summary>
internal sealed record SeriesResult(
    short WarehouseId, long GroupId, DemandClass Class, SeriesBacktest Backtest, IReadOnlyList<DemandClass?>? ClassByOrigin = null)
{
    /// <summary>The class as of origin <paramref name="originNumber"/> (from 0), or null when the series had no demand before it.</summary>
    public DemandClass? ClassAt(int originNumber) => ClassByOrigin is null ? Class : ClassByOrigin[originNumber];

    /// <summary>The class that groups the series' scores in <paramref name="set"/>: as of the set's first origin (R2).</summary>
    public DemandClass? ClassFor(OriginSet set)
    {
        var first = Backtest.Results.Where(r => r.Set == set).Select(r => (int?)r.OriginNumber).Min();
        return first is { } origin ? ClassAt(origin) : Class;
    }
}

/// <summary>
/// The per-class view of a training's backtest (STAGE_8_PLAN 4.3, 4.4): for every class, method and set, the series-weighted
/// mean of each series' mean score over that set's origins, as <c>benchmark_result</c> stores it. A series counts in the class
/// it had at the set's first origin (ADR 0034 amendment 7 R2); one without demand before it is in no class. Series without a
/// scale (constant history) are left out of a mean and so out of its count.
/// </summary>
internal static class BacktestSummary
{
    public static List<MethodScore> ByClass(IReadOnlyList<SeriesResult> series, IReadOnlyList<ForecastMethodKind> methods)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(methods);
        var scores = new List<MethodScore>();
        foreach (var set in Enum.GetValues<OriginSet>())
        {
            foreach (var group in series.Select(s => (Series: s, Class: s.ClassFor(set))).Where(x => x.Class is not null).GroupBy(x => x.Class!.Value))
            {
                foreach (var method in methods)
                {
                    var perSeries = group
                        .Select(x => x.Series.Backtest.Results.Where(r => r.Method == method && r.Set == set && r.Score.Rmsse is not null).ToList())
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

        var order = methods.Select((m, i) => (m, i)).ToDictionary(x => x.m, x => x.i);
        return [.. scores.OrderBy(s => s.Class).ThenBy(s => order[s.Method]).ThenBy(s => s.Set)];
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
                .SelectMany(s => s.Backtest.Results.Where(r => wanted.Contains(r.Method) && r.Score.Rmsse is not null && s.ClassFor(r.Set) is not null)
                    .Select(r => (Class: s.ClassFor(r.Set)!.Value, Result: r)))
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

    /// <summary>The method of <paramref name="among"/> with the lowest validation RMSSE over every class together (series-weighted).</summary>
    public static ForecastMethodKind? BestOnValidationOverall(IReadOnlyList<MethodScore> scores, IEnumerable<ForecastMethodKind> among)
    {
        ArgumentNullException.ThrowIfNull(scores);
        ArgumentNullException.ThrowIfNull(among);
        var allowed = among.ToHashSet();
        return scores
            .Where(s => s.Set == OriginSet.Validation && allowed.Contains(s.Method))
            .GroupBy(s => s.Method)
            .Select(g => (Method: g.Key, Rmsse: g.Sum(s => s.Rmsse * s.SeriesCount) / g.Sum(s => s.SeriesCount)))
            .OrderBy(x => x.Rmsse).ThenBy(x => x.Method)
            .Select(x => (ForecastMethodKind?)x.Method)
            .FirstOrDefault();
    }

    /// <summary>
    /// Gives every series that is too short to choose for itself its class's best method on validation (STAGE_8_PLAN 4.2), in
    /// place of its own choice: the class as of the first validation origin (ADR 0034 amendment 7 R2), or the best over all
    /// classes for a series without demand before it.
    /// </summary>
    public static List<SeriesResult> WithClassFallback(
        IReadOnlyList<SeriesResult> series, IReadOnlyList<IReadOnlyList<double>> values, BacktestDesign design, IReadOnlyList<ForecastMethodKind> methods)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(values);
        var scores = ByClass([.. series.Where((_, i) => RollingOrigin.HasEnoughHistory(values[i], design))], methods);
        var overall = BestOnValidationOverall(scores, methods);
        return
        [
            .. series.Select((s, i) =>
            {
                if (RollingOrigin.HasEnoughHistory(values[i], design))
                {
                    return s;
                }

                var best = s.ClassFor(OriginSet.Validation) is { } demandClass ? BestOnValidation(scores, demandClass, methods) : overall;
                return best is { } method ? s with { Backtest = RollingOrigin.Choose(s.Backtest, method, byClassFallback: true) } : s;
            }),
        ];
    }
}
