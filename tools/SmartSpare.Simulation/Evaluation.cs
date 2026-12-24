using System.Globalization;
using System.Text;

namespace SmartSpare.Simulation;

/// <summary>A measure over the ten seeds: mean, standard deviation, range and the two-sided 95 % interval of the mean (Student's t).</summary>
internal sealed record Estimate(double Mean, double Sd, double Min, double Max, double Lower, double Upper)
{
    /// <summary>The 97.5 % quantile of Student's t with 9 degrees of freedom.</summary>
    public const double T9 = 2.2621571628;

    public static Estimate Of(IReadOnlyList<double> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.Count != Seeds.Full.Count)
        {
            throw new ArgumentException($"An estimate needs all {Seeds.Full.Count} seeds, not {values.Count}.", nameof(values));
        }

        var mean = values.Average();
        var sd = Math.Sqrt(values.Sum(v => (v - mean) * (v - mean)) / (values.Count - 1));
        var half = T9 * sd / Math.Sqrt(values.Count);
        return new Estimate(mean, sd, values.Min(), values.Max(), mean - half, mean + half);
    }
}

/// <summary>
/// The evaluation fixed before the full run (protocol, sections 8 to 10): one primary result per KPI with its rule, the companion
/// of KPI-05, and every secondary result of every variant. It refuses an incomplete set, a mix of commits and the pilot seed.
/// </summary>
internal sealed class Evaluation
{
    /// <summary>KPI-01 in percent, KPI-05 in percent, and our own margin for KPI-02 in percentage points.</summary>
    public const double FillTarget = 92.0;

    public const double NonMovingTarget = 10.0;

    public const double Margin = 0.5;

    private readonly Dictionary<(string Variant, int Seed), RunResult> runs;

    public Evaluation(IReadOnlyCollection<RunResult> results)
    {
        ArgumentNullException.ThrowIfNull(results);
        if (results.Any(r => !Seeds.Full.Contains(r.Seed) || r.Measures is null))
        {
            throw new ArgumentException("Only the ten seeds with their measures are evaluated, never the pilot.", nameof(results));
        }

        var missing = Variant.All.SelectMany(v => Seeds.Full.Select(s => (v.Id, s))).Except(results.Select(r => (r.Variant, r.Seed))).ToList();
        if (missing.Count > 0 || results.Count != Variant.All.Count * Seeds.Full.Count)
        {
            throw new ArgumentException($"{results.Count} results; missing: {string.Join(", ", missing.Take(10))}.", nameof(results));
        }

        if (results.Select(r => r.Commit).Distinct().Count() != 1)
        {
            throw new ArgumentException("The results come from more than one commit.", nameof(results));
        }

        if (results.GroupBy(r => (r.Seed, r.Settings.Data)).Any(g => g.Select(r => (r.DatasetSha256, r.Checks.Requested)).Distinct().Count() != 1))
        {
            throw new ArgumentException("Variants of one seed did not run on the same data.", nameof(results));
        }

        runs = results.ToDictionary(r => (r.Variant, r.Seed));
    }

    /// <summary>Fill rate in percent of the cells <paramref name="of"/> keeps.</summary>
    public Estimate Fill(string variant, Func<FillCell, bool> of) => Estimate.Of([.. Seeds.Full.Select(s => FillOf(variant, s, of))]);

    /// <summary>The difference of two variants within each seed, in percentage points.</summary>
    public Estimate FillDifference(string variant, string reference, Func<FillCell, bool> of) =>
        Estimate.Of([.. Seeds.Full.Select(s => FillOf(variant, s, of) - FillOf(reference, s, of))]);

    public Estimate Stock(string variant, int year, Func<StockYear, double> of) =>
        Estimate.Of([.. Seeds.Full.Select(s => of(runs[(variant, s)].Measures!.Stock.Single(y => y.Year == year)))]);

    /// <summary>The primary measure of KPI-01: pieces in the peak months of year 1.</summary>
    public static bool Primary(FillCell cell) => cell is { Unit: Unit.Pieces, Year: 2024, Peak: true };

    public static bool FillTargetMet(Estimate fill) => fill.Lower >= FillTarget;

    public static bool NonMovingTargetMet(Estimate share) => share.Upper <= NonMovingTarget;

    public static bool NotLower(Estimate difference) => difference.Lower >= -Margin;

