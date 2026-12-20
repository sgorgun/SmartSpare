using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;
using SmartSpare.Modules.Forecasting.Infrastructure.Runs;
using SmartSpare.Modules.Forecasting.Infrastructure.Tracking;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// The full backtest on the demo data (STAGE_8_PLAN 4.2, ADR 0034 amendment 4): run only by <c>tools/ml_backtest.sh</c> in its
/// own CI job, against a database it prepared (T001 at 2,000 SKUs, Forecasting's copies filled from the ledger). Trains with
/// the chosen settings (FastTreeSettings.Chosen, PR 8f2b1), then runs the ablation of the feature groups (STAGE_8_PLAN 15.15). Writes, for the validation origins
/// only: the share of series whose chosen method uses the model, RMSSE and bias per class and method, every method's figures,
/// and the ablation (STAGE_8_PLAN 15.16), to <c>backtest.md</c>, <c>backtest.csv</c>, <c>choices.csv</c> and
/// <c>ablation.csv</c>. A class with fewer than 30 series is marked as a small sample wherever it appears. The test results
/// stay stored and are reported once, for the final configuration.
/// </summary>
[Trait("Category", "FullBacktest")]
public sealed class FullBacktestTests
{
    /// <summary>The time budget for training and the backtest (the CI job itself stops at 45 minutes).</summary>
    private static readonly TimeSpan Budget = TimeSpan.FromMinutes(20);

    /// <summary>
    /// The time budget for the ablation's five feature sets on the six validation origins: 25 minutes since trial 21 (500 trees,
    /// 64 leaves; 16.0 minutes on one run against the former 15; owner, STAGE_8_PLAN 15.30). The job's 45 minutes still hold.
    /// </summary>
    private static readonly TimeSpan AblationBudget = TimeSpan.FromMinutes(25);

    /// <summary>The time budget for the two preprocessing variants of 15.12 on the six validation origins (with the ablation only).</summary>
    private static readonly TimeSpan VariantBudget = TimeSpan.FromMinutes(15);

    /// <summary>NFR02 at 2,000 SKUs (STAGE_8_PLAN 7): the run's budget is 6 s; CI asserts 15 s for the runners' noise.</summary>
    private static readonly TimeSpan RunBudget = TimeSpan.FromSeconds(15);

    private static readonly Dictionary<ForecastMethod, ForecastMethodKind> Kinds =
        Enum.GetValues<ForecastMethodKind>().ToDictionary(ModelTrainer.ToStored);

