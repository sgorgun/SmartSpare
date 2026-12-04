namespace SmartSpare.Modules.Forecasting.Domain.Forecasting;

/// <summary>One set of FastTree hyperparameters the search tries (STAGE_8_PLAN 15.1); the seed is not searched.</summary>
internal sealed record HyperparameterSet(int Trees, int Leaves, int MinExamplesPerLeaf, double LearningRate, double TweediePower);

/// <summary>A trial's result: its validation RMSSE and MASE over every series (series-weighted means of the classes).</summary>
internal sealed record TrialScore(int Trial, HyperparameterSet Set, double ValidationRmsse, double ValidationMase);

/// <summary>
/// The seeded random search of STAGE_8_PLAN 15.1: trial 0 is ADR 0034's starting set, the others are drawn uniformly from
/// trees 100–600, leaves 8–64, minimum examples per leaf 5–50, Tweedie power 1.1–1.9, and the learning rate 0.02–0.2 on a log
/// scale; the same seed draws the same trials. Each trial is scored on the validation origins only (15.15); the chosen trial has
/// the lowest validation RMSSE, ties going to fewer trees, then to the earlier trial.
/// </summary>
internal static class HyperparameterSearch
{
    public const int DefaultTrials = 24;

    /// <summary>The tree counts of the learning curve.</summary>
    public static IReadOnlyList<int> CurveTrees { get; } = new List<int> { 25, 50, 100, 150, 200, 400, 600 }.AsReadOnly();

    /// <summary>The trials: <paramref name="start"/> first, then <paramref name="count"/> − 1 sets drawn with <paramref name="seed"/>.</summary>
    public static List<HyperparameterSet> Trials(HyperparameterSet start, int count, int seed)
    {
        ArgumentNullException.ThrowIfNull(start);
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
#pragma warning disable S2245 // A seeded generator is the point: the same seed must draw the same trials (reproducibility), not secrecy.
        var random = new Random(seed);
#pragma warning restore S2245
        var trials = new List<HyperparameterSet> { start };
        while (trials.Count < count)
        {
            var trees = 100 + (random.Next(0, 11) * 50);
            var leaves = random.Next(8, 65);
            var minPerLeaf = random.Next(5, 51);
            var learningRate = Math.Round(Math.Exp(Math.Log(0.02) + (random.NextDouble() * (Math.Log(0.2) - Math.Log(0.02)))), 4);
            var tweedie = Math.Round(1.1 + (random.NextDouble() * 0.8), 2);
            trials.Add(new HyperparameterSet(trees, leaves, minPerLeaf, learningRate, tweedie));
        }

        return trials;
    }

    /// <summary>The trial with the lowest validation RMSSE; ties go to fewer trees, then to the earlier trial.</summary>
    public static TrialScore Choose(IReadOnlyList<TrialScore> scores)
    {
        ArgumentNullException.ThrowIfNull(scores);
        if (scores.Count == 0)
        {
            throw new ArgumentException("The search needs at least one scored trial.", nameof(scores));
        }

        return scores.OrderBy(s => Math.Round(s.ValidationRmsse, 6)).ThenBy(s => s.Set.Trees).ThenBy(s => s.Trial).First();
    }

    /// <summary>The series-weighted mean over classes of per-class means (as <c>benchmark_result</c> stores them).</summary>
    public static (double Rmsse, double Mase) Overall(IReadOnlyList<MethodScore> classScores)
    {
        ArgumentNullException.ThrowIfNull(classScores);
        var series = classScores.Sum(s => s.SeriesCount);
        return series == 0
            ? (double.NaN, double.NaN)
            : (classScores.Sum(s => s.Rmsse * s.SeriesCount) / series, classScores.Sum(s => s.Mase * s.SeriesCount) / series);
    }
}
