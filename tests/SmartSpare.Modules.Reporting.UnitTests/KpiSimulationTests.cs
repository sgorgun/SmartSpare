using System.Globalization;
using System.Text.Json;
using SmartSpare.Modules.Reporting.Domain.Kpis;

namespace SmartSpare.Modules.Reporting;

/// <summary>
/// The simulated figures on the KPI cards (#645) equal the committed results of the full run: every mean, interval and stock value
/// is calculated here again from docs/ml/simulation/results.jsonl, and the verdicts are the ones of its summary.md.
/// </summary>
public sealed class KpiSimulationTests
{
    /// <summary>The 97.5 % quantile of Student's t with 9 degrees of freedom (protocol, section 10).</summary>
    private const double T9 = 2.2621571628;

    private const string SmartSpare = "smartspare";
    private const string AsIs = "asis";
    private const string Benchmark = "smartspare-benchmark-forecast";
    private const string WholePartsStop = "smartspare-whole-parts-stop";

    private static readonly string Folder = Path.Combine(RepositoryRoot(), "docs", "ml", "simulation");

    private static readonly Dictionary<(string Variant, int Seed), JsonElement> Measures = File.ReadLines(Path.Combine(Folder, "results.jsonl"))
        .Select(line => JsonDocument.Parse(line).RootElement)
        .ToDictionary(r => (r.GetProperty("Variant").GetString()!, r.GetProperty("Seed").GetInt32()), r => r.GetProperty("Measures"));

    [Fact]
    public void The_fill_rate_card_equals_the_committed_results()
    {
        var results = KpiSimulations.Of("KPI-01")!.Results;

        results.Count.ShouldBe(3);
        ShouldEqual(results[0], s => Fill(SmartSpare, s), stockOf: SmartSpare);
        ShouldEqual(results[1], s => Fill(AsIs, s), stockOf: AsIs);
        ShouldEqual(results[2], s => Fill(SmartSpare, s) - Fill(AsIs, s));
        results.Select(r => r.Verdict).ShouldBe([Verdict("| KPI-01 |"), null, null]);
        results[0].Verdict.ShouldBe(KpiVerdict.NotMet);
    }

    [Fact]
    public void The_second_condition_of_forecast_accuracy_equals_the_committed_results_and_says_whose_margin_it_is()
    {
        var simulation = KpiSimulations.Of("KPI-02")!;

        simulation.Results.Count.ShouldBe(3);
        ShouldEqual(simulation.Results[0], s => Fill(SmartSpare, s), stockOf: SmartSpare);
        ShouldEqual(simulation.Results[1], s => Fill(Benchmark, s), stockOf: Benchmark);
        ShouldEqual(simulation.Results[2], s => Fill(SmartSpare, s) - Fill(Benchmark, s));
        simulation.Results.Select(r => r.Verdict).ShouldBe([null, null, Verdict("| KPI-02, second condition |")]);
        simulation.Note!.ShouldContain("The BA sets no margin; the 0.5 points allowed here are our choice.");
    }

    [Fact]
    public void The_non_moving_stock_card_shows_the_companion_with_its_own_verdict()
    {
        var simulation = KpiSimulations.Of("KPI-05")!;

        simulation.Results.Count.ShouldBe(2);
        ShouldEqual(simulation.Results[0], s => NonMoving(SmartSpare, s));
        ShouldEqual(simulation.Results[1], s => NonMoving(WholePartsStop, s));
        simulation.Results.Select(r => r.Verdict).ShouldBe([Verdict("| KPI-05 |"), Verdict("| KPI-05, companion |")]);
        simulation.Results.Select(r => r.Verdict).ShouldBe([KpiVerdict.Met, KpiVerdict.NotMet]);
        simulation.Note.ShouldBe("The target is met only when the parts still sell at another hub.");
    }

    [Theory]
    [InlineData(92.0, 93.0, 92.0, true, true)]
    [InlineData(91.9, 93.0, 92.0, true, false)]    // the mean may be above the target, its lower end is not
    [InlineData(8.0, 10.0, 10.0, false, true)]
    [InlineData(8.0, 10.1, 10.0, false, false)]
    public void A_simulated_result_is_judged_by_the_worse_end_of_its_interval(double lower, double upper, double target, bool atLeast, bool met) =>
        KpiSimulations.Judge((decimal)lower, (decimal)upper, (decimal)target, atLeast ? KpiComparison.AtLeast : KpiComparison.AtMost)
            .ShouldBe(met ? KpiVerdict.Met : KpiVerdict.NotMet);

    [Fact]
    public void Every_fill_rate_has_its_stock_value_and_every_source_says_that_it_is_simulated()
    {
        foreach (var code in new[] { "KPI-01", "KPI-02", "KPI-05" })
        {
            var simulation = KpiSimulations.Of(code)!;
            simulation.Basis.ShouldStartWith("Simulated on ten generated datasets, not measured on this system's data.");
            simulation.Results.ShouldAllBe(r => r.StockValueMillionEur.HasValue == (r.Unit == "%"));
        }

        KpiSimulations.Of("KPI-03").ShouldBeNull();
        KpiSimulations.Of("KPI-04").ShouldBeNull();
    }

    private static void ShouldEqual(SimulatedResult card, Func<int, double> of, string? stockOf = null)
    {
        var values = Seeds.Select(of).ToList();
        var mean = values.Average();
        var half = T9 * Math.Sqrt(values.Sum(v => (v - mean) * (v - mean)) / (values.Count - 1)) / Math.Sqrt(values.Count);

        (Text(card.Value), Text(card.Lower), Text(card.Upper)).ShouldBe((Text(mean), Text(mean - half), Text(mean + half)), card.Label);
        (card.StockValueMillionEur is { } stock ? Text(stock) : null)
            .ShouldBe(stockOf is null ? null : Text(Seeds.Average(s => StockYear(stockOf, s, 2024).GetProperty("AverageValueEur").GetDouble() / 1e6)), card.Label);
    }

    private static IEnumerable<int> Seeds => Enumerable.Range(2601, 10);

    /// <summary>The primary measure of KPI-01: pieces in the peak months of year 1, in percent.</summary>
    private static double Fill(string variant, int seed)
    {
        var cell = Measures[(variant, seed)].GetProperty("Fill").EnumerateArray().Single(c =>
            c.GetProperty("Unit").GetString() == "Pieces" && c.GetProperty("Year").GetInt32() == 2024 && c.GetProperty("Peak").GetBoolean());
        return 100.0 * cell.GetProperty("Served").GetInt64() / cell.GetProperty("Requested").GetInt64();
    }

    private static double NonMoving(string variant, int seed) => 100 * StockYear(variant, seed, 2025).GetProperty("NonMovingShare").GetDouble();

    private static JsonElement StockYear(string variant, int seed, int year) =>
        Measures[(variant, seed)].GetProperty("Stock").EnumerateArray().Single(y => y.GetProperty("Year").GetInt32() == year);

    /// <summary>The verdict in the row of summary.md that starts with <paramref name="row"/>.</summary>
    private static KpiVerdict? Verdict(string row) =>
        File.ReadLines(Path.Combine(Folder, "summary.md")).Single(l => l.StartsWith(row, StringComparison.Ordinal)).Split('|')[^2].Trim() switch
        {
            "met" => KpiVerdict.Met,
            "**not met**" => KpiVerdict.NotMet,
            var other => throw new InvalidOperationException(other),
        };

    private static string Text(double value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    private static string Text(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "SmartSpare.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("SmartSpare.slnx not found above " + AppContext.BaseDirectory);
    }
}
