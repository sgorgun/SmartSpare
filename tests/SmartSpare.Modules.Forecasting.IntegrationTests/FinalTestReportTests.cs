using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// The final test's report on synthetic series (never on E1's test origins): every pre-registered table and verdict row is written,
/// and nothing opens the test origins unless the evaluation job asks for it.
/// </summary>
public sealed class FinalTestReportTests
{
    private static readonly BacktestDesign Design = new BacktestDesign([8, 10, 12, 14], 2, 2, 2) with { Unscored = [15] };

    // A stand-in for the TSB + model mean: TSB scaled up by 10 %, so it has a bias of its own.
    private static readonly Dictionary<ForecastMethodKind, Func<IReadOnlyList<double>, int, double[]>> Mean = new()
    {
        [ForecastMethodKind.TsbFastTree] = (history, horizon) => [.. ForecastMethods.Forecast(ForecastMethodKind.Tsb, history, horizon, 2).Select(x => x * 1.1)],
    };

    [Fact]
    public async Task The_report_writes_every_scoring_and_the_verdict_of_each_hypothesis()
    {
        List<ForecastMethodKind> methods =
        [
            ForecastMethodKind.Naive, ForecastMethodKind.SeasonalNaive, ForecastMethodKind.Ses, ForecastMethodKind.Tsb, ForecastMethodKind.TsbFastTree,
        ];
        var random = new Random(1);
        var values = Enumerable.Range(0, 12)
            .Select(_ => (IReadOnlyList<double>)Enumerable.Range(0, 16).Select(t => (double)random.Next(0, 4) + (t % 2)).ToArray())
            .ToList();
        DemandClass?[] Classes(int i) => i switch
        {
            < 5 => [DemandClass.Intermittent, DemandClass.Intermittent, DemandClass.Intermittent, DemandClass.Intermittent],
            < 10 => [DemandClass.Lumpy, DemandClass.Lumpy, DemandClass.Lumpy, DemandClass.Lumpy],
            _ => [null, null, null, null],
        };
        var series = values.Select((v, i) => new SeriesResult(1, i, DemandClass.Intermittent, RollingOrigin.Run(v, Design, methods, extra: Mean), Classes(i))).ToList();
        var output = Path.Combine(Path.GetTempPath(), "ss-final-test-" + Guid.NewGuid().ToString("N"));

        try
        {
            var tables = await FinalTestReport.WriteAsync(output, new BacktestEvidence(series, values, Design), methods, TestContext.Current.CancellationToken);

            tables.Count.ShouldBe(6);
            var md = await File.ReadAllTextAsync(Path.Combine(output, "final-test.md"), TestContext.Current.CancellationToken);
            md.ShouldContain("| H1 (primary) | All classes (n = 10)");
            md.ShouldContain("| H1a | INTERMITTENT");
            md.ShouldContain("| H1a | LUMPY");
            md.ShouldContain("| H1b |");
            md.ShouldContain("| H2 | INTERMITTENT");
            md.ShouldContain("| H2a | LUMPY");
            md.ShouldContain("| H2 (overall) | INTERMITTENT and LUMPY");
            md.ShouldContain("No history at origin 7 (beside Δ₁, not in it): 2 series");
            md.ShouldContain("Clean weeks 96-101");
            md.ShouldContain("single method by the class as of origin 1 (sensitivity)");
            var csv = await File.ReadAllLinesAsync(Path.Combine(output, "final-test.csv"), TestContext.Current.CancellationToken);
            csv[0].ShouldBe("table,weeks,single_by,group,series,a,b,estimate,lower,upper");
            csv.ShouldContain(l => l.StartsWith("H2_SES,Primary,ClassAtTest,LUMPY,", StringComparison.Ordinal));
        }
        finally
        {
            if (Directory.Exists(output))
            {
                Directory.Delete(output, recursive: true);
            }
        }
    }

    [Fact]
    public void Only_the_evaluation_job_with_the_final_test_switch_on_E1_opens_the_test_origins()
    {
        Environment.GetEnvironmentVariable("FULL_BACKTEST_FINAL_TEST").ShouldNotBe("open", "no test run opens the test origins");
        EvaluationRun.OpensTestOrigins.ShouldBeFalse();
    }
}