    public string Report()
    {
        var text = new StringBuilder();
        void Line(FormattableString line) => text.Append(FormattableString.Invariant(line)).Append('\n');
        var first = runs.Values.First();
        Line($"# Results of the inventory simulation");
        Line($"");
        Line($"Commit `{first.Commit}`, seeds 2601 to 2610, {runs.Count} runs. Rules and definitions: SIMULATION_PROTOCOL.md.");
        Line($"");
        Line($"## Primary results");
        Line($"");
        Line($"| KPI | Result | Mean | 95 % interval | Rule | Verdict |");
        Line($"|---|---|---:|---:|---|---|");
        var fill = Fill(Variant.WithTransfers, Primary);
        Line($"| KPI-01 | (c), pieces, peak of year 1 | {fill.Mean:0.00} % | {Interval(fill)} | lower end at least 92.0 % | {Verdict(FillTargetMet(fill))} |");
        var baseline = Fill(Variant.AsIs, Primary);
        Line($"| KPI-01, baseline | (a), the same measure; BA estimate 74.5 % | {baseline.Mean:0.00} % | {Interval(baseline)} | none | |");
        var share = Percent(Variant.WithTransfers, 2025);
        var companion = Percent(Variant.WithTransfers + Variant.WholePartsSuffix, 2025);
        var without = Percent(Variant.WithoutTransfers, 2025);
        Line($"| KPI-05 | (c), year 2 | {share.Mean:0.00} % | {Interval(share)} | upper end at most 10.0 % | {Verdict(NonMovingTargetMet(share))} |");
        Line($"| KPI-05, companion | (c), year 2, whole parts stop | {companion.Mean:0.00} % | {Interval(companion)} | the same | {Verdict(NonMovingTargetMet(companion))} |");
        Line($"| KPI-05, without transfers | (b), year 2 | {without.Mean:0.00} % | {Interval(without)} | none | |");
        var difference = FillDifference(Variant.WithTransfers, Variant.BenchmarkForecast, Primary);
        Line($"| KPI-02, second condition | (c), served minus benchmark forecast, points | {difference.Mean:0.00} | {Interval(difference)} | lower end at least -0.5 (our margin) | {Verdict(NotLower(difference))} |");
        Line($"");
        if (NonMovingTargetMet(share) && !NonMovingTargetMet(companion))
        {
            Line($"KPI-05: the target is met only when the parts still sell at another hub.");
        }
        else if (NonMovingTargetMet(share) != NonMovingTargetMet(companion))
        {
            Line($"KPI-05: the two verdicts differ.");
        }

        Line($"KPI-02 stays not met whatever its second condition shows: its first condition is not met in any demand class.");
        Line($"");
        Table(Line, "Fill rate, pieces, %", v => Variant.All.Contains(v), [
            ("Peak, year 1", c => Primary(c)), ("Peak, year 2", c => c is { Unit: Unit.Pieces, Year: 2025, Peak: true }),
            ("Peak, both", c => c is { Unit: Unit.Pieces, Peak: true }), ("Outside the peak, both", c => c is { Unit: Unit.Pieces, Peak: false }),
            ("Year 1", c => c is { Unit: Unit.Pieces, Year: 2024 }), ("Year 2", c => c is { Unit: Unit.Pieces, Year: 2025 }), ("Both years", c => c.Unit == Unit.Pieces),
        ]);
        Table(Line, "Fill rate of the other units, peak of year 1, %", v => v.Stage == 1, [
            ("Litres", c => c is { Unit: Unit.Litres, Year: 2024, Peak: true }), ("Kilograms", c => c is { Unit: Unit.Kilograms, Year: 2024, Peak: true }),
            ("All units combined", c => c is { Year: 2024, Peak: true }),
        ]);
        StockTable(Line);
        OrderTable(Line);
        SeedTable(Line);
        return text.ToString();
    }

    private void Table(Action<FormattableString> line, string title, Func<Variant, bool> of, IReadOnlyList<(string Name, Func<FillCell, bool> Cells)> columns)
    {
        line($"## {title}");
        line($"");
        line($"Mean and 95 % interval over the ten seeds; the average stock value of year 1 stands next to it.");
        line($"");
        line($"| Variant | {string.Join(" | ", columns.Select(c => c.Name))} | Stock value, EUR M |");
        line($"|---|{string.Concat(columns.Select(_ => "---:|"))}---:|");
        foreach (var id in Variant.All.Where(of).Select(v => v.Id))
        {
            var cells = columns.Select(c => Fill(id, c.Cells)).Select(e => string.Create(CultureInfo.InvariantCulture, $"{e.Mean:0.00} ({Interval(e)})"));
            line($"| {id} | {string.Join(" | ", cells)} | {Stock(id, 2024, y => y.AverageValueEur / 1e6).Mean:0.00} |");
        }

        line($"");
    }

