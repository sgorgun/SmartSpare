namespace SmartSpare.Modules.Forecasting.Domain.Forecasting;

/// <summary>Which test weeks a table of the final test scores (ADR 0034 amendment 7 points 3 and 4).</summary>
internal enum TestWeeks
{
    /// <summary>The design's unscored weeks left out (on E1 weeks 102–103: origin 8 on its first 10 weeks); the primary result.</summary>
    Primary,

    /// <summary>Every test week scored: the pre-registered sensitivity without the exclusion.</summary>
    AllWeeks,

    /// <summary>Only the test weeks no validation origin forecast (on E1 weeks 96–101): H1's clean-weeks check.</summary>
    CleanWeeks,
}

/// <summary>Which class gives a series its best single method (ADR 0034 amendment 9).</summary>
internal enum SingleMethodBy
{
    /// <summary>The class as of the first test origin (origin 7), as serving classifies at run time: primary, judged.</summary>
    ClassAtTest,

    /// <summary>The class as of the first validation origin (origin 1), under which the mapping was chosen: the sensitivity.</summary>
    ClassAtValidation,
}

/// <summary>How a pre-registered hypothesis is reported (ML_REPORT 3.1).</summary>
internal enum Verdict
{
    /// <summary>The interval lies wholly on the hypothesis' side of 0.</summary>
    Supported,

    /// <summary>The interval contains 0.</summary>
    Inconclusive,

    /// <summary>The interval lies wholly on the other side of 0.</summary>
    Contradicted,

    /// <summary>H2a only: the mean's test bias lies outside its tolerance.</summary>
    NotSupported,

    /// <summary>Supported on the primary weeks but not on the clean weeks (H1's rule, amendment 7 point 4).</summary>
    NotRobustToOverlap,
}

/// <summary>A point estimate with its 95 % percentile bootstrap interval.</summary>
internal sealed record Interval(double Estimate, double Lower, double Upper)
{
    /// <summary>The verdict for a hypothesis that the quantity is below 0.</summary>
    public Verdict BelowZero => (Upper < 0, Lower > 0) switch
    {
        (true, _) => Verdict.Supported,
        (_, true) => Verdict.Contradicted,
        _ => Verdict.Inconclusive,
    };
}

/// <summary>
/// One group of H1 (Δ₁): the mean test RMSSE of the per-series choice and of the best single method over the group's series,
/// and the paired difference (choice − single) with its interval.
/// </summary>
internal sealed record SelectionDelta(string Group, int Series, double ChoiceRmsse, double SingleRmsse, Interval Delta);

/// <summary>
/// One class of H2 and H2a: the class test bias (mean scaled bias over its series) of the TSB + model mean, TSB and SES; Δ₂ against
/// each with its interval; and whether the mean's bias stays within the tolerance of its validation reference.
/// </summary>
internal sealed record BiasStability(
    DemandClass Class, int Series, double MeanBias, double TsbBias, double SesBias, Interval VersusTsb, Interval VersusSes,
    double? Reference, bool? WithinReference)
{
    /// <summary>
    /// H2 in this class (owner, 7 December 2026, ADR 0034 amendment 9 point 4): supported if both intervals lie entirely below 0,
    /// contradicted if any lies entirely above 0, otherwise inconclusive.
    /// </summary>
    public Verdict H2 => (VersusTsb.BelowZero, VersusSes.BelowZero) switch
    {
        (Verdict.Supported, Verdict.Supported) => Verdict.Supported,
        (Verdict.Contradicted, _) or (_, Verdict.Contradicted) => Verdict.Contradicted,
        _ => Verdict.Inconclusive,
    };

    /// <summary>H2a: the mean's test bias within ±<see cref="FinalTest.H2aTolerance"/> of its frozen validation bias.</summary>
    public Verdict? H2a => WithinReference switch
    {
        true => Verdict.Supported,
        false => Verdict.NotSupported,
        null => null,
    };
}

/// <summary>The tables of one scoring of the final test: one set of test weeks and one way of giving the single method.</summary>
internal sealed record FinalTestTables(
    TestWeeks Weeks, SingleMethodBy By, IReadOnlyList<SelectionDelta> Selection, IReadOnlyList<BiasStability> Bias,
    IReadOnlyDictionary<DemandClass, int> SeriesPerClass, int NoHistory, int WithoutScale);

