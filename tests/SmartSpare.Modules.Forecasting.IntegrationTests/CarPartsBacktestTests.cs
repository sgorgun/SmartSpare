using System.Globalization;
using System.IO.Compression;
using System.Text;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// The real-data check on Car Parts (STAGE_8_PLAN 15.10, ADR 0034 amendment 10): run only by <c>tools/carparts_backtest.sh</c> in
/// the CI backtest job, from the committed archive. It reports what amendment 10 fixed before the first run, descriptively: the
/// class mix, every method's figures per class on validation and test, the gate on the served policy, the model's share, per-
/// series choice against the best single method per class with paired bootstrap intervals, and the mean's bias against TSB and
/// SES; with the zero-filled data and the exceptional-demand cleaning as sensitivities. The CSVs must reproduce exactly
/// (db/evaluation/CarParts/results); nothing is tuned here.
/// </summary>
[Trait("Category", "CarParts")]
public sealed class CarPartsBacktestTests
{
    private const string Primary = "complete";
    private const string ZeroFilled = "zero-filled";

    [Fact]
    public void The_frozen_pipeline_reports_the_protocol_of_amendment_10_on_car_parts()
    {
        var archive = Environment.GetEnvironmentVariable("CARPARTS_ARCHIVE");
        Assert.SkipWhen(string.IsNullOrEmpty(archive), "Runs only in the CI backtest job (tools/carparts_backtest.sh).");
        var output = Environment.GetEnvironmentVariable("CARPARTS_OUTPUT") ?? ".";
        Directory.CreateDirectory(output);

        var series = Read(archive!);
        var complete = series.Where(s => s.All(v => v is not null)).Select(s => (IReadOnlyList<double>)[.. s.Select(v => v!.Value)]).ToList();
        var zeroFilled = series.Select(s => (IReadOnlyList<double>)[.. s.Select(v => v ?? 0)]).ToList();
        series.Count.ShouldBe(2674, "the archive's 2,674 series");
        complete.Count.ShouldBe(2509, "165 series have a missing month (amendment 10 point 1)");

        var design = BacktestDesign.Monthly;
        var settings = FastTreeSettings.Chosen;
        var started = System.Diagnostics.Stopwatch.GetTimestamp();
        var primary = ExternalBacktest.Run(complete, design, settings, cleanExceptional: false);
        var primaryTime = System.Diagnostics.Stopwatch.GetElapsedTime(started);
        var zero = ExternalBacktest.Run(zeroFilled, design, settings, cleanExceptional: false);
        var cleaned = ExternalBacktest.Run(complete, design, settings, cleanExceptional: true);

        var md = new StringBuilder("## Car Parts (real data; ADR 0034 amendment 10, descriptive)\n\n");
        md.Append(CultureInfo.InvariantCulture,
            $"{series.Count} series in the archive; primary: the {complete.Count} complete series; sensitivity: all {zeroFilled.Count} with a missing month as 0. Monthly design: origins {string.Join(", ", design.Origins)}, horizon {design.Horizon}, validation 1-{design.ValidationOrigins}, test {design.ValidationOrigins + 1}-{design.Origins.Count}. Frozen configuration (trial 21), no calendar features. Primary run {primaryTime.TotalMinutes:0.0} min.\n\n");

        var classes = new StringBuilder("dataset,basis,demand_class,series\n");
        var backtest = new StringBuilder("dataset,demand_class,origin_set,method,series,rmsse,mase,bias\n");
        var selection = new StringBuilder("dataset,months,group,series,choice_rmsse,single_rmsse,delta,lower,upper\n");
        foreach (var (name, run) in new[] { (Primary, primary), (ZeroFilled, zero) })
        {
            AppendClasses(classes, name, run);
            foreach (var s in BacktestSummary.ByClass(run.Series, ModelTrainer.Methods))
            {
                backtest.Append(CultureInfo.InvariantCulture,
                    $"{name},{DemandClassifier.Code(s.Class)},{Set(s.Set)},{Method(s.Method)},{s.SeriesCount},{s.Rmsse:0.0000},{s.Mase:0.0000},{s.Bias:0.0000}\n");
            }

            foreach (var weeks in new[] { TestWeeks.Primary, TestWeeks.CleanWeeks })
            {
                var tables = FinalTest.Evaluate(run.Series, run.Values, design, ModelTrainer.Methods, weeks, SingleMethodBy.ClassAtTest);
                foreach (var d in tables.Selection.Where(d => name == Primary || d.Group == FinalTest.AllClasses))
                {
                    selection.Append(CultureInfo.InvariantCulture,
                        $"{name},{(weeks == TestWeeks.Primary ? "every" : "clean")},{d.Group},{d.Series},{d.ChoiceRmsse:0.000000},{d.SingleRmsse:0.000000},{d.Delta.Estimate:0.000000},{d.Delta.Lower:0.000000},{d.Delta.Upper:0.000000}\n");
                }
            }
        }

        // The served policy's gate, the model's share and the mean's bias: the primary data only.
        var policy = new StringBuilder("demand_class,series,policy_rmsse,benchmark,benchmark_rmsse,improvement,passed,served_share\n");
        foreach (var p in primary.Policy.Classes.OrderBy(p => p.Class))
        {
            var improvement = 1 - (p.Rmsse / p.BenchmarkRmsse);
            policy.Append(CultureInfo.InvariantCulture,
                $"{DemandClassifier.Code(p.Class)},{p.SeriesCount},{p.Rmsse:0.0000},{Method(p.Benchmark)},{p.BenchmarkRmsse:0.0000},{improvement:0.0000},{p.Passed},{p.ServedShare:0.0000}\n");
        }

        var choices = new StringBuilder("demand_class,series,model_alone,combination,share\n");
        var chosen = primary.Series.Where(r => r.Backtest.Selected is not null)
            .Select(r => new MethodChoice(r.Class, r.Backtest.Selected!.Value, r.Backtest.SelectedByClassFallback)).ToList();
        foreach (var s in MethodChoices.Shares(chosen))
        {
            choices.Append(CultureInfo.InvariantCulture,
                $"{(s.Class is { } c ? DemandClassifier.Code(c) : "ALL")},{s.Series},{s.ModelAlone},{s.Combination},{s.Share:0.0000}\n");
        }

        var bias = new StringBuilder("demand_class,series,mean_bias,tsb_bias,ses_bias,delta_vs_tsb,lower_tsb,upper_tsb,delta_vs_ses,lower_ses,upper_ses\n");
        foreach (var b in FinalTest.Evaluate(primary.Series, primary.Values, design, ModelTrainer.Methods, TestWeeks.Primary, SingleMethodBy.ClassAtTest).Bias)
        {
            bias.Append(CultureInfo.InvariantCulture,
                $"{DemandClassifier.Code(b.Class)},{b.Series},{b.MeanBias:0.000000},{b.TsbBias:0.000000},{b.SesBias:0.000000},{b.VersusTsb.Estimate:0.000000},{b.VersusTsb.Lower:0.000000},{b.VersusTsb.Upper:0.000000},{b.VersusSes.Estimate:0.000000},{b.VersusSes.Lower:0.000000},{b.VersusSes.Upper:0.000000}\n");
        }

        // The cleaning sensitivity: every class and method, validation and test, with and without (amendment 10 point 5).
        var raw = BacktestSummary.ByClass(primary.Series, ModelTrainer.Methods).ToDictionary(s => (s.Class, s.Set, s.Method));
        var cleaning = new StringBuilder("demand_class,origin_set,method,series,rmsse_raw,rmsse_cleaned,change\n");
        foreach (var s in BacktestSummary.ByClass(cleaned.Series, ModelTrainer.Methods))
        {
            var before = raw[(s.Class, s.Set, s.Method)];
            cleaning.Append(CultureInfo.InvariantCulture,
                $"{DemandClassifier.Code(s.Class)},{Set(s.Set)},{Method(s.Method)},{s.SeriesCount},{before.Rmsse:0.0000},{s.Rmsse:0.0000},{s.Rmsse - before.Rmsse:0.0000}\n");
        }

        var removed = string.Create(CultureInfo.InvariantCulture, $"months_removed,series_cleaned\n{cleaned.MonthsRemoved},{cleaned.SeriesCleaned}\n");

        Write(output, "classes.csv", classes);
        Write(output, "backtest.csv", backtest);
        Write(output, "selection.csv", selection);
        Write(output, "policy.csv", policy);
        Write(output, "choices.csv", choices);
        Write(output, "bias.csv", bias);
        Write(output, "cleaning.csv", cleaning);
        File.WriteAllText(Path.Combine(output, "cleaning-removed.csv"), removed);
        foreach (var (file, title) in new[]
                 {
                     ("classes.csv", "Class mix"), ("policy.csv", "Gate on the served policy (validation, nested 1-4 / 5-6)"),
                     ("choices.csv", "Series whose chosen method uses the model"), ("selection.csv", "Per-series choice against the best single method per class (test)"),
                     ("bias.csv", "The mean's test bias against TSB and SES"), ("cleaning-removed.csv", "Exceptional-demand cleaning: periods removed"),
                 })
        {
            md.Append(CultureInfo.InvariantCulture, $"### {title}\n\n```\n{File.ReadAllText(Path.Combine(output, file))}```\n\n");
        }

        File.WriteAllText(Path.Combine(output, "carparts.md"), md.ToString());
        primary.Series.Count.ShouldBe(2509);
    }

