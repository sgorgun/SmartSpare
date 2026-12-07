using System.Globalization;
using System.Text;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// Writes the pre-registered final test (ML_REPORT 3.1; STAGE_8_PLAN 15.17; ADR 0034 amendments 7 and 9) of a training on E1 to
/// <c>final-test.md</c> and <c>final-test.csv</c>: every scoring (the primary weeks, every week, the clean weeks; the single
/// method by the class as of origin 7, and by the class as of origin 1 as the sensitivity), then the verdicts of H1, H1a, H1b, H2
/// and H2a as pre-registered. Run only when the evaluation job opens the test origins (<see cref="EvaluationRun.OpensTestOrigins"/>).
/// </summary>
internal static class FinalTestReport
{
    private static readonly (TestWeeks Weeks, SingleMethodBy By)[] Scorings =
    [
        (TestWeeks.Primary, SingleMethodBy.ClassAtTest), (TestWeeks.CleanWeeks, SingleMethodBy.ClassAtTest), (TestWeeks.AllWeeks, SingleMethodBy.ClassAtTest),
        (TestWeeks.Primary, SingleMethodBy.ClassAtValidation), (TestWeeks.CleanWeeks, SingleMethodBy.ClassAtValidation), (TestWeeks.AllWeeks, SingleMethodBy.ClassAtValidation),
    ];

    public static async Task<IReadOnlyList<FinalTestTables>> WriteAsync(string output, BacktestEvidence evidence, IReadOnlyList<ForecastMethodKind> methods, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        var tables = Scorings.Select(s => FinalTest.Evaluate(evidence.Series, evidence.Values, evidence.Design, methods, s.Weeks, s.By)).ToList();
        var (perClass, overall) = FinalTest.SingleMethods(evidence.Series, methods);

        var md = new StringBuilder("## The final test on the test origins 7-8 (pre-registered, ML_REPORT 3.1)\n\n");
        md.Append(CultureInfo.InvariantCulture, $"{evidence.Series.Count} series; paired bootstrap over series, {FinalTest.Resamples:N0} resamples, seed {FinalTest.Seed}, 95 % percentile intervals. ");
        md.Append("Δ₁ = per-series choice − best single method of the class (mean test RMSSE); negative favours the per-series choice.\n\n");
        md.Append("Best single method per class on validation (classes as of origin 1): ");
        md.Append(string.Join(", ", perClass.OrderBy(kv => kv.Key).Select(kv => $"{DemandClassifier.Code(kv.Key)} {kv.Value}")));
        md.Append(CultureInfo.InvariantCulture, $"; no history: {overall}.\n");

        AppendVerdicts(md, tables);

        var csv = new StringBuilder("table,weeks,single_by,group,series,a,b,estimate,lower,upper\n");
        foreach (var t in tables)
        {
            md.Append(CultureInfo.InvariantCulture, $"\n### {Title(t)}\n\n");
            md.Append(CultureInfo.InvariantCulture, $"Series per class as of origin 7: {string.Join(", ", t.SeriesPerClass.OrderBy(kv => kv.Key).Select(kv => $"{DemandClassifier.Code(kv.Key)} {kv.Value}"))}; no history {t.NoHistory}; left out without a score {t.WithoutScale}.\n\n");
            md.Append("| Group | Series | Choice RMSSE | Single RMSSE | Δ₁ | 95 % interval |\n|---|---:|---:|---:|---:|---|\n");
            foreach (var s in t.Selection)
            {
                md.Append(CultureInfo.InvariantCulture, $"| {s.Group} | {s.Series} | {s.ChoiceRmsse:0.0000} | {s.SingleRmsse:0.0000} | {s.Delta.Estimate:+0.0000;-0.0000;0.0000} | [{s.Delta.Lower:+0.0000;-0.0000;0.0000}, {s.Delta.Upper:+0.0000;-0.0000;0.0000}] |\n");
                csv.Append(CultureInfo.InvariantCulture, $"H1,{t.Weeks},{t.By},{s.Group},{s.Series},{s.ChoiceRmsse:0.000000},{s.SingleRmsse:0.000000},{s.Delta.Estimate:0.000000},{s.Delta.Lower:0.000000},{s.Delta.Upper:0.000000}\n");
            }

            if (t.By == SingleMethodBy.ClassAtTest && t.Weeks != TestWeeks.CleanWeeks)
            {
                md.Append("\n| Class | Series | Bias (mean) | Bias (TSB) | Bias (SES) | Δ₂ vs TSB [95 %] | Δ₂ vs SES [95 %] | H2a reference |\n|---|---:|---:|---:|---:|---|---|---:|\n");
                foreach (var b in t.Bias)
                {
                    md.Append(CultureInfo.InvariantCulture, $"| {DemandClassifier.Code(b.Class)} | {b.Series} | {b.MeanBias:+0.000;-0.000;0.000} | {b.TsbBias:+0.000;-0.000;0.000} | {b.SesBias:+0.000;-0.000;0.000} | {Show(b.VersusTsb)} | {Show(b.VersusSes)} | {(b.Reference is { } r ? r.ToString("+0.000;-0.000", CultureInfo.InvariantCulture) : "-")} |\n");
                    csv.Append(CultureInfo.InvariantCulture, $"H2_TSB,{t.Weeks},{t.By},{DemandClassifier.Code(b.Class)},{b.Series},{b.MeanBias:0.000000},{b.TsbBias:0.000000},{b.VersusTsb.Estimate:0.000000},{b.VersusTsb.Lower:0.000000},{b.VersusTsb.Upper:0.000000}\n");
                    csv.Append(CultureInfo.InvariantCulture, $"H2_SES,{t.Weeks},{t.By},{DemandClassifier.Code(b.Class)},{b.Series},{b.MeanBias:0.000000},{b.SesBias:0.000000},{b.VersusSes.Estimate:0.000000},{b.VersusSes.Lower:0.000000},{b.VersusSes.Upper:0.000000}\n");
                }
            }
        }

        Directory.CreateDirectory(output);
        await File.WriteAllTextAsync(Path.Combine(output, "final-test.md"), md.ToString(), ct);
        await File.WriteAllTextAsync(Path.Combine(output, "final-test.csv"), csv.ToString(), ct);
        return tables;
    }

