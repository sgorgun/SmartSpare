namespace SmartSpare.Modules.Forecasting.Domain.Forecasting;

/// <summary>One method's mean scores in one demand class on the nested scoring origins (5–6 of the weekly design).</summary>
internal sealed record NestedMethodScore(DemandClass Class, ForecastMethodKind Method, int SeriesCount, double Rmsse, double Mase, double Bias);

/// <summary>
/// The served policy of one demand class on the nested scoring origins: its mean RMSSE over <see cref="SeriesCount"/> series,
/// the best of the BA's five benchmarks there, the share of the class's series whose choice on all validation origins uses the
/// model (what would be served after a pass) and whether the policy passes the gate.
/// </summary>
internal sealed record PolicyScore(
    DemandClass Class, int SeriesCount, double Rmsse, ForecastMethodKind Benchmark, double BenchmarkRmsse, double ServedShare, bool Passed);

/// <summary>
/// What <see cref="PolicyGate.Evaluate"/> found: per class, per method on the scoring origins, each series' fallback, and how many
/// series had no demand before the first scoring origin (the "no history" group, in no class's figure; ADR 0034 amendment 7).
/// </summary>
internal sealed record PolicyEvaluation(
    IReadOnlyList<PolicyScore> Classes, IReadOnlyList<NestedMethodScore> Nested, IReadOnlyList<ForecastMethodKind> Fallbacks, int NoHistory = 0);

/// <summary>
/// The gate judges what is served (ADR 0034 amendment 6, owner, 4 December 2026): the per-series choice policy, not the
/// standalone model. Without selection optimism, the policy is nested inside the validation origins:
/// <list type="number">
/// <item>each series chooses its method on all validation origins but the last two (1–4 of the weekly design); a series too
/// short to choose takes its class's best there, as the training does;</item>
/// <item>that choice is scored on the last two validation origins (5–6), never on the test origins (7–8);</item>
/// <item>the class passes if the policy's mean RMSSE there is at least <see cref="MinImprovement"/> lower than the best of the
/// BA's five benchmarks on the same origins (KPI-02's threshold and benchmarks);</item>
/// <item>a class that passes serves each series' own choice on all six validation origins; a class that fails serves each
/// series' best of the eight baselines on those origins (<see cref="PolicyEvaluation.Fallbacks"/>).</item>
/// </list>
/// Classes are those at the first scoring origin (origin 5), from the weeks before it (ADR 0034 amendment 7 R2); the fallbacks,
/// chosen on all six validation origins, use the class at the first validation origin. The honest score rests on two origins
/// of 12 weeks each per series: a limitation the report states with the series counts.
/// <c>forecast.promote_policy</c> takes the decision in the database from the stored rows; this computes them.
/// </summary>
internal static class PolicyGate
{
    /// <summary>KPI-02's threshold: at least 10 % lower RMSSE than the best benchmark.</summary>
    public const double MinImprovement = 0.10;

    /// <summary>
    /// The BA's five benchmarks, the reference of the gate (ADR 0034 decision 3). An explicit list, not a collection expression,
    /// so the domain keeps no compiler-generated types (EvolvabilityTests).
    /// </summary>
    public static readonly IReadOnlyList<ForecastMethodKind> Benchmarks = new List<ForecastMethodKind>
    {
        ForecastMethodKind.Zero, ForecastMethodKind.Ma3, ForecastMethodKind.Ses, ForecastMethodKind.Croston, ForecastMethodKind.Sba,
    };

    /// <summary>The origins that choose and the two that score (origin numbers from 0).</summary>
    public static (IReadOnlyList<int> Choose, IReadOnlyList<int> Score) Split(BacktestDesign design)
    {
        ArgumentNullException.ThrowIfNull(design);
        var validation = design.ValidationOrigins;
        if (validation < 3)
        {
            throw new ArgumentException("The nested gate needs at least three validation origins: one to choose, two to score.", nameof(design));
        }

        return (Enumerable.Range(0, validation - 2).ToList(), new List<int> { validation - 2, validation - 1 });
    }

    /// <summary>
    /// Evaluates the policy per class. <paramref name="series"/> are the training's results (their <c>Selected</c> chosen on all
    /// validation origins) and <paramref name="values"/> their histories, in the same order.
    /// </summary>
    public static PolicyEvaluation Evaluate(
        IReadOnlyList<SeriesResult> series, IReadOnlyList<IReadOnlyList<double>> values, BacktestDesign design, IReadOnlyList<ForecastMethodKind> methods)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(methods);
        var (choose, score) = Split(design);
        var validationOrigins = Enumerable.Range(0, design.ValidationOrigins).ToList();
        var canChoose = series.Select((_, i) => RollingOrigin.HasEnoughHistory(values[i], design)).ToList();
        var baselines = ForecastMethods.Baselines.Where(methods.Contains).ToList();

