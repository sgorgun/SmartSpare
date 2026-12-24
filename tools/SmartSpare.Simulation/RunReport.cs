using System.Text;

namespace SmartSpare.Simulation;

/// <summary>
/// The correctness checks and run times of a set of results (protocol, sections 10 and 11). It never shows a fill rate or a
/// non-moving share, so it can be read before the full run.
/// </summary>
internal static class RunReport
{
    private const int Weeks = Timeline.Weeks - Timeline.StartWeek;

    /// <summary>What is wrong with the results; empty when every check holds.</summary>
    public static IReadOnlyList<string> Problems(IReadOnlyCollection<RunResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);
        var problems = new List<string>();
        void Check(bool holds, string problem)
        {
            if (!holds)
            {
                problems.Add(problem);
            }
        }

        Check(results.Count > 0, "There are no results.");
        Check(results.Select(r => r.Commit).Distinct().Count() <= 1, "The results come from more than one commit.");
        foreach (var r in results)
        {
            var name = $"{r.Variant} {r.Seed}";
            var trainings = r.Settings.Legacy is null ? (Weeks + SmartSpareRules.TrainingEvery - 1) / SmartSpareRules.TrainingEvery : 0;
            Check(r.Settings == Variant.Find(r.Variant), $"{name}: the settings are not the variant's.");
            Check(r.Checks.Decisions == Weeks, $"{name}: {r.Checks.Decisions} weekly decisions instead of {Weeks}.");
            Check(r.Rules.Trainings == trainings, $"{name}: {r.Rules.Trainings} trainings instead of {trainings}.");
            Check(r.Checks.BalancesVerified > 0, $"{name}: the stock balances were not verified.");
            Check(r.Settings.Transfers || r.Checks.Transfers == 0, $"{name}: transfers in a scenario without them.");
            Check(r.Checks.Orders == r.Checks.Purchases + r.Checks.Transfers, $"{name}: the orders do not add up.");
            Check(r.Seed != Seeds.Pilot || r.Measures is null, $"{name}: the pilot's measures were stored.");
        }

        foreach (var same in results.GroupBy(r => (r.Seed, r.Settings.Data)).Where(g => g.Select(r => (r.DatasetSha256, r.Checks.Requested)).Distinct().Count() > 1))
        {
            problems.Add($"Seed {same.Key.Seed}: variants with the same data options did not run on the same demand.");
        }

        return problems;
    }

    public static string Of(IReadOnlyCollection<RunResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);
        var text = new StringBuilder();
        void Line(FormattableString line) => text.Append(FormattableString.Invariant(line)).Append('\n');
        var problems = Problems(results);
        Line($"# Checks and run times of {results.Count} runs");
        Line($"");
        Line($"Commit `{results.FirstOrDefault()?.Commit}`. {(problems.Count == 0 ? "Every check holds." : $"{problems.Count} checks failed:")}");
        Line($"");
        foreach (var problem in problems)
        {
            Line($"- {problem}");
        }

        Line($"| Variant | Seed | Decisions | Trainings | Classes that passed the gate | Units requested | Balances verified | Run, min | Training, min | Peak memory, MB |");
        Line($"|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var r in results.OrderBy(r => r.Seed).ThenBy(r => r.Settings.Stage).ThenBy(r => r.Variant, StringComparer.Ordinal))
        {
            Line($"| {r.Variant} | {r.Seed} | {r.Checks.Decisions} | {r.Rules.Trainings} | {r.Rules.ClassPasses} of {r.Rules.ClassesJudged} | {r.Checks.Requested} | {r.Checks.BalancesVerified} | {r.RunSeconds / 60:0.0} | {r.Rules.TrainingSeconds / 60:0.0} | {r.PeakMemoryMb:0} |");
        }

        return text.ToString();
    }
}