    private void StockTable(Action<FormattableString> line)
    {
        line($"## Non-moving stock and stock value");
        line($"");
        line($"| Variant | Share year 1, % | Share year 2, % | End of year 1, % | End of year 2, % | Year 2 without the stock that was non-moving at the start, % | Value year 1, EUR M | Value year 2, EUR M |");
        line($"|---|---:|---:|---:|---:|---:|---:|---:|");
        foreach (var id in Variant.All.Select(v => v.Id))
        {
            var (one, two) = (Percent(id, 2024), Percent(id, 2025));
            line($"| {id} | {one.Mean:0.00} ({Interval(one)}) | {two.Mean:0.00} ({Interval(two)}) | {Stock(id, 2024, y => 100 * y.NonMovingShareAtEnd).Mean:0.00} | {Stock(id, 2025, y => 100 * y.NonMovingShareAtEnd).Mean:0.00} | {Stock(id, 2025, y => 100 * y.NonMovingShareOfNew).Mean:0.00} | {Stock(id, 2024, y => y.AverageValueEur / 1e6).Mean:0.00} | {Stock(id, 2025, y => y.AverageValueEur / 1e6).Mean:0.00} |");
        }

        line($"");
    }

    private void OrderTable(Action<FormattableString> line)
    {
        line($"## Orders, transfers and the gate, mean of the ten seeds over both years");
        line($"");
        line($"| Variant | Purchases | Transfers | Pieces transferred | Litres and kilograms transferred | Transport cost, EUR | Class passes of the gate (all seeds) |");
        line($"|---|---:|---:|---:|---:|---:|---:|");
        foreach (var id in Variant.All.Select(v => v.Id))
        {
            double Mean(Func<OrderYear, double> of) => Seeds.Full.Average(s => runs[(id, s)].Measures!.Orders.Sum(of));
            var (passes, judged) = (Seeds.Full.Sum(s => runs[(id, s)].Rules.ClassPasses), Seeds.Full.Sum(s => runs[(id, s)].Rules.ClassesJudged));
            line($"| {id} | {Mean(o => o.Purchases):0} | {Mean(o => o.Transfers):0} | {Mean(o => o.PiecesTransferred):0} | {Mean(o => o.OtherUnitsTransferred):0} | {Mean(o => (double)o.TransportCostEur):0} | {(judged == 0 ? "" : string.Create(CultureInfo.InvariantCulture, $"{passes} of {judged}"))} |");
        }

        line($"");
    }

    private void SeedTable(Action<FormattableString> line)
    {
        line($"## Every seed");
        line($"");
        line($"| Variant | Measure | {string.Join(" | ", Seeds.Full)} | Mean | SD | Min | Max |");
        line($"|---|---|{string.Concat(Seeds.Full.Select(_ => "---:|"))}---:|---:|---:|---:|");
        foreach (var id in Variant.All.Select(v => v.Id))
        {
            Row(id, "Fill rate, %", s => FillOf(id, s, Primary));
            Row(id, "Non-moving share year 2, %", s => 100 * runs[(id, s)].Measures!.Stock.Single(y => y.Year == 2025).NonMovingShare);
        }

        void Row(string id, string name, Func<int, double> of)
        {
            var values = Seeds.Full.Select(of).ToList();
            var e = Estimate.Of(values);
            line($"| {id} | {name} | {string.Join(" | ", values.Select(v => v.ToString("0.00", CultureInfo.InvariantCulture)))} | {e.Mean:0.00} | {e.Sd:0.00} | {e.Min:0.00} | {e.Max:0.00} |");
        }
    }

    private Estimate Percent(string variant, int year) => Stock(variant, year, y => 100 * y.NonMovingShare);

    private double FillOf(string variant, int seed, Func<FillCell, bool> of)
    {
        var cells = runs[(variant, seed)].Measures!.Fill.Where(of).ToList();
        return 100.0 * cells.Sum(c => c.Served) / cells.Sum(c => c.Requested);
    }

    private static string Interval(Estimate e) => string.Create(CultureInfo.InvariantCulture, $"{e.Lower:0.00} to {e.Upper:0.00}");

    private static string Verdict(bool met) => met ? "met" : "**not met**";
}
