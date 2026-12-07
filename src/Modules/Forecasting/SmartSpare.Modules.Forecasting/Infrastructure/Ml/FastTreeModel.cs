using System.IO.Compression;
using System.Security.Cryptography;
using Microsoft.ML;
using Microsoft.ML.Trainers.FastTree;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Ml;

/// <summary>
/// The FastTree hyperparameters (STAGE_8_PLAN 3.2). <see cref="Default"/> is ADR 0034's starting set, trial 0 of the search of
/// 15.1 (8f2).
/// </summary>
internal sealed record FastTreeSettings(int Trees, int Leaves, int MinExamplesPerLeaf, double LearningRate, double TweediePower, int Seed)
{
    public static FastTreeSettings Default { get; } = new(300, 31, 20, 0.05, 1.5, 2026);

    /// <summary>
    /// The set the training job uses: the chosen trial of the search on E1 (ML_REPORT.md section 4, the CI job "Hyperparameter
    /// search at 2,000 SKUs", which reports when the code no longer matches its choice). Trial 21, chosen after the numerical
    /// defect of finding F12 was fixed (ADR 0034 amendment 8): validation RMSSE 0.6390 against 0.6767 for trial 0, ADR 0034's
    /// <see cref="Default"/>. Trial 1 (150 trees) was the choice of the searches the defect distorted.
    /// </summary>
    public static FastTreeSettings Chosen { get; } = new(500, 64, 40, 0.0655, 1.86, 2026);

    /// <summary>The feature groups the model uses (STAGE_8_PLAN 15.15); all of them unless an ablation switches one off.</summary>
    [System.Text.Json.Serialization.JsonConverter(typeof(System.Text.Json.Serialization.JsonStringEnumConverter<FeatureGroups>))]
    public FeatureGroups Features { get; init; } = FeatureGroups.All;

    /// <summary>
    /// The encoding variant of the preprocessing ablation (STAGE_8_PLAN 15.12): FastTree's own categorical splits over the
    /// one-hot columns (a split may group several categories) instead of one category per split. Off for the served model.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool CategoricalSplit { get; init; }

    /// <summary>The feature-selection variant of the ablation (15.12): columns left out of the model. None for the served model.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? ExcludedFeatures { get; init; }
}

/// <summary>
/// A trained model: the ML.NET zip, its hash over the zip's entries (ADR 0034 amendment 4), the settings, the row count and what
/// the trained ensemble holds.
/// </summary>
internal sealed record TrainedModel(byte[] Content, string Sha256, FastTreeSettings Settings, int TrainingRows, EnsembleStats Ensemble);

/// <summary>
/// The trained tree ensemble as FastTree built it: the number of trees (which can fall short of <see cref="FastTreeSettings.Trees"/>
/// only if the boosting ended early), and the last tree's leaves and summed split gain.
/// </summary>
internal sealed record EnsembleStats(int Trees, int LastTreeLeaves, double LastTreeGain);

/// <summary>The row ML.NET reads; mirrors <see cref="FeatureVector"/>.</summary>
internal sealed class ModelRow
{
    public float Lag1 { get; set; }

    public float Lag2 { get; set; }

    public float Lag4 { get; set; }

    public float Lag13 { get; set; }

    public float LagSeason { get; set; }

    public float Mean4 { get; set; }

    public float Mean13 { get; set; }

    public float MeanSeason { get; set; }

    public float NonZeroRate13 { get; set; }

    public float NonZeroRateSeason { get; set; }

    public float PeriodsSinceDemand { get; set; }

    public float MeanDemandSize { get; set; }

    public float SeasonSin { get; set; }

    public float SeasonCos { get; set; }

    public float SeasonWeight { get; set; }

    public float WeeksToHarvest { get; set; }

    public float PeerMean13 { get; set; }

    public float Horizon { get; set; }

    public string SeasonPhase { get; set; } = string.Empty;

    public string Hub { get; set; } = string.Empty;

    public string Category { get; set; } = string.Empty;

    public string Brand { get; set; } = string.Empty;

    public string DemandClass { get; set; } = string.Empty;

    public float Label { get; set; }
}

/// <summary>The model's output for a row: the expected demand of the target period.</summary>
internal sealed class ModelScore
{
    public float Score { get; set; }
}

