using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// The hyperparameter search at 2,000 SKUs (STAGE_8_PLAN 15.1, PR 8f2b1): run only by <c>tools/ml_backtest.sh</c> with
/// <c>CATEGORY=HyperparameterSearch</c> in its own CI job. 24 seeded trials on the validation origins 1–6, the chosen set and its
/// learning curve, written to <c>search.md</c>, <c>trials.csv</c> and <c>curve.csv</c>. The summary says whether
/// <see cref="FastTreeSettings.Chosen"/> still matches the search's choice.
/// </summary>
[Trait("Category", "HyperparameterSearch")]
public sealed class FullSearchTests
{
    /// <summary>
    /// The search's time budget: 80 minutes since trial 21 (64.8 minutes on one run against the former 50; owner, STAGE_8_PLAN
    /// 15.31), below the job's 90.
    /// </summary>
    private static readonly TimeSpan Budget = TimeSpan.FromMinutes(80);

    [Fact]
    public async Task The_search_scores_every_trial_on_validation_within_the_time_budget()
    {
        var connection = Environment.GetEnvironmentVariable("FULL_BACKTEST_CONNECTION");
        Assert.SkipWhen(string.IsNullOrEmpty(connection), "Runs only in the ml-search CI job (tools/ml_backtest.sh).");
        var output = Environment.GetEnvironmentVariable("FULL_BACKTEST_OUTPUT") ?? ".";
        var ct = TestContext.Current.CancellationToken;

        await using var context = ForecastingDatabase.Instance.CreateContext(connection);
        var tuner = new ModelTuner(context, EvaluationRun.Clock(), NullLogger<ModelTuner>.Instance);
        var outcome = await tuner.SearchAsync(HyperparameterSearch.DefaultTrials, FastTreeSettings.Default.Seed, ct);
        await WriteAsync(output, outcome, ct);

        outcome.Duration.ShouldBeLessThan(Budget, "the search stays within its time budget");
        outcome.Trials.Count.ShouldBe(HyperparameterSearch.DefaultTrials);
        outcome.Curve.Count.ShouldBe(HyperparameterSearch.CurveTrees.Count);
    }

    private static async Task WriteAsync(string output, SearchOutcome outcome, CancellationToken ct)
    {
        Directory.CreateDirectory(output);
        var start = outcome.Trials[0];
        var chosen = outcome.Chosen;
        var code = FastTreeSettings.Chosen;
        var matches = code.Trees == chosen.Set.Trees && code.Leaves == chosen.Set.Leaves && code.MinExamplesPerLeaf == chosen.Set.MinExamplesPerLeaf
                      && Math.Abs(code.LearningRate - chosen.Set.LearningRate) < 1e-9 && Math.Abs(code.TweediePower - chosen.Set.TweediePower) < 1e-9;

        var md = new StringBuilder();
        md.Append(CultureInfo.InvariantCulture, $"## Hyperparameter search\n\n{outcome.Trials.Count} trials on {outcome.SeriesCount} series, validation origins 1-6 only, {outcome.Duration.TotalMinutes:0.0} min.\n\n");
        md.Append(CultureInfo.InvariantCulture,
            $"Chosen: trial {chosen.Trial} ({Describe(chosen.Set)}), validation RMSSE {chosen.ValidationRmsse:0.0000} against {start.ValidationRmsse:0.0000} for trial 0 (ADR 0034's set): {(start.ValidationRmsse - chosen.ValidationRmsse) / start.ValidationRmsse:+0.0%;-0.0%;0.0%} better.\n\n");
        if (matches)
        {
            md.Append("`FastTreeSettings.Chosen` matches this choice.\n\n");
        }
        else
        {
            var inCode = new HyperparameterSet(code.Trees, code.Leaves, code.MinExamplesPerLeaf, code.LearningRate, code.TweediePower);
            md.Append(CultureInfo.InvariantCulture, $"**`FastTreeSettings.Chosen` differs from this choice** (code: {Describe(inCode)}); update it and ML_REPORT.md.\n\n");
        }

        var trials = new StringBuilder("trial,trees,leaves,min_examples_per_leaf,learning_rate,tweedie_power,validation_rmsse,validation_mase\n");
        md.Append("| Trial | Trees | Leaves | Min per leaf | Learning rate | Tweedie power | Validation RMSSE | Validation MASE |\n|---:|---:|---:|---:|---:|---:|---:|---:|\n");
        foreach (var t in outcome.Trials.OrderBy(t => t.ValidationRmsse).ThenBy(t => t.Set.Trees).ThenBy(t => t.Trial))
        {
            var mark = t.Trial == chosen.Trial ? " **chosen**" : t.Trial == 0 ? " (ADR 0034)" : string.Empty;
            trials.Append(CultureInfo.InvariantCulture, $"{t.Trial},{t.Set.Trees},{t.Set.Leaves},{t.Set.MinExamplesPerLeaf},{t.Set.LearningRate},{t.Set.TweediePower},{t.ValidationRmsse:0.0000},{t.ValidationMase:0.0000}\n");
            md.Append(CultureInfo.InvariantCulture,
                $"| {t.Trial}{mark} | {t.Set.Trees} | {t.Set.Leaves} | {t.Set.MinExamplesPerLeaf} | {t.Set.LearningRate:0.0000} | {t.Set.TweediePower:0.00} | {t.ValidationRmsse:0.0000} | {t.ValidationMase:0.0000} |\n");
        }

        var curve = new StringBuilder("trees,validation_rmsse,training_rmse,validation_rmse,trained_trees,last_tree_leaves,last_tree_gain\n");
        md.Append("\n### Learning curve of the chosen set\n\nValidation RMSSE over origins 1-6; RMSE in units on the training rows and the forecast rows of origin 6.\n\n");
        md.Append("| Trees | Validation RMSSE | Training RMSE | Validation RMSE |\n|---:|---:|---:|---:|\n");
        foreach (var p in outcome.Curve)
        {
            curve.Append(CultureInfo.InvariantCulture, $"{p.Trees},{p.ValidationRmsse:0.0000},{p.TrainingRmse:0.0000},{p.ValidationRmse:0.0000},{p.Trained?.Trees},{p.Trained?.LastTreeLeaves},{p.Trained?.LastTreeGain:0.0000}\n");
            md.Append(CultureInfo.InvariantCulture, $"| {p.Trees} | {p.ValidationRmsse:0.0000} | {p.TrainingRmse:0.000} | {p.ValidationRmse:0.000} |\n");
        }

        await File.WriteAllTextAsync(Path.Combine(output, "trials.csv"), trials.ToString(), ct);
        await File.WriteAllTextAsync(Path.Combine(output, "curve.csv"), curve.ToString(), ct);
        await File.WriteAllTextAsync(Path.Combine(output, "search.md"), md.ToString(), ct);
    }

    private static string Describe(HyperparameterSet s) => string.Create(CultureInfo.InvariantCulture,
        $"{s.Trees} trees, {s.Leaves} leaves, {s.MinExamplesPerLeaf} per leaf, learning rate {s.LearningRate:0.0000}, Tweedie {s.TweediePower:0.00}");
}
