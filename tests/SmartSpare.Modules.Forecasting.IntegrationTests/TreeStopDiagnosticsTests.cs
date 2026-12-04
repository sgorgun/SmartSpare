using System.Globalization;
using System.Text;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Trainers.FastTree;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// Finding F12 (STAGE_8_PLAN 12.1, 15.27, 15.28): on E1 origin 6's FastTree model holds 131 trees for every setting from 150
/// trees up. ML.NET ends below <c>NumberOfTrees</c> only when a boosting round fails to grow a tree, which happens only when the
/// root split's gain is NaN or −∞ (<c>LeastSquaresRegressionTreeLearner.FitTargets</c>); every later round then sees the same
/// scores and fails too. This replays origin 6's training round by round and writes the evidence for the two hypotheses to
/// <c>tree-stop.md</c>: (1) convergence, no split meets the constraints (−∞ gain: no threshold leaves the minimum leaf count on
/// both sides); (2) numerical failure, non-finite scores or gradients (NaN gain). Runs only in the backtest CI job, on E1.
/// </summary>
[Trait("Category", "FullBacktest")]
public sealed class TreeStopDiagnosticsTests
{
    /// <summary>The rounds reported: 125 to 132; round k is grown on the scores of the first k − 1 trees.</summary>
    private const int FirstRound = 125;

    private const int LastRound = 132;

    [Fact]
    public async Task The_end_of_boosting_at_origin_6_is_explained_by_evidence()
    {
        var connection = Environment.GetEnvironmentVariable("FULL_BACKTEST_CONNECTION");
        Assert.SkipWhen(string.IsNullOrEmpty(connection), "Runs only in the ml-backtest CI job (tools/ml_backtest.sh).");
        var output = Environment.GetEnvironmentVariable("FULL_BACKTEST_OUTPUT") ?? ".";
        var ct = TestContext.Current.CancellationToken;

        // Origin 6's training rows exactly as the backtest builds them (ADR 0034 amendment 7 R1).
        await using var context = ForecastingDatabase.Instance.CreateContext(connection);
        var settings = FastTreeSettings.Chosen;
        var design = BacktestDesign.Weekly;
        var origin = design.Origins[design.ValidationOrigins - 1];
        var window = TrainingWindow.EndingBefore(EvaluationRun.Clock().GetUtcNow());
        var data = await TrainingData.LoadAsync(context, window, ct);
        var calendar = await TrainingData.LoadCalendarAsync(context, ct);
        IReadOnlyList<IReadOnlyList<double>> values = [.. data.Select(s => (IReadOnlyList<double>)s.Weekly)];
        var contexts = ModelTrainer.Contexts(data, values, [.. values.Select(v => DemandClassifier.ClassesAt(v, [origin])[0])], window, calendar, settings.Features);
        var rows = FeatureBuilder.TrainingRows(values, contexts, origin, design.Horizon, design.SeasonalPeriod, settings.Seed);

        var messages = new List<string>();
        var trained = FastTreeModel.Train(rows, settings, messages.Add);

        // The ensemble and the featurized rows, as the trainer saw them.
        var ml = new MLContext(seed: 0);
        using var stream = new MemoryStream(trained.Content, writable: false);
        var chain = (TransformerChain<ITransformer>)ml.Model.Load(stream, out _);
        var predictor = (RegressionPredictionTransformer<FastTreeTweedieModelParameters>)chain.Last();
        var ensemble = predictor.Model.TrainedTreeEnsemble;
        var featurizer = new TransformerChain<ITransformer>([.. chain.Take(chain.Count() - 1)]);
        var features = Featurize(featurizer.Transform(ml.Data.LoadFromEnumerable(rows.Select(FastTreeModel.ToModelRow))), rows.Count);
        var labels = rows.Select(r => (double)r.Label).ToArray();

        // Replay the scores tree by tree; keep the scores each reported round was grown on.
        var scores = Enumerable.Repeat(ensemble.Bias, rows.Count).ToArray();
        var roundScores = new Dictionary<int, double[]>();
        for (var t = 0; t <= ensemble.Trees.Count; t++)
        {
            var round = t + 1;
            if (round is >= FirstRound and <= LastRound)
            {
                roundScores[round] = (double[])scores.Clone();
            }

            if (t == ensemble.Trees.Count)
            {
                break;
            }

            var tree = ensemble.Trees[t];
            var weight = ensemble.TreeWeights[t];
            for (var i = 0; i < rows.Count; i++)
            {
                scores[i] += weight * tree.LeafValues[Leaf(tree, features, i)];
            }
        }

        var md = new StringBuilder("## Finding F12: why origin 6's boosting ends (E1, ADR 0034 amendment 7)\n\n");
        md.Append(CultureInfo.InvariantCulture, $"Settings: {settings.Trees} trees, {settings.Leaves} leaves, at least {settings.MinExamplesPerLeaf} per leaf, learning rate {settings.LearningRate}, Tweedie power {settings.TweediePower}. ");
        md.Append(CultureInfo.InvariantCulture, $"Origin {origin}: {rows.Count:N0} training rows, {features.Length} features. Trees trained: {ensemble.Trees.Count} (the backtest's origin 6: {trained.Ensemble.Trees}).\n\n");
        md.Append("ML.NET's warnings and info during training:\n\n");
        foreach (var message in messages.Where(m => m.StartsWith("Warning", StringComparison.Ordinal) || m.Contains("tree", StringComparison.OrdinalIgnoreCase)).Distinct())
        {
            md.Append(CultureInfo.InvariantCulture, $"- `{message.Replace('\n', ' ')}`\n");
        }

        md.Append("\nThe scores each round was grown on and the Tweedie gradient exp((2 - p) s) - y exp((1 - p) s), as `FastTreeTweedie` computes it:\n\n");
        md.Append("| Round | Non-finite scores | Non-finite gradients | Lowest score | Highest score | Rows whose exp((1 - p) s) overflows | Largest finite abs(gradient) |\n|---:|---:|---:|---:|---:|---:|---:|\n");
        foreach (var (round, s) in roundScores.OrderBy(x => x.Key))
        {
            var gradients = Gradients(s, labels, settings.TweediePower);
            var finite = gradients.Where(double.IsFinite).Select(Math.Abs).DefaultIfEmpty(0).Max();
            var overflow = s.Count(x => double.IsInfinity(Math.Exp((1 - settings.TweediePower) * x)));
            md.Append(CultureInfo.InvariantCulture,
                $"| {round} | {s.Count(x => !double.IsFinite(x))} | {gradients.Count(x => !double.IsFinite(x))} | {s.Where(double.IsFinite).DefaultIfEmpty(0).Min():0.00} | {s.Where(double.IsFinite).DefaultIfEmpty(0).Max():0.00} | {overflow} | {finite:G6} |\n");
        }

        // Hypothesis 1: the best root split at the first round that grew no tree, least-squares gain on the gradients with at
        // least the minimum leaf count on each side (an upper bound of FastTree's binned search).
        var stopRound = ensemble.Trees.Count + 1;
        if (roundScores.TryGetValue(stopRound, out var stopScores))
        {
            var targets = Gradients(stopScores, labels, settings.TweediePower);
            var all = BestRootGain(features, targets, settings.MinExamplesPerLeaf, _ => true);
            var finiteOnly = BestRootGain(features, targets, settings.MinExamplesPerLeaf, i => double.IsFinite(targets[i]));
            md.Append(CultureInfo.InvariantCulture, $"\nRound {stopRound} (the first without a tree): best root-split gain over every row {all.Gain:G6} (feature {all.Feature}); ");
            md.Append(CultureInfo.InvariantCulture, $"over the {targets.Count(double.IsFinite):N0} rows with a finite gradient only {finiteOnly.Gain:G6} (feature {finiteOnly.Feature}). ");
            md.Append("FastTree grows no tree only when the root gain is NaN or -infinity; a finite positive gain would have grown one.\n");
        }

        await File.WriteAllTextAsync(Path.Combine(output, "tree-stop.md"), md.ToString(), ct);
        TestContext.Current.SendDiagnosticMessage(md.ToString());
        ensemble.Trees.Count.ShouldBe(trained.Ensemble.Trees);
    }