/// <summary>
/// One global FastTree model with the Tweedie loss over the rows of <see cref="FeatureBuilder"/> (STAGE_8_PLAN 3.2, ADR 0034):
/// the categorical descriptors are one-hot encoded, the numeric features enter as they are (trees need no scaling). Training
/// is single-threaded and seeded, and the rows keep their order, so the same rows and settings give the same model
/// (ADR 0034 amendment 4). Prediction transforms all rows in one batch.
/// </summary>
internal static class FastTreeModel
{
    private static readonly string[] NumericColumns =
    [
        nameof(ModelRow.Lag1), nameof(ModelRow.Lag2), nameof(ModelRow.Lag4), nameof(ModelRow.Lag13), nameof(ModelRow.LagSeason),
        nameof(ModelRow.Mean4), nameof(ModelRow.Mean13), nameof(ModelRow.MeanSeason), nameof(ModelRow.NonZeroRate13),
        nameof(ModelRow.NonZeroRateSeason), nameof(ModelRow.PeriodsSinceDemand), nameof(ModelRow.MeanDemandSize),
        nameof(ModelRow.SeasonSin), nameof(ModelRow.SeasonCos), nameof(ModelRow.SeasonWeight), nameof(ModelRow.WeeksToHarvest),
        nameof(ModelRow.PeerMean13), nameof(ModelRow.Horizon),
    ];

    /// <summary>
    /// The largest output of one tree, in log space (finding F12, STAGE_8_PLAN 12.1). FastTreeTweedie sets a leaf whose rows all
    /// have zero demand to log(0) = −∞, clamped to ±<c>MaximumTreeOutput</c> (ML.NET's default 100), so such rows' scores fall by 100
    /// a round; at about −854 the Tweedie gradient's exp((1 − p)·s) overflows, 0 · ∞ gives NaN, the root gain is NaN, and every later
    /// round grows no tree (origin 6 of E1 stopped at 131 trees of 150). At 1 the score moves at most one unit a tree, so the bound
    /// <see cref="ScoreBound"/> stays finite for every set of the search.
    /// </summary>
    public const double MaximumTreeOutput = 1.0;

    /// <summary>The largest exponent the Tweedie gradient can reach: trees × the largest output × max(|1 − p|, |2 − p|).</summary>
    public static double ScoreBound(FastTreeSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        return settings.Trees * MaximumTreeOutput * Math.Max(Math.Abs(1 - settings.TweediePower), Math.Abs(2 - settings.TweediePower));
    }

    /// <summary>exp(x) overflows a double above about 709.78.</summary>
    public const double OverflowExponent = 709.78;

    private static readonly string[] CategoricalColumns =
        [nameof(ModelRow.SeasonPhase), nameof(ModelRow.Hub), nameof(ModelRow.Category), nameof(ModelRow.Brand), nameof(ModelRow.DemandClass)];

    /// <param name="rows">The training rows, in their fixed order.</param>
    /// <param name="settings">The hyperparameters.</param>
    /// <param name="log">Receives ML.NET's info and warning messages (a diagnostic of finding F12); none by default.</param>
    public static TrainedModel Train(IReadOnlyList<FeatureVector> rows, FastTreeSettings settings, Action<string>? log = null)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(settings);
        if (rows.Count == 0)
        {
            throw new ArgumentException("A model needs training rows.", nameof(rows));
        }

        if (ScoreBound(settings) >= OverflowExponent)
        {
            throw new ArgumentException($"{settings.Trees} trees at Tweedie power {settings.TweediePower} can overflow the gradient (finding F12).", nameof(settings));
        }

        var ml = new MLContext(seed: settings.Seed);
        if (log is not null)
        {
            ml.Log += (_, e) =>
            {
                if (e.Kind is Microsoft.ML.Runtime.ChannelMessageKind.Warning or Microsoft.ML.Runtime.ChannelMessageKind.Info)
                {
                    log($"{e.Kind}: {e.Message}");
                }
            };
        }