    [Fact]
    public async Task The_demo_data_backtests_every_method_within_the_time_budget()
    {
        var connection = Environment.GetEnvironmentVariable("FULL_BACKTEST_CONNECTION");
        Assert.SkipWhen(string.IsNullOrEmpty(connection), "Runs only in the ml-backtest CI job (tools/ml_backtest.sh).");
        var output = Environment.GetEnvironmentVariable("FULL_BACKTEST_OUTPUT") ?? ".";
        var ct = TestContext.Current.CancellationToken;

        await using var context = ForecastingDatabase.Instance.CreateContext(connection);
        var trainer = new ModelTrainer(context, new EfUnitOfWork<ForecastingDbContext>(context), new DatabaseModelStore(context),
            new NullExperimentTracker(), EvaluationRun.Clock(), NullLogger<ModelTrainer>.Instance);
        var outcome = await trainer.TrainAsync(FastTreeSettings.Chosen, ct, EvaluationRun.UnscoredWeeks());
        IReadOnlyList<AblationScore> ablation = [];
        var ablationTime = TimeSpan.Zero;
        if (EvaluationRun.WithAblation)
        {
            var ablationStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            ablation = await trainer.AblateAsync(FastTreeSettings.Chosen, ModelTrainer.AblationSets, ct);
            ablationTime = System.Diagnostics.Stopwatch.GetElapsedTime(ablationStarted);
        }

        // The preprocessing variants (STAGE_8_PLAN 15.12): only where the ablation runs (push, nightly, manual), never on a PR.
        IReadOnlyList<VariantScore> variants = [];
        var variantTime = TimeSpan.Zero;
        if (EvaluationRun.WithAblation)
        {
            var variantsStarted = System.Diagnostics.Stopwatch.GetTimestamp();
            variants = await trainer.AblateVariantsAsync(ModelTrainer.PreprocessingVariants(FastTreeSettings.Chosen), ct);
            variantTime = System.Diagnostics.Stopwatch.GetElapsedTime(variantsStarted);
        }

        var ids = outcome.Classes.Select(c => c.ModelVersionId).ToList();
        var rows = await context.Set<BenchmarkResult>().AsNoTracking().Where(b => ids.Contains(b.ModelVersionId) && b.OriginSet == "validation")
            .OrderBy(b => b.DemandClassCode).ThenBy(b => b.OriginSet).ThenBy(b => b.Rmsse).ToListAsync(ct);
        var series = await context.Set<BacktestSeries>().AsNoTracking().Where(s => ids.Contains(s.ModelVersionId))
            .OrderBy(s => s.WarehouseId).ThenBy(s => s.GroupId).ToListAsync(ct);
        var choices = series.Select(s => new MethodChoice(DemandClassifier.Parse(s.DemandClassCode), Kinds[s.SelectedMethod], s.ByClassFallback)).ToList();
        await WriteAsync(output, outcome, rows, choices, ablation, ablationTime, ct);
        await WriteFiguresAsync(output, outcome.Backtest!, ct);
        await WriteContributionsAsync(output, outcome.Backtest!, ct);
        await WriteVariantsAsync(output, variants, ablation, variantTime, ct);
        var gates = await context.Set<PolicyGateRow>().AsNoTracking().Where(g => ids.Contains(g.ModelVersionId)).ToListAsync(ct);
        await WritePolicyAsync(output, outcome, gates, ct);

        // NFR02 (STAGE_8_PLAN 7): a full forecast run on what this training decided, timed per phase; the figure goes to the summary.
        var run = await NewRunAsync(context, ct);
        var metrics = new ForecastingMetrics(new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<System.Diagnostics.Metrics.IMeterFactory>());
        var computation = new ForecastComputation(context, new DatabaseModelStore(context), new LeadTimes(context), metrics, NullLogger<ForecastComputation>.Instance);
        var computed = await computation.ComputeAsync(run, null, EvaluationRun.Clock().GetUtcNow(), ct);
        await WriteRunAsync(output, computed, ct);

        // 15.4: inference with the model forced on every series, before and after, in this job only (never in the gate).
        var inference = await InferenceBenchmark.RunAsync(context, ids[0], EvaluationRun.Clock().GetUtcNow(), ct);
        await WriteInferenceAsync(output, inference, ct);

        // The pre-registered final test (ML_REPORT 3.1): only when this run opens the test origins, after the validation figures
        // above were written for the reproduction check; it reads the stored choices and scores them on test origins 7-8.
        if (EvaluationRun.OpensTestOrigins)
        {
            var finalTest = await FinalTestReport.WriteAsync(output, outcome.Backtest!, ModelTrainer.Methods, ct);
            finalTest.Count.ShouldBe(6, "the primary scoring and its five pre-registered companions");
        }

        // The hashes the reproduction check compares (ADR 0034 amendment 5): the data exactly, the model file for information.
        await File.WriteAllTextAsync(Path.Combine(output, "data.sha256"), outcome.DataSha256 + "\n", ct);
        await File.WriteAllTextAsync(Path.Combine(output, "model.sha256"), outcome.ModelSha256 + "\n", ct);
        if (EvaluationRun.IsSmoke)
        {
            // The demo data change every day: they only have to train and score within a sane band, never give a figure.
            rows.Where(r => Kinds[r.Method] == ForecastMethodKind.FastTree).ShouldAllBe(
                r => r.Rmsse >= (decimal)EvaluationRun.SmokeMin && r.Rmsse <= (decimal)EvaluationRun.SmokeMax,
                "every class's model scores within the smoke band on the demo data");
        }

        outcome.Duration.ShouldBeLessThan(Budget, "the full backtest stays within its time budget");
        TimeSpan.FromMilliseconds(computed.Timings.TotalMs).ShouldBeLessThan(RunBudget, "NFR02: a forecast run at 2,000 SKUs within 15 s in CI (budget 6 s)");
        (computed.SeriesCount + computed.Skipped).ShouldBe(outcome.SeriesCount, "the run forecasts every series the training saw that passes its input check");
        computed.ModelUnavailable.ShouldBeFalse();
        inference.SharedFeaturesMs.ShouldBeLessThan(inference.PerHorizonFeaturesMs, "the shared features are the faster path, which the run uses");
        inference.BatchedMs.ShouldBeLessThan(inference.PerSeriesEngineMs, "the batched Transform is the faster path, which the run uses");
        ablationTime.ShouldBeLessThan(AblationBudget, "the ablation stays within its time budget");
        variantTime.ShouldBeLessThan(VariantBudget, "the preprocessing variants stay within their time budget");
        outcome.SeriesCount.ShouldBeGreaterThan(1000);
        rows.Select(r => r.Method).Distinct().Count().ShouldBe(10);
        choices.Count.ShouldBe(series.Count);
        if (EvaluationRun.WithAblation)
        {
            ablation.Select(a => a.Features).Distinct().Count().ShouldBe(ModelTrainer.AblationSets.Count);
        }
    }

