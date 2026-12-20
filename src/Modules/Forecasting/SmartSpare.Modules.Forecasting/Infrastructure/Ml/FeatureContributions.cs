using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Trainers;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Ml;

/// <summary>One feature's contribution to one forecast, in the model's raw score (the log of the forecast, Tweedie's link).</summary>
internal sealed record FeatureContribution(string Feature, double Contribution);

/// <summary>
/// Why the model forecast what it did for one row: the forecast, the raw score it is the exponential of, and every feature's
/// contribution to that score, largest in size first.
/// </summary>
internal sealed record RowExplanation(int SeriesIndex, int Horizon, double Forecast, double RawScore, IReadOnlyList<FeatureContribution> Contributions);

/// <summary>A feature's contributions over many rows: the mean of their size and the mean with their sign.</summary>
internal sealed record ContributionSummary(string Feature, double MeanAbsolute, double Mean, int Rows);

/// <summary>
/// Local, per-forecast explanation of the FastTree model with ML.NET's own feature contribution calculation
/// (<c>CalculateFeatureContribution</c>), read-only on a trained model: for a tree ensemble, a feature's contribution to a row
/// is, at every node on the row's path that splits on the feature, the change in the tree's output when the other branch is
/// taken, summed over the trees. It is related to SHAP values (both attribute a tree ensemble's score to its features along
/// the decision path) but is not the same: it does not average over feature orderings, so the contributions do not add up to
/// the score exactly. The contributions are in the raw score, the log of the forecast under the Tweedie loss; a positive one
/// raises the forecast. One-hot slots are summed back into their categorical feature, and the season's sine and cosine into
/// <c>SeasonPosition</c>, so the names match <see cref="FeatureImportance"/>. Deterministic: the same model and rows give the
/// same contributions.
/// </summary>
internal static class FeatureContributions
{
    /// <summary>Explains every row; <paramref name="rows"/> are built by <see cref="FeatureBuilder"/> for the model's features.</summary>
    public static IReadOnlyList<RowExplanation> Explain(byte[] model, IReadOnlyList<FeatureVector> rows)
    {
        ArgumentNullException.ThrowIfNull(model);
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count == 0)
        {
            return [];
        }

        var ml = new MLContext(seed: 0);
        using var stream = new MemoryStream(model, writable: false);
        var loaded = ml.Model.Load(stream, out _);
        var predictor = (loaded as TransformerChain<ITransformer>)?.LastTransformer as ISingleFeaturePredictionTransformer<ICalculateFeatureContribution>
            ?? throw new InvalidOperationException("The model's last step is not a tree ensemble that can explain its features.");

        var scored = loaded.Transform(ml.Data.LoadFromEnumerable(rows.Select(FastTreeModel.ToModelRow)));
        var slots = SlotFeatures(scored.Schema[predictor.FeatureColumnName]);
        var contributions = ml.Transforms.CalculateFeatureContribution(predictor, slots.Length, slots.Length, normalize: false)
            .Fit(scored).Transform(scored);

        var result = new List<RowExplanation>(rows.Count);
        var k = 0;
        foreach (var row in ml.Data.CreateEnumerable<ContributedRow>(contributions, reuseRowObject: false))
        {
            var perFeature = new Dictionary<string, double>(StringComparer.Ordinal);
            for (var slot = 0; slot < slots.Length; slot++)
            {
                perFeature[slots[slot]] = perFeature.GetValueOrDefault(slots[slot]) + row.FeatureContributions[slot];
            }

            var ordered = perFeature.Select(kv => new FeatureContribution(kv.Key, kv.Value))
                .OrderByDescending(c => Math.Abs(c.Contribution)).ThenBy(c => c.Feature, StringComparer.Ordinal).ToList();
            result.Add(new RowExplanation(rows[k].SeriesIndex, rows[k].Horizon, Math.Max(0, row.Score), Math.Log(Math.Max(row.Score, float.Epsilon)), ordered));
            k++;
        }

        return result;
    }

    /// <summary>
    /// Every feature's contributions summarised per group of rows (the demand classes): the mean size, which ranks the features,
    /// and the mean with its sign, which says whether the feature mostly raises or lowers the forecasts of the group.
    /// </summary>
    public static Dictionary<TGroup, List<ContributionSummary>> Summarise<TGroup>(IReadOnlyList<RowExplanation> rows, Func<int, TGroup> groupOf)
        where TGroup : notnull
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(groupOf);
        return Enumerable.Range(0, rows.Count).GroupBy(groupOf).ToDictionary(
            g => g.Key,
            g => g.SelectMany(k => rows[k].Contributions).GroupBy(c => c.Feature, StringComparer.Ordinal)
                .Select(f => new ContributionSummary(f.Key, f.Average(c => Math.Abs(c.Contribution)), f.Average(c => c.Contribution), f.Count()))
                .OrderByDescending(s => s.MeanAbsolute).ThenBy(s => s.Feature, StringComparer.Ordinal).ToList());
    }

    /// <summary>
    /// The showcase series of the report, by a rule fixed before any contribution was computed: for each demand class a series
    /// is served by, the series with the most demand over the window (ties to the lower hub, then the lower demand key). The
    /// busiest series of a class is the one a planner is most likely to ask about.
    /// </summary>
    public static IReadOnlyList<int> Showcase(IReadOnlyList<SeriesResult> series, IReadOnlyList<IReadOnlyList<double>> values)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(values);
        return [.. Enumerable.Range(0, series.Count).GroupBy(i => series[i].Class).OrderBy(g => g.Key)
            .Select(g => g.OrderByDescending(i => values[i].Sum()).ThenBy(i => series[i].WarehouseId).ThenBy(i => series[i].GroupId).First())];
    }

    /// <summary>The feature each slot of the model's feature vector belongs to.</summary>
    private static string[] SlotFeatures(DataViewSchema.Column column)
    {
        var names = default(VBuffer<ReadOnlyMemory<char>>);
        column.GetSlotNames(ref names);
        return [.. names.DenseValues().Select(n => Feature(n.ToString()))];
    }

    /// <summary>"HubEncoded.VLN" → "Hub"; "SeasonSin" and "SeasonCos" → "SeasonPosition"; a numeric column keeps its name.</summary>
    internal static string Feature(string slot)
    {
        var name = slot.Split('.', 2)[0];
        if (name.EndsWith("Encoded", StringComparison.Ordinal))
        {
            name = name[..^"Encoded".Length];
        }

        return name is "SeasonSin" or "SeasonCos" ? "SeasonPosition" : name;
    }
}

/// <summary>A scored row with its feature contributions, as ML.NET's calculation writes them.</summary>
internal sealed class ContributedRow
{
    public float Score { get; set; }

    public float[] FeatureContributions { get; set; } = [];
}