        var data = ml.Data.LoadFromEnumerable(rows.Select(ToModelRow));
        var excluded = settings.ExcludedFeatures ?? [];
        var encoded = CategoricalColumns.Where(c => !excluded.Contains(c)).Select(c => new InputOutputColumnPair(c + "Encoded", c)).ToArray();
        var pipeline = ml.Transforms.Categorical.OneHotEncoding(encoded)
            .Append(ml.Transforms.Concatenate("Features", [.. NumericColumns.Where(c => !excluded.Contains(c)), .. encoded.Select(e => e.OutputColumnName)]))
            .Append(ml.Regression.Trainers.FastTreeTweedie(new FastTreeTweedieTrainer.Options
            {
                LabelColumnName = nameof(ModelRow.Label),
                FeatureColumnName = "Features",
                NumberOfTrees = settings.Trees,
                NumberOfLeaves = settings.Leaves,
                MinimumExampleCountPerLeaf = settings.MinExamplesPerLeaf,
                LearningRate = settings.LearningRate,
                Index = settings.TweediePower,
                MaximumTreeOutput = MaximumTreeOutput,
                NumberOfThreads = 1,
                CategoricalSplit = settings.CategoricalSplit,
            }));

        var model = pipeline.Fit(data);
        using var stream = new MemoryStream();
        ml.Model.Save(model, data.Schema, stream);
        var content = stream.ToArray();
        var trees = model.LastTransformer.Model.TrainedTreeEnsemble.Trees;
        var stats = trees.Count == 0
            ? new EnsembleStats(0, 0, 0)
            : new EnsembleStats(trees.Count, trees[^1].NumberOfLeaves, trees[^1].SplitGains.Sum());
        return new TrainedModel(content, Hash(content), settings, rows.Count, stats);
    }

    /// <summary>The model's forecasts for <paramref name="rows"/>, in their order, floored at zero.</summary>
    public static float[] Predict(byte[] content, IReadOnlyList<FeatureVector> rows)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(rows);
        if (rows.Count == 0)
        {
            return [];
        }

        var ml = new MLContext(seed: 0);
        using var stream = new MemoryStream(content, writable: false);
        var model = ml.Model.Load(stream, out _);
        var scored = model.Transform(ml.Data.LoadFromEnumerable(rows.Select(ToModelRow)));
        return [.. ml.Data.CreateEnumerable<ModelScore>(scored, reuseRowObject: false).Select(s => Math.Max(0f, s.Score))];
    }

    /// <summary>
    /// The SHA-256 of a saved model over its entries' names and contents in ordinal name order, not over the zip container,
    /// whose timestamps change from one save to the next (ADR 0034 amendment 4).
    /// </summary>
    public static string Hash(byte[] content)
    {
        ArgumentNullException.ThrowIfNull(content);
        using var zip = new ZipArchive(new MemoryStream(content, writable: false), ZipArchiveMode.Read);
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (var entry in zip.Entries.OrderBy(e => e.FullName, StringComparer.Ordinal))
        {
            sha.AppendData(System.Text.Encoding.UTF8.GetBytes(entry.FullName + "\n"));
            using var entryStream = entry.Open();
            using var buffer = new MemoryStream();
            entryStream.CopyTo(buffer);
            sha.AppendData(buffer.ToArray());
        }

        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }

    internal static ModelRow ToModelRow(FeatureVector v) => new()
    {
        Lag1 = v.Lag1,
        Lag2 = v.Lag2,
        Lag4 = v.Lag4,
        Lag13 = v.Lag13,
        LagSeason = v.LagSeason,
        Mean4 = v.Mean4,
        Mean13 = v.Mean13,
        MeanSeason = v.MeanSeason,
        NonZeroRate13 = v.NonZeroRate13,
        NonZeroRateSeason = v.NonZeroRateSeason,
        PeriodsSinceDemand = v.PeriodsSinceDemand,
        MeanDemandSize = v.MeanDemandSize,
        SeasonSin = v.SeasonSin,
        SeasonCos = v.SeasonCos,
        SeasonWeight = v.SeasonWeight,
        WeeksToHarvest = v.WeeksToHarvest,
        PeerMean13 = v.PeerMean13,
        SeasonPhase = v.SeasonPhase,
        Horizon = v.Horizon,
        Hub = v.Hub,
        Category = v.Category,
        Brand = v.Brand,
        DemandClass = v.DemandClass,
        Label = v.Label,
    };
}
