namespace SmartSpare.Modules.Forecasting.Domain.Forecasting;

/// <summary>
/// Whether demand occurred in a week, forecast against actual, for one group of series: the forecast "occurs" when it is at
/// least <see cref="ValidationFigures.OccurrenceThreshold"/>, the actual when it is above zero.
/// </summary>
internal sealed record OccurrenceMatrix(string Group, int TruePositive, int FalsePositive, int FalseNegative, int TrueNegative)
{
    public int Weeks => TruePositive + FalsePositive + FalseNegative + TrueNegative;

    /// <summary>Of the weeks forecast to have demand, the share that had it; null when no week was forecast to have demand.</summary>
    public double? Precision => TruePositive + FalsePositive == 0 ? null : (double)TruePositive / (TruePositive + FalsePositive);

    /// <summary>Of the weeks that had demand, the share forecast to have it; null when no week had demand.</summary>
    public double? Recall => TruePositive + FalseNegative == 0 ? null : (double)TruePositive / (TruePositive + FalseNegative);

    public double Accuracy => Weeks == 0 ? 0 : (double)(TruePositive + TrueNegative) / Weeks;
}

/// <summary>A bin of the residual (forecast − actual, in units) histogram: [<see cref="From"/>, <see cref="To"/>).</summary>
internal sealed record ResidualBin(double From, double To, int Count);

/// <summary>The forecast and the actual demand of one target week, summed over every scored series, at one origin.</summary>
internal sealed record WeeklyTotal(int OriginNumber, int Period, double Forecast, double Actual);

/// <summary>
/// The descriptive figures of ML_REPORT 6 and 7 (STAGE_8_PLAN 15.6, 15.12): the confusion matrix of demand occurrence, the
/// residuals and the forecast against the actual demand, for the method each series chose on validation. They use the last
/// two validation origins (5 and 6) only: the test origins were opened exactly once, for the final test (15.43). Descriptive:
/// no verdict rests on them and nothing is tuned from them. Weeks the design leaves unscored are left out.
/// </summary>
internal static class ValidationFigures
{
    public const double OccurrenceThreshold = 0.5;

    /// <summary>The residual histogram's bins: one unit wide from −10 to 10, with an open bin at each end.</summary>
    public const int ResidualRange = 10;

    /// <summary>The origins the figures use (from 0): the last two validation origins.</summary>
    public static List<int> OriginNumbers(BacktestDesign design)
    {
        ArgumentNullException.ThrowIfNull(design);
        return new List<int> { design.ValidationOrigins - 2, design.ValidationOrigins - 1 };
    }

    /// <summary>The occurrence matrix per demand class (as of the first validation origin, R2) and for all series together.</summary>
    public static List<OccurrenceMatrix> Occurrence(IReadOnlyList<SeriesResult> series, BacktestDesign design)
    {
        ArgumentNullException.ThrowIfNull(series);
        var counts = new SortedDictionary<string, int[]>(StringComparer.Ordinal);
        foreach (var (group, forecast, actual) in Weeks(series, design))
        {
            var cell = (forecast >= OccurrenceThreshold, actual > 0) switch
            {
                (true, true) => 0,
                (true, false) => 1,
                (false, true) => 2,
                _ => 3,
            };
            foreach (var key in new[] { group, AllSeries })
            {
                if (!counts.TryGetValue(key, out var c))
                {
                    c = new int[4];
                    counts[key] = c;
                }

                c[cell]++;
            }
        }

        var matrices = new List<OccurrenceMatrix>();
        foreach (var (group, c) in counts)
        {
            matrices.Add(new OccurrenceMatrix(group, c[0], c[1], c[2], c[3]));
        }

        return matrices;
    }

    /// <summary>The histogram of forecast − actual over every scored week of the chosen methods.</summary>
    public static List<ResidualBin> Residuals(IReadOnlyList<SeriesResult> series, BacktestDesign design)
    {
        ArgumentNullException.ThrowIfNull(series);
        var counts = new int[(2 * ResidualRange) + 2];
        foreach (var (_, forecast, actual) in Weeks(series, design))
        {
            counts[BinOf(forecast - actual, counts.Length)]++;
        }

        var bins = new List<ResidualBin> { new(double.NegativeInfinity, -ResidualRange, counts[0]) };
        for (var k = 1; k < counts.Length - 1; k++)
        {
            var from = k - ResidualRange - 1;
            bins.Add(new ResidualBin(from, from + 1, counts[k]));
        }

        bins.Add(new ResidualBin(ResidualRange, double.PositiveInfinity, counts[^1]));
        return bins;
    }

    private static int BinOf(double residual, int bins)
    {
        if (residual < -ResidualRange)
        {
            return 0;
        }

        return residual >= ResidualRange ? bins - 1 : (int)Math.Floor(residual) + ResidualRange + 1;
    }

    /// <summary>The summed forecast and actual demand of every target week of origins 5 and 6.</summary>
    public static List<WeeklyTotal> Totals(IReadOnlyList<SeriesResult> series, BacktestDesign design)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(design);
        var totals = new SortedDictionary<(int OriginNumber, int Period), (double Forecast, double Actual)>();
        foreach (var result in ChosenResults(series, design))
        {
            for (var h = 0; h < result.Forecast.Length; h++)
            {
                var period = result.Origin + h;
                if (!design.IsScored(period))
                {
                    continue;
                }

                totals.TryGetValue((result.OriginNumber, period), out var sum);
                totals[(result.OriginNumber, period)] = (sum.Forecast + result.Forecast[h], sum.Actual + result.Actual[h]);
            }
        }

        var weeks = new List<WeeklyTotal>();
        foreach (var (key, sum) in totals)
        {
            weeks.Add(new WeeklyTotal(key.OriginNumber, key.Period, sum.Forecast, sum.Actual));
        }

        return weeks;
    }

    /// <summary>The name of the group of every series together.</summary>
    public const string AllSeries = "All classes";

    private static IEnumerable<(string Group, double Forecast, double Actual)> Weeks(IReadOnlyList<SeriesResult> series, BacktestDesign design)
    {
        foreach (var (group, result) in ChosenResultsWithGroup(series, design))
        {
            for (var h = 0; h < result.Forecast.Length; h++)
            {
                if (design.IsScored(result.Origin + h))
                {
                    yield return (group, result.Forecast[h], result.Actual[h]);
                }
            }
        }
    }

    private static IEnumerable<OriginResult> ChosenResults(IReadOnlyList<SeriesResult> series, BacktestDesign design) =>
        ChosenResultsWithGroup(series, design).Select(x => x.Result);

    /// <summary>
    /// Each series' chosen method at origins 5 and 6, with its class as of the first validation origin; a series without a
    /// chosen method (no scale) or without demand before that origin is left out, as in every validation table.
    /// </summary>
    private static IEnumerable<(string Group, OriginResult Result)> ChosenResultsWithGroup(IReadOnlyList<SeriesResult> series, BacktestDesign design)
    {
        ArgumentNullException.ThrowIfNull(design);
        return ChosenResultsWithGroup(series, OriginNumbers(design));
    }

    private static IEnumerable<(string Group, OriginResult Result)> ChosenResultsWithGroup(IReadOnlyList<SeriesResult> series, List<int> origins)
    {
        foreach (var s in series)
        {
            if (s.Backtest.Selected is not { } method || s.ClassFor(OriginSet.Validation) is not { } demandClass)
            {
                continue;
            }

            foreach (var result in s.Backtest.Results)
            {
                if (result.Method == method && origins.Contains(result.OriginNumber))
                {
                    yield return (DemandClassifier.Code(demandClass), result);
                }
            }
        }
    }
}
