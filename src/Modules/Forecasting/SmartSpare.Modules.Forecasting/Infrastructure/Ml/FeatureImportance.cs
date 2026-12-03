using SmartSpare.Modules.Forecasting.Domain.Forecasting;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Ml;

/// <summary>A feature's permutation importance: how much the RMSE rises when its values are shuffled (mean and spread of the repeats).</summary>
internal sealed record FeatureScore(string Feature, double RmseIncrease, double RmseIncreaseStd);

/// <summary>
/// Permutation Feature Importance (STAGE_8_PLAN 15.3, PR 8f2b2): on the validation rows, each feature the model reads is shuffled
/// across the rows (seeded, <see cref="Repeats"/> times) and the rise of the RMSE in units is its importance. A categorical feature
/// is shuffled as a whole, not per one-hot slot, so the importance is per feature as the planner knows it. Computed per group of
/// rows (the demand classes), from one prediction per permutation; the same model, rows and seed give the same scores.
/// </summary>
internal static class FeatureImportance
{
    public const int Repeats = 3;

    /// <summary>The model's features, each with a way to take its value from another row.</summary>
    public static IReadOnlyList<(string Name, Func<FeatureVector, FeatureVector, FeatureVector> Take)> Features { get; } =
    [
        ("Lag1", (r, d) => r with { Lag1 = d.Lag1 }),
        ("Lag2", (r, d) => r with { Lag2 = d.Lag2 }),
        ("Lag4", (r, d) => r with { Lag4 = d.Lag4 }),
        ("Lag13", (r, d) => r with { Lag13 = d.Lag13 }),
        ("LagSeason", (r, d) => r with { LagSeason = d.LagSeason }),
        ("Mean4", (r, d) => r with { Mean4 = d.Mean4 }),
        ("Mean13", (r, d) => r with { Mean13 = d.Mean13 }),
        ("MeanSeason", (r, d) => r with { MeanSeason = d.MeanSeason }),
        ("NonZeroRate13", (r, d) => r with { NonZeroRate13 = d.NonZeroRate13 }),
        ("NonZeroRateSeason", (r, d) => r with { NonZeroRateSeason = d.NonZeroRateSeason }),
        ("PeriodsSinceDemand", (r, d) => r with { PeriodsSinceDemand = d.PeriodsSinceDemand }),
        ("MeanDemandSize", (r, d) => r with { MeanDemandSize = d.MeanDemandSize }),
        ("SeasonPosition", (r, d) => r with { SeasonSin = d.SeasonSin, SeasonCos = d.SeasonCos }),
        ("SeasonWeight", (r, d) => r with { SeasonWeight = d.SeasonWeight }),
        ("WeeksToHarvest", (r, d) => r with { WeeksToHarvest = d.WeeksToHarvest }),
        ("SeasonPhase", (r, d) => r with { SeasonPhase = d.SeasonPhase }),
        ("PeerMean13", (r, d) => r with { PeerMean13 = d.PeerMean13 }),
        ("Horizon", (r, d) => r with { Horizon = d.Horizon }),
        ("Hub", (r, d) => r with { Hub = d.Hub }),
        ("Category", (r, d) => r with { Category = d.Category }),
        ("Brand", (r, d) => r with { Brand = d.Brand }),
        ("DemandClass", (r, d) => r with { DemandClass = d.DemandClass }),
    ];

    /// <summary>
    /// The feature groups shuffled at once (15.18): correlated features hide each other when shuffled one at a time, so a group
    /// takes every feature of it from the same other row. Calendar, category and peer demand are the groups 8f2a added; the two
    /// history groups show how much the model rests on the series' own past.
    /// </summary>
    public static IReadOnlyList<(string Name, IReadOnlyList<string> Features)> Groups { get; } =
    [
        ("Calendar", ["SeasonWeight", "WeeksToHarvest", "SeasonPhase"]),
        ("Category", ["Category"]),
        ("PeerDemand", ["PeerMean13"]),
        ("SeasonalHistory", ["LagSeason", "MeanSeason", "NonZeroRateSeason", "SeasonPosition"]),
        ("RecentHistory", ["Lag1", "Lag2", "Lag4", "Lag13", "Mean4", "Mean13", "NonZeroRate13", "PeriodsSinceDemand", "MeanDemandSize"]),
    ];