/// <summary>
/// The pre-registered final test (ML_REPORT 3.1; STAGE_8_PLAN 15.17; ADR 0034 amendments 7 and 9) over a training's backtest:
/// <list type="bullet">
/// <item>H1: Δ₁ = mean test RMSSE of the per-series choice − mean test RMSSE of the class's best single method, over every series
/// with a class as of the first test origin (primary); H1a per class; H1b over the series whose chosen method uses the model;
/// the "no history" group beside them. The best single method of a class is the lowest validation RMSSE of the class
/// (classes as of origin 1, as recorded); a series takes it by its class as of origin 7 (primary) or origin 1 (sensitivity);
/// a series without a class takes the best method over all classes.</item>
/// <item>H2: Δ₂ = |class test bias (mean)| − |class test bias (TSB)|, and the same against SES; H2a: the mean's class test
/// bias within ±0.10 of its frozen validation bias.</item>
/// <item>Scores: each series' mean RMSSE and mean scaled bias over the test origins, on the chosen test weeks; a series without
/// a scale is left out of every comparison. Intervals: a paired bootstrap over series, <see cref="Resamples"/> resamples drawn
/// with seed <see cref="Seed"/> for each interval, 95 % percentile (linear interpolation between order statistics).</item>
/// </list>
/// Nothing here chooses anything: every choice was made on the validation origins by the training.
/// </summary>
internal static class FinalTest
{
    public const int Resamples = 10_000;

    public const int Seed = 2026;

    public const double H2aTolerance = 0.10;

    /// <summary>Group names of the H1 table.</summary>
    public const string AllClasses = "All classes";

    public const string ModelServed = "ML-served";

    public const string NoHistory = "No history";

    /// <summary>The classes whose hypotheses are judged; erratic and smooth are reported only.</summary>
    public static IReadOnlyList<DemandClass> Judged { get; } = new List<DemandClass> { DemandClass.Intermittent, DemandClass.Lumpy }.AsReadOnly();

    /// <summary>
    /// H2a's references: the TSB + model mean's E1 validation bias per class on the final configuration (trial 21), frozen by ADR
    /// 0034 amendment 8 in ML_REPORT 3.1.
    /// </summary>
    public static IReadOnlyDictionary<DemandClass, double> H2aReference { get; } = new Dictionary<DemandClass, double>
    {
        [DemandClass.Intermittent] = -0.259,
        [DemandClass.Lumpy] = -0.018,
    };

    /// <summary>
    /// The best single method of each class on validation (series grouped by their class as of the first validation origin, the
    /// training's recorded table) and over all classes together (the "no history" rule).
    /// </summary>
    public static (IReadOnlyDictionary<DemandClass, ForecastMethodKind> PerClass, ForecastMethodKind Overall) SingleMethods(
        IReadOnlyList<SeriesResult> series, IReadOnlyList<ForecastMethodKind> methods)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(methods);
        var scores = BacktestSummary.ByClass(series, methods);
        var perClass = new Dictionary<DemandClass, ForecastMethodKind>();
        foreach (var demandClass in scores.Where(s => s.Set == OriginSet.Validation).Select(s => s.Class).Distinct())
        {
            perClass[demandClass] = BacktestSummary.BestOnValidation(scores, demandClass, methods)!.Value;
        }

