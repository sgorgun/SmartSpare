using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Tracking;

/// <summary>Everything a training mirrors to the experiment tracker (STAGE_8_PLAN 15.2).</summary>
internal sealed record TrainingRunInput(
    FastTreeSettings Settings,
    TrainingWindow Window,
    BacktestDesign Design,
    TrainingRecord Record,
    string ModelSha256,
    int SeriesCount,
    IReadOnlyList<ClassTraining> Classes,
    IReadOnlyList<MethodScore> Scores,
    IReadOnlyList<OriginScore> Origins,
    IReadOnlyList<MlShare> Shares,
    IReadOnlyDictionary<DemandClass, List<FeatureScore>> Importance,
    IReadOnlyDictionary<DemandClass, List<FeatureScore>> GroupImportance,
    DateTimeOffset Started,
    DateTimeOffset Ended);

/// <summary>
/// A training as a tracked run (STAGE_8_PLAN 15.2):
/// <list type="bullet">
/// <item>parameters: the model's hyperparameters and feature groups, the training window and the backtest design;</item>
/// <item>tags: the reproducibility record (git commit, data SHA-256, seed: 15.7), the model's SHA-256 and each class's model
/// version id;</item>
/// <item>metrics: <c>{set}/{rmsse|mase|bias}/{class}/{method}</c> per backtest set, <c>origin/rmsse/{class}/{method}</c> with one
/// step per origin (1–8, as the plan numbers them), the ML share per class, the grouped importance, the promotion per class and
/// the training's size and duration;</item>
/// <item>files: <c>scores.json</c> (every score, per set and per origin) and <c>importance.json</c> (per feature and per group).</item>
/// </list>
/// Keys use only the characters MLflow accepts.
/// </summary>
internal static partial class TrainingRun
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseLower) },
        WriteIndented = true,
    };

    public static TrackedRun Build(TrainingRunInput input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var settings = input.Settings;
        var parameters = new List<KeyValuePair<string, string>>
        {
            new("trees", Text(settings.Trees)),
            new("leaves", Text(settings.Leaves)),
            new("min_examples_per_leaf", Text(settings.MinExamplesPerLeaf)),
            new("learning_rate", Text(settings.LearningRate)),
            new("tweedie_power", Text(settings.TweediePower)),
            new("seed", Text(settings.Seed)),
            new("features", settings.Features.ToString()),
            new("window_first_week", input.Window.FirstWeek.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
            new("window_weeks", Text(input.Window.Weeks)),
            new("horizon", Text(input.Design.Horizon)),
            new("seasonal_period", Text(input.Design.SeasonalPeriod)),
            new("origins", Text(input.Design.Origins.Count)),
            new("validation_origins", Text(input.Design.ValidationOrigins)),
        };

        var tags = new List<KeyValuePair<string, string>> { new("data_sha256", input.Record.DataSha256), new("model_sha256", input.ModelSha256) };
        if (input.Record.GitCommit is { } commit)
        {
            tags.Add(new("git_commit", commit));
        }

        tags.AddRange(input.Classes.Select(c => new KeyValuePair<string, string>($"model_version/{Key(c.Class)}", Text(c.ModelVersionId))));

        var metrics = new List<TrackedMetric>
        {
            new("training/series", input.SeriesCount, 0),
            new("training/seconds", (input.Ended - input.Started).TotalSeconds, 0),
        };
        foreach (var score in input.Scores)
        {
            var suffix = $"{Key(score.Class)}/{Key(score.Method)}";
            var set = Key(score.Set);
            metrics.Add(new($"{set}/rmsse/{suffix}", score.Rmsse, 0));
            metrics.Add(new($"{set}/mase/{suffix}", score.Mase, 0));
            if (score.Bias is { } bias)
            {
                metrics.Add(new($"{set}/bias/{suffix}", bias, 0));
            }
        }

        metrics.AddRange(input.Origins.Select(o => new TrackedMetric($"origin/rmsse/{Key(o.Class)}/{Key(o.Method)}", o.Rmsse, o.OriginNumber + 1)));
        metrics.AddRange(input.Shares.Select(s => new TrackedMetric($"ml_share/{(s.Class is { } c ? Key(c) : "all")}", s.Share, 0)));
        metrics.AddRange(input.Classes.Select(c => new TrackedMetric($"promoted/{Key(c.Class)}", c.Promoted ? 1 : 0, 0)));
        metrics.AddRange(input.GroupImportance.OrderBy(g => g.Key).SelectMany(g =>
            g.Value.Select(f => new TrackedMetric($"group_importance/{Key(g.Key)}/{Clean(f.Feature)}", f.RmseIncrease, 0))));

        var scores = new { input.Scores, input.Origins, input.Shares, input.Classes };
        var importance = new
        {
            Features = input.Importance.OrderBy(g => g.Key).ToDictionary(g => Key(g.Key), g => g.Value),
            Groups = input.GroupImportance.OrderBy(g => g.Key).ToDictionary(g => Key(g.Key), g => g.Value),
        };
        TrackedArtifact[] artifacts =
        [
            new("scores.json", "application/json", JsonSerializer.SerializeToUtf8Bytes(scores, Json)),
            new("importance.json", "application/json", JsonSerializer.SerializeToUtf8Bytes(importance, Json)),
        ];

        var name = string.Create(CultureInfo.InvariantCulture, $"training {input.Ended.UtcDateTime:yyyy-MM-dd HH:mm} UTC");
        return new TrackedRun(name, input.Started, input.Ended, parameters, tags, metrics, artifacts);
    }

    /// <summary>An enum value as a key part: <c>SeasonalNaive</c> becomes <c>seasonal_naive</c>.</summary>
    public static string Key<T>(T value)
        where T : struct, Enum => JsonNamingPolicy.SnakeCaseLower.ConvertName(value.ToString());

    /// <summary>A free text (a feature's name) as a key part: anything MLflow refuses becomes an underscore.</summary>
    public static string Clean(string text) => NotAllowed().Replace(text, "_");

    private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Text(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    // MLflow's rule for names: alphanumerics, underscores, dashes, periods, spaces, colons and slashes; a part never holds a slash.
    [GeneratedRegex(@"[^A-Za-z0-9_\-. :]")]
    private static partial Regex NotAllowed();
}
