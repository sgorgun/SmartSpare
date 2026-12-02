namespace SmartSpare.Modules.Forecasting.Domain.Forecasting;

/// <summary>
/// What the model knows about a series besides its history: its categorical descriptors, where its first period lies in
/// the season (0 = the first week of the year, or January for monthly data), and, where those feature groups are on
/// (STAGE_8_PLAN 15.15), the demand of its peers (<see cref="PeerDemand"/>) and the agricultural calendar.
/// </summary>
internal sealed record SeriesContext(
    string Hub, string Category, string Brand, DemandClass? Class, int FirstSeasonPosition,
    IReadOnlyList<double>? Peers = null, AgroCalendar? Calendar = null);

/// <summary>
/// One row of the direct multi-horizon model (STAGE_8_PLAN 3.2): the features at time <see cref="Time"/> (computed only from
/// the periods before it) for the target period <c>Time + Horizon − 1</c>, and the target itself where it is known.
/// </summary>
internal sealed record FeatureVector(
    int SeriesIndex,
    int Time,
    int Horizon,
    float Lag1,
    float Lag2,
    float Lag4,
    float Lag13,
    float LagSeason,
    float Mean4,
    float Mean13,
    float MeanSeason,
    float NonZeroRate13,
    float NonZeroRateSeason,
    float PeriodsSinceDemand,
    float MeanDemandSize,
    float SeasonSin,
    float SeasonCos,
    float SeasonWeight,
    float WeeksToHarvest,
    float PeerMean13,
    string SeasonPhase,
    string Hub,
    string Category,
    string Brand,
    string DemandClass,
    float Label);

/// <summary>
/// Builds the model's rows (STAGE_8_PLAN 3.2, ADR 0034): lags 1, 2, 4, 13 and one season; rolling means over 4, 13 and one
/// season; non-zero rates over 13 and one season; the periods since the last demand; the mean demand size; the season
/// position of the target period (sin, cos); the hub, category, brand and demand class; the horizon; and from 8f2 (15.15)
/// the season phase, seasonal weight and weeks to the harvest of the target week and the 13-period mean of the peers' demand
/// (constants when their group is off). Every feature at
/// time t uses only periods t − 1 and earlier, so nothing leaks from the target. Training gives each series and time one
/// horizon drawn with a seeded generator, in a fixed order (series, then time), so the same data and seed give the same rows
/// (ADR 0034 amendment 4).
/// </summary>
internal static class FeatureBuilder
{
    /// <summary>The periods of history a training row needs before its time.</summary>
    public const int MinHistory = 13;

    /// <summary>Training rows from every series, with targets before <paramref name="origin"/> only.</summary>
    public static List<FeatureVector> TrainingRows(
        IReadOnlyList<IReadOnlyList<double>> series, IReadOnlyList<SeriesContext> contexts, int origin, int horizon, int seasonalPeriod, int seed)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(contexts);
        if (series.Count != contexts.Count)
        {
            throw new ArgumentException("Every series needs its context.", nameof(contexts));
        }

#pragma warning disable S2245 // A seeded generator is the point: the same seed must draw the same horizons (reproducibility), not secrecy.
        var random = new Random(seed);
#pragma warning restore S2245
        var rows = new List<FeatureVector>();
        for (var s = 0; s < series.Count; s++)
        {
            var values = series[s];
            for (var t = MinHistory; t < origin; t++)
            {
                var h = random.Next(1, horizon + 1);
                var target = t + h - 1;
                if (target >= origin || target >= values.Count)
                {
                    continue;
                }

                rows.Add(Row(s, values, contexts[s], t, h, seasonalPeriod, (float)values[target]));
            }
        }

        return rows;
    }

    /// <summary>The rows that forecast the <paramref name="horizon"/> periods from <paramref name="origin"/> of one series.</summary>
    public static List<FeatureVector> ForecastRows(
        int seriesIndex, IReadOnlyList<double> values, SeriesContext context, int origin, int horizon, int seasonalPeriod)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(context);
        return [.. Enumerable.Range(1, horizon).Select(h => Row(seriesIndex, values, context, origin, h, seasonalPeriod, 0))];
    }

    /// <summary>The features at time <paramref name="t"/> for horizon <paramref name="h"/>, from periods before t only.</summary>
    public static FeatureVector Row(int seriesIndex, IReadOnlyList<double> values, SeriesContext context, int t, int h, int seasonalPeriod, float label)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(context);
        var position = (context.FirstSeasonPosition + t + h - 1) % seasonalPeriod;
        var angle = 2 * Math.PI * position / seasonalPeriod;
        return new FeatureVector(
            seriesIndex, t, h,
            Lag(values, t, 1), Lag(values, t, 2), Lag(values, t, 4), Lag(values, t, 13), Lag(values, t, seasonalPeriod),
            Mean(values, t, 4), Mean(values, t, 13), Mean(values, t, seasonalPeriod),
            NonZeroRate(values, t, 13), NonZeroRate(values, t, seasonalPeriod),
            PeriodsSinceDemand(values, t), MeanDemandSize(values, t),
            (float)Math.Sin(angle), (float)Math.Cos(angle),
            context.Calendar is { } calendar ? (float)calendar.WeightAt(position) : 0f,
            context.Calendar?.WeeksToHarvestAt(position) ?? 0,
            context.Peers is { } peers ? Mean(peers, t, 13) : 0f,
            context.Calendar?.PhaseAt(position) ?? "NONE",
            context.Hub, context.Category, context.Brand, context.Class is { } c ? DemandClassifier.Code(c) : "NONE",
            label);
    }

    private static float Lag(IReadOnlyList<double> values, int t, int k) => t - k >= 0 ? (float)values[t - k] : 0f;

    private static float Mean(IReadOnlyList<double> values, int t, int window)
    {
        var start = Math.Max(0, t - window);
        return t > start ? (float)Enumerable.Range(start, t - start).Average(i => values[i]) : 0f;
    }

    private static float NonZeroRate(IReadOnlyList<double> values, int t, int window)
    {
        var start = Math.Max(0, t - window);
        return t > start ? (float)Enumerable.Range(start, t - start).Count(i => values[i] > 0) / (t - start) : 0f;
    }

    private static float PeriodsSinceDemand(IReadOnlyList<double> values, int t)
    {
        for (var i = t - 1; i >= 0; i--)
        {
            if (values[i] > 0)
            {
                return t - i;
            }
        }

        return t + 1;
    }

    private static float MeanDemandSize(IReadOnlyList<double> values, int t)
    {
        double sum = 0;
        var count = 0;
        for (var i = 0; i < t; i++)
        {
            if (values[i] > 0)
            {
                sum += values[i];
                count++;
            }
        }

        return count == 0 ? 0f : (float)(sum / count);
    }
}