    private static async Task WriteAsync(
        string output, TrainingOutcome outcome, IReadOnlyList<BenchmarkResult> rows, IReadOnlyList<MethodChoice> choices,
        IReadOnlyList<AblationScore> ablation, TimeSpan ablationTime, CancellationToken ct)
    {
        Directory.CreateDirectory(output);
        var seriesPerClass = choices.GroupBy(c => DemandClassifier.Code(c.Class)).ToDictionary(g => g.Key, g => g.Count());
        string Label(string code) => seriesPerClass.TryGetValue(code, out var n) && n < MethodChoices.SmallSampleSeries
            ? string.Create(CultureInfo.InvariantCulture, $"{code} (small sample, n = {n})")
            : code;

        var md = new StringBuilder();
        md.Append(CultureInfo.InvariantCulture, $"## Forecast backtest\n\n{outcome.SeriesCount} series, model `{outcome.ModelSha256}`, training data `{outcome.DataSha256}`, {outcome.Duration.TotalMinutes:0.0} min.\n\n");
        md.Append("Validation origins 1-6 only; the test origins are reported once, for the final configuration (STAGE_8_PLAN 15.15). ");
        md.Append(CultureInfo.InvariantCulture, $"A class with fewer than {MethodChoices.SmallSampleSeries} series is a small sample: its figures are indicative only.\n\n");
        md.Append("| Class | Model version | Series | Model validation RMSSE | Promoted |\n|---|---:|---:|---:|---|\n");
        foreach (var c in outcome.Classes)
        {
            md.Append(CultureInfo.InvariantCulture, $"| {Label(DemandClassifier.Code(c.Class))} | {c.ModelVersionId} | {c.SeriesCount} | {c.ValidationRmsse:0.000} | {(c.Promoted ? "yes" : "no")} |\n");
        }

        // 1. How much of the forecast the model serves: series whose method chosen on validation uses it (STAGE_8_PLAN 15.16).
        md.Append("\n### Series whose chosen method uses the model (validation)\n\n");
        md.Append("Each series takes the method that won its own validation origins (a short series its class's best), so this is the share the model serves whether or not it is promoted.\n\n");
        md.Append("| Class | Series | Model alone | TSB + model mean | ML share |\n|---|---:|---:|---:|---:|\n");
        foreach (var s in MethodChoices.Shares(choices))
        {
            var label = s.Class is { } c ? Label(DemandClassifier.Code(c)) : "**All classes**";
            md.Append(CultureInfo.InvariantCulture, $"| {label} | {s.Series} | {s.ModelAlone} | {s.Combination} | {s.Share:0.0%} |\n");
        }

        var choicesCsv = new StringBuilder("demand_class,method,series,by_class_fallback,share,uses_model\n");
        foreach (var c in MethodChoices.Counts(choices))
        {
            var code = c.Class is { } cls ? DemandClassifier.Code(cls) : "ALL";
            choicesCsv.Append(CultureInfo.InvariantCulture,
                $"{code},{Name(ModelTrainer.ToStored(c.Method))},{c.Series},{c.ByClassFallback},{c.Share:0.0000},{MethodChoices.UsesModel(c.Method)}\n");
        }

        // 2. RMSSE and bias side by side: a systematic bias is a permanent over- or understock (ML_REPORT.md section 5).
        var classes = rows.Select(r => r.DemandClassCode).Distinct().Order(StringComparer.Ordinal).ToList();
        md.Append("\n### RMSSE and bias per class and method (validation)\n\n");
        md.Append("Each cell: RMSSE / scaled bias. Positive bias over-forecasts (overstock), negative under-forecasts (stock-outs).\n\n");
        md.Append("| Method | " + string.Join(" | ", classes.Select(Label)) + " |\n|---|" + string.Concat(classes.Select(_ => "---:|")) + "\n");
        foreach (var method in rows.GroupBy(r => r.Method).OrderBy(g => g.Average(r => r.Rmsse)).Select(g => g.Key))
        {
            var cells = classes.Select(code => rows.FirstOrDefault(r => r.Method == method && r.DemandClassCode == code) is { } r
                ? string.Create(CultureInfo.InvariantCulture, $"{r.Rmsse:0.000} / {r.Bias:+0.000;-0.000;0.000}")
                : "-");
            md.Append("| " + Name(method) + " | " + string.Join(" | ", cells) + " |\n");
        }

        var csv = new StringBuilder("demand_class,origin_set,method,series,rmsse,mase,bias\n");
        md.Append("\n| Class | Set | Method | Series | RMSSE | MASE | Bias |\n|---|---|---|---:|---:|---:|---:|\n");
        foreach (var r in rows)
        {
            csv.Append(CultureInfo.InvariantCulture, $"{r.DemandClassCode},{r.OriginSet},{Name(r.Method)},{r.SeriesCount},{r.Rmsse},{r.Mase},{r.Bias}\n");
            md.Append(CultureInfo.InvariantCulture, $"| {Label(r.DemandClassCode)} | {r.OriginSet} | {Name(r.Method)} | {r.SeriesCount} | {r.Rmsse:0.000} | {r.Mase:0.000} | {r.Bias:0.000} |\n");
        }

        // 3. Permutation feature importance on the validation rows of origin 6, per class (STAGE_8_PLAN 15.3).
        var importanceCsv = new StringBuilder("demand_class,rank,feature,rmse_increase,rmse_increase_std\n");
        md.Append("\n### Permutation feature importance (validation rows of origin 6)\n\nRise of the RMSE in units when a feature is shuffled (3 seeded permutations); the ten most important per class.\n\n");
        md.Append("| Class | Rank | Feature | RMSE rise | Spread |\n|---|---:|---|---:|---:|\n");
        foreach (var (demandClass, scores) in outcome.Importance.OrderBy(kv => kv.Key))
        {
            for (var k = 0; k < scores.Count; k++)
            {
                var f = scores[k];
                importanceCsv.Append(CultureInfo.InvariantCulture, $"{DemandClassifier.Code(demandClass)},{k + 1},{f.Feature},{f.RmseIncrease:0.0000},{f.RmseIncreaseStd:0.0000}\n");
                if (k < 10)
                {
                    md.Append(CultureInfo.InvariantCulture, $"| {Label(DemandClassifier.Code(demandClass))} | {k + 1} | {f.Feature} | {f.RmseIncrease:0.000} | {f.RmseIncreaseStd:0.000} |\n");
                }
            }
        }

        await File.WriteAllTextAsync(Path.Combine(output, "importance.csv"), importanceCsv.ToString(), ct);

        // 3a. Grouped importance (15.18): each group shuffled as a whole, so correlated features cannot hide each other.
        var groupsCsv = new StringBuilder("demand_class,rank,feature_group,rmse_increase,rmse_increase_std\n");
        md.Append("\n### Grouped permutation importance (validation rows of origin 6)\n\nRise of the RMSE in units when a whole feature group is shuffled with one permutation; next to the per-feature table above and the ablation below.\n\n");
        md.Append("| Class | Rank | Group | RMSE rise | Spread |\n|---|---:|---|---:|---:|\n");
        foreach (var (demandClass, scores) in outcome.GroupImportance.OrderBy(kv => kv.Key))
        {
            for (var k = 0; k < scores.Count; k++)
            {
                var f = scores[k];
                groupsCsv.Append(CultureInfo.InvariantCulture, $"{DemandClassifier.Code(demandClass)},{k + 1},{f.Feature},{f.RmseIncrease:0.0000},{f.RmseIncreaseStd:0.0000}\n");
                md.Append(CultureInfo.InvariantCulture, $"| {Label(DemandClassifier.Code(demandClass))} | {k + 1} | {f.Feature} | {f.RmseIncrease:0.000} | {f.RmseIncreaseStd:0.000} |\n");
            }
        }

        await File.WriteAllTextAsync(Path.Combine(output, "importance-groups.csv"), groupsCsv.ToString(), ct);

        await File.WriteAllTextAsync(Path.Combine(output, "choices.csv"), choicesCsv.ToString(), ct);
        await File.WriteAllTextAsync(Path.Combine(output, "backtest.csv"), csv.ToString(), ct);
        if (ablation.Count == 0)
        {
            md.Append("\n### Ablation\n\nNot run on a pull request. It runs on every push to main, nightly and on demand.\n");
            await File.WriteAllTextAsync(Path.Combine(output, "backtest.md"), md.ToString(), ct);
            return;
        }

        var all = ablation.Where(a => a.Features == FeatureGroups.All).ToDictionary(a => a.Class);
        var ablationCsv = new StringBuilder("features,demand_class,series,rmsse,mase,rmsse_change_vs_all\n");
        md.Append(CultureInfo.InvariantCulture, $"\n### Ablation (validation origins 1-6, {ablationTime.TotalMinutes:0.0} min)\n\n");
        md.Append("RMSSE of the model with each feature set; the change is against all groups (positive: worse without the group).\n\n");
        md.Append("| Features | Class | Series | RMSSE | MASE | Change vs all |\n|---|---|---:|---:|---:|---:|\n");
        foreach (var a in ablation.OrderBy(a => a.Class).ThenBy(a => ModelTrainer.AblationSets.ToList().IndexOf(a.Features)))
        {
            var change = all.TryGetValue(a.Class, out var reference) ? a.Rmsse - reference.Rmsse : (double?)null;
            var features = a.Features.ToString().Replace(", ", "+", StringComparison.Ordinal);
            ablationCsv.Append(CultureInfo.InvariantCulture, $"{features},{a.Class},{a.SeriesCount},{a.Rmsse:0.0000},{a.Mase:0.0000},{change:0.0000}\n");
            md.Append(CultureInfo.InvariantCulture, $"| {features} | {Label(DemandClassifier.Code(a.Class))} | {a.SeriesCount} | {a.Rmsse:0.000} | {a.Mase:0.000} | {change:+0.000;-0.000;0.000} |\n");
        }

        await File.WriteAllTextAsync(Path.Combine(output, "ablation.csv"), ablationCsv.ToString(), ct);
        await File.WriteAllTextAsync(Path.Combine(output, "backtest.md"), md.ToString(), ct);
    }

