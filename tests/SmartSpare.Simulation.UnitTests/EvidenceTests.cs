using System.Globalization;
using System.Text.Json;

namespace SmartSpare.Simulation;

/// <summary>
/// The committed evidence of the full run (docs/ml/simulation, #645): the 280 results give exactly the committed checks and
/// summary, and the figures that docs/ml/SIMULATION_RESULTS.md adds to them are the ones the results give.
/// </summary>
public sealed class EvidenceTests
{
    private static readonly string Folder = Path.Combine(RepositoryRoot(), "docs", "ml", "simulation");

    private static readonly IReadOnlyList<RunResult> Results =
        [.. File.ReadLines(Path.Combine(Folder, "results.jsonl")).Select(line => JsonSerializer.Deserialize<RunResult>(line, RunResult.Json)!)];

    private static readonly Evaluation Evaluation = new(Results);

    private static readonly string Document = Read(Path.Combine(RepositoryRoot(), "docs", "ml", "SIMULATION_RESULTS.md"));

    [Fact]
    public void The_280_results_give_the_committed_checks_and_summary()
    {
        Results.Count.ShouldBe(280);
        RunReport.Problems(Results).ShouldBeEmpty();
        RunReport.Of(Results).ShouldBe(Read(Path.Combine(Folder, "checks.md")));
        Evaluation.Report().ShouldBe(Read(Path.Combine(Folder, "summary.md")));
    }

    [Theory]
    [InlineData(Variant.WithTransfers, Variant.AsIs)]
    [InlineData(Variant.WithTransfers, Variant.WithoutTransfers)]
    [InlineData(Variant.WithTransfers, Variant.BenchmarkForecast)]
    [InlineData("smartspare-ungated", Variant.WithTransfers)]
    [InlineData("smartspare-service-98", Variant.WithTransfers)]
    [InlineData("smartspare-full-demand-seen", Variant.WithTransfers)]
    public void A_paired_difference_in_the_document_is_the_one_of_the_results(string variant, string reference) =>
        Document.ShouldContain(Points(Evaluation.FillDifference(variant, reference, Evaluation.Primary)));

    [Theory]
    [InlineData(Variant.AsIs)]
    [InlineData(Variant.WithTransfers)]
    [InlineData(Variant.WithoutTransfers)]
    [InlineData(Variant.BenchmarkForecast)]
    [InlineData("smartspare-ungated")]
    [InlineData("smartspare-service-98")]
    [InlineData("smartspare-full-demand-seen")]
    [InlineData("asis-min4-max8-april")]
    [InlineData("asis-min4-max8-every13weeks")]
    public void A_fill_rate_in_the_document_stands_with_its_interval_and_stock_value(string variant)
    {
        var fill = Evaluation.Fill(variant, Evaluation.Primary);
        var stock = Evaluation.Stock(variant, 2024, y => y.AverageValueEur / 1e6).Mean;

        Document.ShouldContain(string.Create(CultureInfo.InvariantCulture, $"| {fill.Mean:0.00} % | {fill.Lower:0.00} to {fill.Upper:0.00} | {stock:0.00} |"));
    }

    [Fact]
    public void The_document_names_every_as_is_setting_with_a_higher_fill_rate_than_SmartSpare()
    {
        var smartSpare = Evaluation.Fill(Variant.WithTransfers, Evaluation.Primary).Mean;

        Variant.All.Where(v => v.Legacy is not null && Evaluation.Fill(v.Id, Evaluation.Primary).Mean > smartSpare).Select(v => v.Id)
            .ShouldBe(["asis-min4-max8-april", "asis-min4-max8-every13weeks"]);
    }

    [Fact]
    public void The_gate_the_orders_and_the_transport_cost_in_the_document_are_the_ones_of_the_results()
    {
        double Mean(string variant, Func<OrderYear, double> of) => Results.Where(r => r.Variant == variant).Average(r => r.Measures!.Orders.Sum(of));
        var served = Results.Where(r => r.Variant == Variant.WithTransfers).ToList();
        string Whole(double value) => value.ToString("#,##0", CultureInfo.InvariantCulture);   // as the summary rounds

        Document.ShouldContain($"**{served.Sum(r => r.Rules.ClassPasses)} of {served.Sum(r => r.Rules.ClassesJudged)}** checks");
        Document.ShouldContain($"{served.Sum(r => r.Rules.ModelForecasts)} of {Whole(served.Sum(r => (double)r.Rules.Forecasts))} forecasts");
        Document.ShouldContain($"{Whole(Mean(Variant.WithTransfers, o => o.Purchases))} purchase lines");
        Document.ShouldContain($"{Whole(Mean(Variant.AsIs, o => o.Purchases))} for AS-IS");
        Document.ShouldContain($"{Whole(Mean(Variant.WithTransfers, o => o.Transfers))} transfers");
        Document.ShouldContain($"EUR {Whole(Mean(Variant.WithTransfers, o => (double)o.TransportCostEur))}");
        var outside = Evaluation.FillDifference("smartspare-ungated", Variant.WithTransfers, c => c is { Unit: Unit.Pieces, Peak: false });
        Document.ShouldContain(Points(outside));
    }

    /// <summary>A difference as the document writes it: "+7.38 points (7.10 to 7.67)", "−0.86 points (−1.00 to −0.72)".</summary>
    private static string Points(Estimate e) =>
        string.Create(CultureInfo.InvariantCulture, $"{e.Mean:+0.00;−0.00} points ({e.Lower:0.00;−0.00} to {e.Upper:0.00;−0.00})");

    private static string Read(string path) => File.ReadAllText(path).ReplaceLineEndings("\n");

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