        var overall = BacktestSummary.BestOnValidationOverall(scores, methods)
            ?? throw new InvalidOperationException("No method was scored on validation.");
        return (perClass, overall);
    }

    /// <summary>The series' backtests scored on <paramref name="weeks"/> (the same forecasts and choices, another mask).</summary>
    public static List<SeriesBacktest> Rescored(
        IReadOnlyList<SeriesResult> series, IReadOnlyList<IReadOnlyList<double>> values, BacktestDesign design, TestWeeks weeks)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(design);
        Func<int, bool> scored = weeks switch
        {
            TestWeeks.Primary => design.IsScored,
            TestWeeks.AllWeeks => _ => true,
            TestWeeks.CleanWeeks => design.IsCleanTestPeriod,
            _ => throw new ArgumentOutOfRangeException(nameof(weeks)),
        };
        return series.Select((s, i) => RollingOrigin.Rescore(s.Backtest, values[i], scored)).ToList();
    }

    /// <summary>The tables of one scoring: H1 (with H1a, H1b and the "no history" group), H2 and H2a.</summary>
    public static FinalTestTables Evaluate(
        IReadOnlyList<SeriesResult> series, IReadOnlyList<IReadOnlyList<double>> values, BacktestDesign design,
        IReadOnlyList<ForecastMethodKind> methods, TestWeeks weeks, SingleMethodBy by)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(methods);
        var (perClass, overall) = SingleMethods(series, methods);
        var rescored = Rescored(series, values, design, weeks);

        var pairs = new List<(DemandClass? Class, bool UsesModel, double Choice, double Single)>();
        var withoutScale = 0;
        for (var i = 0; i < series.Count; i++)
        {
            var backtest = rescored[i];
            var testClass = series[i].ClassFor(OriginSet.Test);
            var byClass = by == SingleMethodBy.ClassAtTest ? testClass : series[i].ClassFor(OriginSet.Validation);
            var single = byClass is { } c && perClass.TryGetValue(c, out var m) ? m : overall;
            if (backtest.Selected is not { } chosen || backtest.TestRmsse is not { } choiceScore || backtest.TestRmsseOf(single) is not { } singleScore)
            {
                withoutScale++;
                continue;
            }

            pairs.Add((testClass, MethodChoices.UsesModel(chosen), choiceScore, singleScore));
        }

        var selection = new List<SelectionDelta>();
        void Add(string group, IEnumerable<(DemandClass? Class, bool UsesModel, double Choice, double Single)> rows)
        {
            var list = rows.ToList();
            if (list.Count > 0)
            {
                selection.Add(new SelectionDelta(group, list.Count, list.Average(r => r.Choice), list.Average(r => r.Single),
                    MeanInterval(list.Select(r => r.Choice - r.Single).ToArray())));
            }
        }

        var classified = pairs.Where(p => p.Class is not null).ToList();
        Add(AllClasses, classified);
        foreach (var demandClass in classified.Select(p => p.Class!.Value).Distinct().Order())
        {
            Add(DemandClassifier.Code(demandClass), classified.Where(p => p.Class == demandClass));
        }

        Add(ModelServed, classified.Where(p => p.UsesModel));
        Add(NoHistory, pairs.Where(p => p.Class is null));

        var bias = new List<BiasStability>();
        foreach (var group in series.Select((s, i) => (Class: s.ClassFor(OriginSet.Test), Backtest: rescored[i]))
                     .Where(x => x.Class is not null).GroupBy(x => x.Class!.Value).OrderBy(g => g.Key))
        {
            var rows = group
                .Select(x => (Mean: TestBiasOf(x.Backtest, ForecastMethodKind.TsbFastTree), Tsb: TestBiasOf(x.Backtest, ForecastMethodKind.Tsb),
                    Ses: TestBiasOf(x.Backtest, ForecastMethodKind.Ses)))
                .Where(x => x.Mean is not null && x.Tsb is not null && x.Ses is not null)
                .Select(x => (Mean: x.Mean!.Value, Tsb: x.Tsb!.Value, Ses: x.Ses!.Value))
                .ToList();
            if (rows.Count == 0)
            {
                continue;
            }

            var mean = rows.Select(r => r.Mean).ToArray();
            var meanBias = mean.Average();
            double? reference = H2aReference.TryGetValue(group.Key, out var value) ? value : null;
            bias.Add(new BiasStability(group.Key, rows.Count, meanBias, rows.Average(r => r.Tsb), rows.Average(r => r.Ses),
                AbsoluteBiasInterval(mean, rows.Select(r => r.Tsb).ToArray()), AbsoluteBiasInterval(mean, rows.Select(r => r.Ses).ToArray()),
                reference, reference is { } r ? Math.Abs(meanBias - r) <= H2aTolerance + 1e-12 : null));
        }

        var perClassCount = series.Select(s => s.ClassFor(OriginSet.Test)).Where(c => c is not null)
            .GroupBy(c => c!.Value).ToDictionary(g => g.Key, g => g.Count());
        return new FinalTestTables(weeks, by, selection, bias, perClassCount, series.Count(s => s.ClassFor(OriginSet.Test) is null), withoutScale);
    }

    /// <summary>
    /// H2 over the judged classes: supported if it is supported in every judged class, contradicted if it is contradicted in any,
    /// otherwise inconclusive (a judged class without series counts as inconclusive).
    /// </summary>
    public static Verdict H2Overall(IReadOnlyList<BiasStability> bias)
    {
        ArgumentNullException.ThrowIfNull(bias);
        var verdicts = Judged.Select(c => bias.SingleOrDefault(b => b.Class == c)?.H2 ?? Verdict.Inconclusive).ToList();
        if (verdicts.TrueForAll(v => v == Verdict.Supported))
        {
            return Verdict.Supported;
        }

        return verdicts.Contains(Verdict.Contradicted) ? Verdict.Contradicted : Verdict.Inconclusive;
    }

    /// <summary>
    /// H1's verdict (H1, H1a and H1b alike, owner, 7 December 2026): the primary interval below 0 counts as supported only if the clean weeks' interval is below 0 too (amendment
    /// 7 point 4); a result against the per-series choice stands as it is.
    /// </summary>
    public static Verdict H1Verdict(Interval primary, Interval? cleanWeeks)
    {
        ArgumentNullException.ThrowIfNull(primary);
        var verdict = primary.BelowZero;
        return verdict == Verdict.Supported && cleanWeeks?.BelowZero != Verdict.Supported ? Verdict.NotRobustToOverlap : verdict;
    }

    /// <summary>The mean scaled bias of a method over the test origins it could score, or null.</summary>
    public static double? TestBiasOf(SeriesBacktest backtest, ForecastMethodKind method)
    {
        ArgumentNullException.ThrowIfNull(backtest);
        var biases = backtest.Results.Where(r => r.Method == method && r.Set == OriginSet.Test && r.Score.Bias is not null).Select(r => r.Score.Bias!.Value).ToList();
        return biases.Count == 0 ? null : biases.Average();
    }

    /// <summary>The mean of <paramref name="differences"/> with its paired bootstrap interval (resampling series).</summary>
    public static Interval MeanInterval(double[] differences, int resamples = Resamples, int seed = Seed)
    {
        ArgumentNullException.ThrowIfNull(differences);
        return Bootstrap(differences.Length, index =>
        {
            double sum = 0;
            foreach (var i in index)
            {
                sum += differences[i];
            }

            return sum / index.Length;
        }, resamples, seed);
    }

    /// <summary>|mean(a)| − |mean(b)| over the same series, with its paired bootstrap interval (H2's Δ₂).</summary>
    public static Interval AbsoluteBiasInterval(double[] a, double[] b, int resamples = Resamples, int seed = Seed)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(b);
        if (a.Length != b.Length)
        {
            throw new ArgumentException("The two methods must be scored on the same series.", nameof(b));
        }

        return Bootstrap(a.Length, index =>
        {
            double sa = 0, sb = 0;
            foreach (var i in index)
            {
                sa += a[i];
                sb += b[i];
            }

            return Math.Abs(sa / index.Length) - Math.Abs(sb / index.Length);
        }, resamples, seed);
    }

    /// <summary>
    /// The statistic on all <paramref name="count"/> series and its 95 % percentile interval over <paramref name="resamples"/>
    /// resamples of the series with replacement, drawn with <paramref name="seed"/>.
    /// </summary>
    public static Interval Bootstrap(int count, Func<int[], double> statistic, int resamples = Resamples, int seed = Seed)
    {
        ArgumentNullException.ThrowIfNull(statistic);
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(resamples, 1);
        var estimate = statistic(Enumerable.Range(0, count).ToArray());
#pragma warning disable S2245 // A seeded generator is the point: the same seed must draw the same resamples (reproducibility), not secrecy.
        var random = new Random(seed);
#pragma warning restore S2245
        var draws = new double[resamples];
        var index = new int[count];
        for (var b = 0; b < resamples; b++)
        {
            for (var j = 0; j < count; j++)
            {
                index[j] = random.Next(count);
            }

            draws[b] = statistic(index);
        }

        Array.Sort(draws);
        return new Interval(estimate, Percentile(draws, 0.025), Percentile(draws, 0.975));
    }

    /// <summary>The <paramref name="p"/> quantile of sorted values, linear between order statistics (Hyndman and Fan type 7).</summary>
    public static double Percentile(double[] sorted, double p)
    {
        ArgumentNullException.ThrowIfNull(sorted);
        var h = (sorted.Length - 1) * p;
        var low = (int)Math.Floor(h);
        var high = Math.Min(low + 1, sorted.Length - 1);
        return sorted[low] + ((h - low) * (sorted[high] - sorted[low]));
    }
}