        var gateClass = series.Select(s => s.ClassAt(score[0])).ToList();
        var nestedChoice = ChoicePerSeries(series, canChoose, methods, choose, gateClass);
        var fallbacks = ChoicePerSeries(series, canChoose, baselines, validationOrigins, series.Select(s => s.ClassAt(0)).ToList());

        var classes = new List<PolicyScore>();
        var nested = new List<NestedMethodScore>();
        foreach (var group in series.Select((s, i) => (Series: s, Index: i)).Where(x => gateClass[x.Index] is not null)
                     .GroupBy(x => gateClass[x.Index]!.Value).OrderBy(g => g.Key))
        {
            foreach (var method in methods)
            {
                var perSeries = group.Select(x => Means(x.Series.Backtest, method, score)).Where(m => m is not null).Select(m => m!.Value).ToList();
                if (perSeries.Count > 0)
                {
                    nested.Add(new NestedMethodScore(group.Key, method, perSeries.Count,
                        perSeries.Average(m => m.Rmsse), perSeries.Average(m => m.Mase), perSeries.Average(m => m.Bias)));
                }
            }

            var policy = group.Select(x => Means(x.Series.Backtest, nestedChoice[x.Index], score)).Where(m => m is not null).Select(m => m!.Value.Rmsse).ToList();
            var benchmark = nested.Where(n => n.Class == group.Key && Benchmarks.Contains(n.Method)).OrderBy(n => n.Rmsse).ThenBy(n => n.Method).FirstOrDefault();
            if (policy.Count == 0 || benchmark is null)
            {
                continue;
            }

            var served = group.Count(x => x.Series.Backtest.Selected is { } m && MethodChoices.UsesModel(m)) / (double)group.Count();
            var rmsse = policy.Average();
            classes.Add(new PolicyScore(group.Key, policy.Count, rmsse, benchmark.Method, benchmark.Rmsse, served,
                Passes(rmsse, benchmark.Rmsse)));
        }

        return new PolicyEvaluation(classes, nested, fallbacks, gateClass.Count(c => c is null));
    }

    /// <summary>The gate's rule: the policy at least <see cref="MinImprovement"/> below the best benchmark.</summary>
    public static bool Passes(double policyRmsse, double benchmarkRmsse) => policyRmsse <= benchmarkRmsse * (1 - MinImprovement);

    /// <summary>
    /// Each series' method among <paramref name="candidates"/> with the lowest mean RMSSE on <paramref name="origins"/>; a series
    /// that cannot choose, or has no score there, takes its class's best on those origins over the series that can choose, by
    /// <paramref name="classOf"/>; one without a class takes the best over every series that can choose.
    /// </summary>
    private static List<ForecastMethodKind> ChoicePerSeries(
        IReadOnlyList<SeriesResult> series, List<bool> canChoose, IReadOnlyList<ForecastMethodKind> candidates, IReadOnlyList<int> origins,
        List<DemandClass?> classOf)
    {
        List<double> ScoresOf(IEnumerable<int> members, ForecastMethodKind method) =>
            members.Select(i => Means(series[i].Backtest, method, origins)).Where(v => v is not null).Select(v => v!.Value.Rmsse).ToList();
        var choosers = Enumerable.Range(0, series.Count).Where(i => canChoose[i]).ToList();
        var classBest = choosers.Where(i => classOf[i] is not null).GroupBy(i => classOf[i]!.Value)
            .ToDictionary(g => g.Key, g => Best(candidates, m => ScoresOf(g, m)));
        var overall = Best(candidates, m => ScoresOf(choosers, m));
        return
        [
            .. series.Select((s, i) =>
            {
                var own = canChoose[i] ? Best(candidates, m => Means(s.Backtest, m, origins) is { } v ? [v.Rmsse] : []) : null;
                var fallback = classOf[i] is { } demandClass ? classBest.GetValueOrDefault(demandClass) : overall;
                return own ?? fallback ?? candidates[0];
            }),
        ];
    }

    /// <summary>The candidate with the lowest mean of its scores (ties to the earlier method), or null when none was scored.</summary>
    private static ForecastMethodKind? Best(IReadOnlyList<ForecastMethodKind> candidates, Func<ForecastMethodKind, List<double>> scores) =>
        candidates.Select(m => (Method: m, Scores: scores(m))).Where(x => x.Scores.Count > 0)
            .OrderBy(x => x.Scores.Average()).ThenBy(x => x.Method).Select(x => (ForecastMethodKind?)x.Method).FirstOrDefault();

    /// <summary>A series' mean RMSSE, MASE and bias of one method over the origins it could be scored on, or null.</summary>
    private static (double Rmsse, double Mase, double Bias)? Means(SeriesBacktest backtest, ForecastMethodKind method, IReadOnlyList<int> origins)
    {
        var scored = backtest.Results.Where(r => r.Method == method && origins.Contains(r.OriginNumber) && r.Score.Rmsse is not null).ToList();
        return scored.Count == 0
            ? null
            : (scored.Average(r => r.Score.Rmsse!.Value), scored.Average(r => r.Score.Mase!.Value), scored.Average(r => r.Score.Bias!.Value));
    }
}