    private static double[] Gradients(double[] scores, double[] labels, double power) =>
        [.. scores.Select((s, i) => Math.Exp((2 - power) * s) - (labels[i] * Math.Exp((1 - power) * s)))];

    /// <summary>The leaf a row falls in: left when the feature is at most the threshold; a negative child is a leaf (~index).</summary>
    private static int Leaf(RegressionTree tree, float[][] features, int row)
    {
        var node = 0;
        while (true)
        {
            var next = features[tree.NumericalSplitFeatureIndexes[node]][row] <= tree.NumericalSplitThresholds[node]
                ? tree.LeftChild[node]
                : tree.RightChild[node];
            if (next < 0)
            {
                return ~next;
            }

            node = next;
        }
    }

    private static float[][] Featurize(IDataView view, int rowCount)
    {
        var column = view.Schema["Features"];
        var length = ((VectorDataViewType)column.Type).Size;
        var features = Enumerable.Range(0, length).Select(_ => new float[rowCount]).ToArray();
        using var cursor = view.GetRowCursor([column]);
        var getter = cursor.GetGetter<VBuffer<float>>(column);
        var buffer = default(VBuffer<float>);
        var row = 0;
        while (cursor.MoveNext())
        {
            getter(ref buffer);
            foreach (var (index, value) in buffer.Items())
            {
                features[index][row] = value;
            }

            row++;
        }

        return features;
    }

    /// <summary>The largest S_L²/n_L + S_R²/n_R − S²/n over every feature and threshold, both sides at least <paramref name="minLeaf"/> rows.</summary>
    private static (double Gain, int Feature) BestRootGain(float[][] features, double[] targets, int minLeaf, Func<int, bool> include)
    {
        var rows = Enumerable.Range(0, targets.Length).Where(include).ToArray();
        var total = rows.Sum(i => targets[i]);
        var n = rows.Length;
        var best = (Gain: double.NegativeInfinity, Feature: -1);
        for (var f = 0; f < features.Length; f++)
        {
            var values = features[f];
            var order = rows.OrderBy(i => values[i]).ToArray();
            double left = 0;
            for (var k = 0; k < n - 1; k++)
            {
                left += targets[order[k]];
                var nLeft = k + 1;
                if (nLeft < minLeaf || n - nLeft < minLeaf || values[order[k]] == values[order[k + 1]])
                {
                    continue;
                }

                var right = total - left;
                var gain = (left * left / nLeft) + (right * right / (n - nLeft)) - (total * total / n);
                if (double.IsNaN(gain) || gain > best.Gain)
                {
                    best = (gain, f);
                    if (double.IsNaN(gain))
                    {
                        return best;
                    }
                }
            }
        }

        return best;
    }
}