    /// <summary>
    /// The descriptive figures of ML_REPORT 6 and 7 (STAGE_8_PLAN 15.6, 15.12), from validation origins 5 and 6 only (the test
    /// origins were opened once, for the final test): the confusion matrix of demand occurrence, the residual histogram and the
    /// weekly totals of forecast and actual, for the method each series chose. Reproduced exactly like every recorded figure;
    /// tools/ml_figures.py draws them from the recorded CSVs.
    /// </summary>
    private static async Task WriteFiguresAsync(string output, BacktestEvidence evidence, CancellationToken ct)
    {
        var md = new StringBuilder("\n### Demand occurrence, forecast against actual (validation origins 5-6)\n\n");
        md.Append(CultureInfo.InvariantCulture, $"A week is forecast to have demand when the chosen method forecasts at least {ValidationFigures.OccurrenceThreshold}; classes as of origin 1. Descriptive only.\n\n");
        md.Append("| Class | Weeks | Hit (demand, forecast) | False alarm | Missed | Correct zero | Precision | Recall | Accuracy |\n|---|---:|---:|---:|---:|---:|---:|---:|---:|\n");
        var occurrence = new StringBuilder("group,weeks,true_positive,false_positive,false_negative,true_negative,precision,recall,accuracy\n");
        foreach (var m in ValidationFigures.Occurrence(evidence.Series, evidence.Design))
        {
            occurrence.Append(CultureInfo.InvariantCulture,
                $"{m.Group},{m.Weeks},{m.TruePositive},{m.FalsePositive},{m.FalseNegative},{m.TrueNegative},{m.Precision:0.0000},{m.Recall:0.0000},{m.Accuracy:0.0000}\n");
            md.Append(CultureInfo.InvariantCulture,
                $"| {m.Group} | {m.Weeks} | {m.TruePositive} | {m.FalsePositive} | {m.FalseNegative} | {m.TrueNegative} | {m.Precision:0.000} | {m.Recall:0.000} | {m.Accuracy:0.000} |\n");
        }

        var residuals = new StringBuilder("from,to,weeks\n");
        foreach (var b in ValidationFigures.Residuals(evidence.Series, evidence.Design))
        {
            residuals.Append(CultureInfo.InvariantCulture, $"{Bound(b.From)},{Bound(b.To)},{b.Count}\n");
        }

        var totals = new StringBuilder("origin,period,forecast,actual\n");
        foreach (var w in ValidationFigures.Totals(evidence.Series, evidence.Design))
        {
            totals.Append(CultureInfo.InvariantCulture, $"{w.OriginNumber + 1},{w.Period},{w.Forecast:0.000},{w.Actual:0.000}\n");
        }

        await File.WriteAllTextAsync(Path.Combine(output, "occurrence.csv"), occurrence.ToString(), ct);
        await File.WriteAllTextAsync(Path.Combine(output, "residuals.csv"), residuals.ToString(), ct);
        await File.WriteAllTextAsync(Path.Combine(output, "weekly-totals.csv"), totals.ToString(), ct);
        await File.AppendAllTextAsync(Path.Combine(output, "backtest.md"), md.ToString(), ct);

        static string Bound(double value) => double.IsInfinity(value) ? (value < 0 ? "-inf" : "inf") : value.ToString("0", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// The local explanation of the model (ML_REPORT 8), read-only on what this training built: ML.NET's feature contributions
    /// for the forecasts of the final model of each showcase series from the end of the window (<c>contributions.csv</c>), and
    /// summarised per class over every validation row of the last validation origin, the rows of the permutation importance
    /// (<c>contributions-summary.csv</c>). Reproduced exactly like every recorded figure.
    /// </summary>
    private static async Task WriteContributionsAsync(string output, BacktestEvidence evidence, CancellationToken ct)
    {
        var inputs = evidence.Explanation.ShouldNotBeNull("the training hands the evaluation job its models and rows");
        var md = new StringBuilder("\n### Feature contributions (ML.NET's tree-path attribution, in the log of the forecast)\n\n");
        md.Append("A positive contribution raises the forecast. Showcase series: the busiest series of each class; the final model's forecast for the first week after the window.\n\n");
        md.Append("| Class | Hub | Demand key | Forecast (week 1) | Largest contributions |\n|---|---:|---:|---:|---|\n");
        var csv = new StringBuilder("demand_class,warehouse_id,group_id,horizon,forecast,raw_score,rank,feature,contribution\n");
        foreach (var i in FeatureContributions.Showcase(evidence.Series, evidence.Values))
        {
            var s = evidence.Series[i];
            var explained = FeatureContributions.Explain(inputs.FinalModel, inputs.FinalRows(i));
            foreach (var e in explained)
            {
                for (var k = 0; k < e.Contributions.Count; k++)
                {
                    var c = e.Contributions[k];
                    csv.Append(CultureInfo.InvariantCulture,
                        $"{DemandClassifier.Code(s.Class)},{s.WarehouseId},{s.GroupId},{e.Horizon},{e.Forecast:0.0000},{e.RawScore:0.0000},{k + 1},{c.Feature},{c.Contribution:0.0000}\n");
                }
            }

            var first = explained[0];
            var top = string.Join(", ", first.Contributions.Take(4).Select(c => string.Create(CultureInfo.InvariantCulture, $"{c.Feature} {c.Contribution:+0.00;-0.00;0.00}")));
            md.Append(CultureInfo.InvariantCulture, $"| {DemandClassifier.Code(s.Class)} | {s.WarehouseId} | {s.GroupId} | {first.Forecast:0.000} | {top} |\n");
        }

        var rows = FeatureContributions.Explain(inputs.ValidationModel, inputs.ValidationRows);
        var summary = FeatureContributions.Summarise(rows, k => evidence.Series[inputs.ValidationRows[k].SeriesIndex].ClassAt(0)!.Value);
        var summaryCsv = new StringBuilder("demand_class,rank,feature,mean_abs_contribution,mean_contribution,rows\n");
        md.Append("\nMean size of the contributions over every validation row of origin 6, per class (classes as of origin 1); the five largest:\n\n");
        md.Append("| Class | Rank | Feature | Mean size | Mean |\n|---|---:|---|---:|---:|\n");
        foreach (var (demandClass, features) in summary.OrderBy(kv => kv.Key))
        {
            for (var k = 0; k < features.Count; k++)
            {
                var f = features[k];
                summaryCsv.Append(CultureInfo.InvariantCulture,
                    $"{DemandClassifier.Code(demandClass)},{k + 1},{f.Feature},{f.MeanAbsolute:0.0000},{f.Mean:0.0000},{f.Rows}\n");
                if (k < 5)
                {
                    md.Append(CultureInfo.InvariantCulture, $"| {DemandClassifier.Code(demandClass)} | {k + 1} | {f.Feature} | {f.MeanAbsolute:0.000} | {f.Mean:+0.000;-0.000;0.000} |\n");
                }
            }
        }

        await File.WriteAllTextAsync(Path.Combine(output, "contributions.csv"), csv.ToString(), ct);
        await File.WriteAllTextAsync(Path.Combine(output, "contributions-summary.csv"), summaryCsv.ToString(), ct);
        await File.AppendAllTextAsync(Path.Combine(output, "backtest.md"), md.ToString(), ct);
    }

    /// <summary>The preprocessing variants of 15.12 against the served model (the ablation's "All" row), when they ran.</summary>
    private static async Task WriteVariantsAsync(
        string output, IReadOnlyList<VariantScore> variants, IReadOnlyList<AblationScore> ablation, TimeSpan time, CancellationToken ct)
    {
        if (variants.Count == 0)
        {
            return;
        }

        var served = ablation.Where(a => a.Features == FeatureGroups.All).ToDictionary(a => a.Class);
        var csv = new StringBuilder("variant,demand_class,series,rmsse,mase,rmsse_change_vs_served\n");
        var md = new StringBuilder(string.Create(CultureInfo.InvariantCulture, $"\n### Preprocessing variants (validation origins 1-6, {time.TotalMinutes:0.0} min)\n\n"));
        md.Append("RMSSE of the model with each variant; the change is against the served model (positive: the variant is worse).\n\n");
        md.Append("| Variant | Class | Series | RMSSE | MASE | Change vs served |\n|---|---|---:|---:|---:|---:|\n");
        foreach (var v in variants.OrderBy(v => v.Class).ThenBy(v => v.Variant, StringComparer.Ordinal))
        {
            var change = served.TryGetValue(v.Class, out var reference) ? v.Rmsse - reference.Rmsse : (double?)null;
            csv.Append(CultureInfo.InvariantCulture, $"{v.Variant},{v.Class},{v.SeriesCount},{v.Rmsse:0.0000},{v.Mase:0.0000},{change:0.0000}\n");
            md.Append(CultureInfo.InvariantCulture, $"| {v.Variant} | {DemandClassifier.Code(v.Class)} | {v.SeriesCount} | {v.Rmsse:0.000} | {v.Mase:0.000} | {change:+0.000;-0.000;0.000} |\n");
        }

        await File.WriteAllTextAsync(Path.Combine(output, "preprocessing.csv"), csv.ToString(), ct);
        await File.AppendAllTextAsync(Path.Combine(output, "backtest.md"), md.ToString(), ct);
    }

    /// <summary>
    /// The gate on the served policy per class (ADR 0034 amendment 6), as the database decided it: the policy chosen on validation
    /// origins 1-4 and scored on 5-6 against the best of the BA's five there, the standalone model's own gate for information, and
    /// the share of series the model would serve after a pass.
    /// </summary>
    private static async Task WritePolicyAsync(string output, TrainingOutcome outcome, IReadOnlyList<PolicyGateRow> gates, CancellationToken ct)
    {
        var classOf = outcome.Classes.ToDictionary(c => c.ModelVersionId, c => DemandClassifier.Code(c.Class));
        var csv = new StringBuilder("demand_class,series,policy_rmsse,benchmark,benchmark_rmsse,improvement,passed,model_passed,served_share\n");
        var md = new StringBuilder("\n### Gate on the served policy (validation origins 5-6)\n\n");
        md.Append("Each series chooses its method on validation origins 1-4; that choice is scored on origins 5-6 and compared with the best of the BA's five there (10 % threshold). ");
        md.Append("Limitation: the score rests on two origins of 12 weeks each per series; the series count is next to each result. The test origins 7-8 are not used.\n\n");
        md.Append("| Class | Series | Policy RMSSE | Best BA benchmark | Its RMSSE | Improvement | Policy passes | Standalone model passes | Served by the model after a pass |\n");
        md.Append("|---|---:|---:|---|---:|---:|---|---|---:|\n");
        foreach (var g in gates.OrderBy(g => classOf[g.ModelVersionId], StringComparer.Ordinal))
        {
            var improvement = g.BenchmarkRmsse is > 0 ? 1 - (g.PolicyRmsse / g.BenchmarkRmsse.Value) : 0;
            var benchmark = g.BenchmarkMethod is { } m ? Name(m) : "-";
            csv.Append(CultureInfo.InvariantCulture,
                $"{classOf[g.ModelVersionId]},{g.SeriesCount},{g.PolicyRmsse},{benchmark},{g.BenchmarkRmsse},{improvement:0.0000},{g.Passed},{g.ModelPassed},{g.ServedShare}\n");
            md.Append(CultureInfo.InvariantCulture,
                $"| {classOf[g.ModelVersionId]} | {g.SeriesCount} | {g.PolicyRmsse:0.000} | {benchmark} | {g.BenchmarkRmsse:0.000} | {improvement:0.0%} | {(g.Passed == true ? "yes" : "no")} | {(g.ModelPassed == true ? "yes" : "no")} | {g.ServedShare:0.0%} |\n");
        }

        // ADR 0034 amendment 7 R2: classes as of origin 5; a series without demand before it is in no class's figure.
        md.Append(CultureInfo.InvariantCulture, $"\nClasses as of origin 5 (ADR 0034 amendment 7). No history before origin 5, in no class: {outcome.Policy.NoHistory} series.\n");

        // Finding F12: the trees each model actually holds, at the eight origins and in the final model (week 104).
        md.Append("\n### Trees trained (finding F12)\n\n| Origin (week) | Trees set | Trees trained | Last tree: leaves, summed split gain |\n|---:|---:|---:|---|\n");
        foreach (var (week, trees) in (outcome.TreesPerOrigin ?? new Dictionary<int, EnsembleStats>()).OrderBy(t => t.Key))
        {
            md.Append(CultureInfo.InvariantCulture, $"| {week}{(week == 104 ? " (final)" : string.Empty)} | {FastTreeSettings.Chosen.Trees} | {trees.Trees} | {trees.LastTreeLeaves}, {trees.LastTreeGain:0.0} |\n");
        }

        await File.WriteAllTextAsync(Path.Combine(output, "policy.csv"), csv.ToString(), ct);
        await File.AppendAllTextAsync(Path.Combine(output, "backtest.md"), md.ToString(), ct);
    }

    private static async Task<long> NewRunAsync(ForecastingDbContext context, CancellationToken ct) =>
        (await context.Database.SqlQueryRaw<long>(
                """
                INSERT INTO forecast.forecast_run (status, horizon_weeks, first_week, triggered_by, started_at, lease_owner, lease_expires_at, attempts)
                VALUES ('running', 12, DATE '2026-12-07', 'scheduler', now(), 'test', now() + interval '1 hour', 1) RETURNING id AS "Value"
                """).ToListAsync(ct)).Single();

    /// <summary>The run's timing per phase (NFR02) in the job summary and as a file; a measurement, never a recorded figure.</summary>
    private static async Task WriteRunAsync(string output, ComputationResult run, CancellationToken ct)
    {
        var t = run.Timings;
        var md = new StringBuilder("\n### Forecast run (NFR02)\n\n");
        md.Append(CultureInfo.InvariantCulture, $"{run.SeriesCount} series, {run.PartCount} hub x part plans, {run.ModelServed} served by the model, {run.Skipped} skipped by the input check ({run.Issues} issues); budget 6 s at 2,000 SKUs (CI asserts 15 s).\n\n");
        md.Append("| Read | Features | Inference | Plan | Write | Total |\n|---:|---:|---:|---:|---:|---:|\n");
        md.Append(CultureInfo.InvariantCulture, $"| {t.ReadMs:0} ms | {t.FeaturesMs:0} ms | {t.InferenceMs:0} ms | {t.PlanMs:0} ms | {t.WriteMs:0} ms | **{t.TotalMs / 1000:0.00} s** |\n");
        await File.AppendAllTextAsync(Path.Combine(output, "backtest.md"), md.ToString(), ct);
        await File.WriteAllTextAsync(Path.Combine(output, "run-timings.json"), System.Text.Json.JsonSerializer.Serialize(t), ct);
    }

    /// <summary>The inference optimisation (15.4) in the job summary and as a file; a measurement, never a recorded figure.</summary>
    private static async Task WriteInferenceAsync(string output, InferenceTimings t, CancellationToken ct)
    {
        var md = new StringBuilder("\n### Inference before and after (STAGE_8_PLAN 15.4)\n\n");
        md.Append(CultureInfo.InvariantCulture,
            $"The model forced on all {t.Series} series ({t.Rows} rows, 12 horizons each), a measurement only: the gate decides what a run serves. Median of {InferenceBenchmark.Repeats} runs after a warm-up; the run uses the faster path of each step.\n\n");
        md.Append("| Step | Before | After | Speed-up |\n|---|---:|---:|---:|\n");
        md.Append(CultureInfo.InvariantCulture,
            $"| Features: per horizon → history once per series | {t.PerHorizonFeaturesMs:0} ms | {t.SharedFeaturesMs:0} ms | {t.PerHorizonFeaturesMs / t.SharedFeaturesMs:0.0}× |\n");
        md.Append(CultureInfo.InvariantCulture,
            $"| Inference: PredictionEngine per series → one batched Transform | {t.PerSeriesEngineMs:0} ms | {t.BatchedMs:0} ms | {t.PerSeriesEngineMs / t.BatchedMs:0.0}× |\n");
        md.Append(CultureInfo.InvariantCulture, $"\nThe features are identical row for row; the largest difference between the two inference paths is {t.LargestDifference:G3}.\n");
        await File.AppendAllTextAsync(Path.Combine(output, "backtest.md"), md.ToString(), ct);
        await File.WriteAllTextAsync(Path.Combine(output, "inference.json"), System.Text.Json.JsonSerializer.Serialize(t), ct);
    }

    private static string Name(ForecastMethod method) => method == ForecastMethod.TsbFasttree ? "tsb_fasttree" : method.ToString().ToLowerInvariant();
}