    /// <summary>The verdicts as pre-registered: judged on the primary scoring, H1's family with the clean-weeks rule.</summary>
    private static void AppendVerdicts(StringBuilder md, List<FinalTestTables> tables)
    {
        var primary = tables.Single(t => t.Weeks == TestWeeks.Primary && t.By == SingleMethodBy.ClassAtTest);
        var clean = tables.Single(t => t.Weeks == TestWeeks.CleanWeeks && t.By == SingleMethodBy.ClassAtTest);
        var all = tables.Single(t => t.Weeks == TestWeeks.AllWeeks && t.By == SingleMethodBy.ClassAtTest);
        md.Append("\n### Verdicts (primary: weeks 102-103 not scored, single method by the class as of origin 7)\n\n");
        md.Append("| Hypothesis | Group | Estimate [95 %] | Clean weeks [95 %] | Without the exclusion [95 %] | Verdict |\n|---|---|---|---|---|---|\n");

        void H1(string hypothesis, string group)
        {
            var p = primary.Selection.SingleOrDefault(s => s.Group == group);
            if (p is null)
            {
                md.Append(CultureInfo.InvariantCulture, $"| {hypothesis} | {group} | no series | | | - |\n");
                return;
            }

            var c = clean.Selection.SingleOrDefault(s => s.Group == group)?.Delta;
            var a = all.Selection.SingleOrDefault(s => s.Group == group)?.Delta;
            md.Append(CultureInfo.InvariantCulture, $"| {hypothesis} | {group} (n = {p.Series}) | {Show(p.Delta)} | {Show(c)} | {Show(a)} | {FinalTest.H1Verdict(p.Delta, c)} |\n");
        }

        H1("H1 (primary)", FinalTest.AllClasses);
        foreach (var demandClass in FinalTest.Judged)
        {
            H1("H1a", DemandClassifier.Code(demandClass));
        }

        H1("H1b", FinalTest.ModelServed);
        foreach (var demandClass in FinalTest.Judged)
        {
            var b = primary.Bias.SingleOrDefault(x => x.Class == demandClass);
            var a = all.Bias.SingleOrDefault(x => x.Class == demandClass);
            if (b is null)
            {
                md.Append(CultureInfo.InvariantCulture, $"| H2 | {DemandClassifier.Code(demandClass)} | no series | | | - |\n");
                continue;
            }

            md.Append(CultureInfo.InvariantCulture, $"| H2 | {DemandClassifier.Code(demandClass)} (n = {b.Series}) | vs TSB {Show(b.VersusTsb)}; vs SES {Show(b.VersusSes)} | | vs TSB {Show(a?.VersusTsb)}; vs SES {Show(a?.VersusSes)} | {b.H2} |\n");
            md.Append(CultureInfo.InvariantCulture, $"| H2a | {DemandClassifier.Code(demandClass)} (n = {b.Series}) | test bias {b.MeanBias:+0.000;-0.000;0.000}, reference {b.Reference:+0.000;-0.000;0.000} ± {FinalTest.H2aTolerance:0.00} | | {(a is null ? "-" : a.MeanBias.ToString("+0.000;-0.000;0.000", CultureInfo.InvariantCulture))} | {b.H2a} |\n");
        }

        md.Append(CultureInfo.InvariantCulture, $"| H2 (overall) | {string.Join(" and ", FinalTest.Judged.Select(DemandClassifier.Code))} | | | | {FinalTest.H2Overall(primary.Bias)} |\n");

        md.Append("\nNo history at origin 7 (beside Δ₁, not in it): ");
        md.Append(primary.Selection.SingleOrDefault(s => s.Group == FinalTest.NoHistory) is { } n
            ? string.Create(CultureInfo.InvariantCulture, $"{n.Series} series, Δ₁ {Show(n.Delta)}.\n")
            : "none.\n");
    }

    private static string Title(FinalTestTables t) =>
        (t.Weeks switch
        {
            TestWeeks.Primary => "Primary weeks (102-103 not scored)",
            TestWeeks.CleanWeeks => "Clean weeks 96-101",
            _ => "Every test week (sensitivity)",
        }) + (t.By == SingleMethodBy.ClassAtTest ? ", single method by the class as of origin 7" : ", single method by the class as of origin 1 (sensitivity)");

    private static string Show(Interval? i) => i is null
        ? "-"
        : string.Create(CultureInfo.InvariantCulture, $"{i.Estimate:+0.0000;-0.0000;0.0000} [{i.Lower:+0.0000;-0.0000;0.0000}, {i.Upper:+0.0000;-0.0000;0.0000}]");
}