    /// <summary>The archive's series: one per line of the <c>.tsf</c> file, a missing month as null.</summary>
    private static List<double?[]> Read(string archive)
    {
        using var zip = ZipFile.OpenRead(archive);
        using var reader = new StreamReader(zip.Entries.Single(e => e.Name.EndsWith(".tsf", StringComparison.Ordinal)).Open(), Encoding.UTF8);
        var series = new List<double?[]>();
        var data = false;
        while (reader.ReadLine() is { } line)
        {
            if (!data)
            {
                data = line.Trim().Equals("@data", StringComparison.OrdinalIgnoreCase);
                continue;
            }

            if (line.Length == 0)
            {
                continue;
            }

            var values = line[(line.LastIndexOf(':') + 1)..].Split(',');
            series.Add([.. values.Select(v => v == "?" ? (double?)null : double.Parse(v, CultureInfo.InvariantCulture))]);
        }

        return series;
    }

    private static void AppendClasses(StringBuilder csv, string dataset, ExternalBacktestResult run)
    {
        var bases = new (string Basis, Func<SeriesResult, DemandClass?> Class)[]
        {
            ("whole series", r => r.Class),
            ("origin 1", r => r.ClassAt(0)),
            ("origin 7", r => r.ClassAt(run.Design.ValidationOrigins)),
        };
        foreach (var (basis, classOf) in bases)
        {
            foreach (var g in run.Series.GroupBy(r => classOf(r) is { } c ? DemandClassifier.Code(c) : "NO HISTORY").OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                csv.Append(CultureInfo.InvariantCulture, $"{dataset},{basis},{g.Key},{g.Count()}\n");
            }
        }
    }

    private static string Set(OriginSet set) => set == OriginSet.Validation ? "validation" : "test";

    private static string Method(ForecastMethodKind method) =>
        method == ForecastMethodKind.TsbFastTree ? "tsb_fasttree" : ModelTrainer.ToStored(method).ToString().ToLowerInvariant();

    private static void Write(string output, string file, StringBuilder content) => File.WriteAllText(Path.Combine(output, file), content.ToString());
}