    /// <summary>
    /// The importance of every feature in each group of rows, most important first. <paramref name="actual"/> is each row's
    /// observed demand; <paramref name="groupOf"/> names a row's group (a demand class).
    /// </summary>
    public static Dictionary<TGroup, List<FeatureScore>> Compute<TGroup>(
        byte[] model, IReadOnlyList<FeatureVector> rows, IReadOnlyList<double> actual, Func<int, TGroup> groupOf, int seed)
        where TGroup : notnull =>
        Shuffle(Features, model, rows, actual, groupOf, seed);

    /// <summary>
    /// The grouped importance (15.18): each of <see cref="Groups"/> shuffled as a whole, one permutation for all its features,
    /// with the same seed, repeats and measure as <see cref="Compute{TGroup}"/>.
    /// </summary>
    public static Dictionary<TGroup, List<FeatureScore>> ComputeGroups<TGroup>(
        byte[] model, IReadOnlyList<FeatureVector> rows, IReadOnlyList<double> actual, Func<int, TGroup> groupOf, int seed)
        where TGroup : notnull
    {
        var takes = Features.ToDictionary(f => f.Name, f => f.Take, StringComparer.Ordinal);
        var shuffles = Groups.Select(g => (g.Name, Take: (Func<FeatureVector, FeatureVector, FeatureVector>)((r, d) =>
            g.Features.Aggregate(r, (current, feature) => takes[feature](current, d))))).ToList();
        return Shuffle(shuffles, model, rows, actual, groupOf, seed);
    }

    private static Dictionary<TGroup, List<FeatureScore>> Shuffle<TGroup>(
        IReadOnlyList<(string Name, Func<FeatureVector, FeatureVector, FeatureVector> Take)> shuffles,
        byte[] model, IReadOnlyList<FeatureVector> rows, IReadOnlyList<double> actual, Func<int, TGroup> groupOf, int seed)
        where TGroup : notnull
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(actual);
        ArgumentNullException.ThrowIfNull(groupOf);
        var groups = Enumerable.Range(0, rows.Count).GroupBy(groupOf).ToDictionary(g => g.Key, g => g.ToArray());
        var baseline = Rmse(FastTreeModel.Predict(model, rows), actual, groups);
        var increases = groups.Keys.ToDictionary(g => g, _ => new List<(string, double[])>());

#pragma warning disable S2245 // A seeded generator is the point: the same seed must draw the same permutations (reproducibility), not secrecy.
        var random = new Random(seed);
#pragma warning restore S2245
        foreach (var (name, take) in shuffles)
        {
            var perGroup = groups.Keys.ToDictionary(g => g, _ => new double[Repeats]);
            for (var repeat = 0; repeat < Repeats; repeat++)
            {
                var order = Enumerable.Range(0, rows.Count).ToArray();
                random.Shuffle(order);
                var shuffled = rows.Select((r, k) => take(r, rows[order[k]])).ToList();
                var rmse = Rmse(FastTreeModel.Predict(model, shuffled), actual, groups);
                foreach (var g in groups.Keys)
                {
                    perGroup[g][repeat] = rmse[g] - baseline[g];
                }
            }

            foreach (var g in groups.Keys)
            {
                increases[g].Add((name, perGroup[g]));
            }
        }

        return increases.ToDictionary(
            kv => kv.Key,
            kv => kv.Value.Select(x => new FeatureScore(x.Item1, x.Item2.Average(), StandardDeviation(x.Item2)))
                .OrderByDescending(s => s.RmseIncrease).ThenBy(s => s.Feature, StringComparer.Ordinal).ToList());
    }

    private static Dictionary<TGroup, double> Rmse<TGroup>(float[] predicted, IReadOnlyList<double> actual, Dictionary<TGroup, int[]> groups)
        where TGroup : notnull =>
        groups.ToDictionary(g => g.Key, g => Math.Sqrt(g.Value.Average(k => (actual[k] - predicted[k]) * (actual[k] - predicted[k]))));

    private static double StandardDeviation(double[] values)
    {
        var mean = values.Average();
        return Math.Sqrt(values.Sum(v => (v - mean) * (v - mean)) / values.Length);
    }
}
