using System.Text.Json;

namespace SmartSpare.Simulation;

/// <summary>
/// The variants, jobs and decision rules fixed before the full run (SIMULATION_PROTOCOL.md, sections 8 to 11), on made-up results.
/// </summary>
public sealed class EvaluationTests
{
    [Fact]
    public void There_are_28_variants_in_140_jobs_and_110_runs_train_the_model()
    {
        Variant.All.Count.ShouldBe(28);
        Variant.All.Select(v => v.Id).Distinct().Count().ShouldBe(28);
        Variant.All.Count(v => v.Stage == 1).ShouldBe(4);
        Variant.All.Count(v => v.Trains).ShouldBe(11, "of ten seeds each: the protocol's 120 without the ten benchmark runs, which train no ML model");
        Variant.All.Count(v => v.Id.StartsWith("asis-min", StringComparison.Ordinal)).ShouldBe(11);

        var (primary, secondary) = (Jobs.Of(1, Seeds.Full), Jobs.Of(2, Seeds.Full));
        (primary.Count, secondary.Count).ShouldBe((40, 100));
        primary.Concat(secondary).SelectMany(j => j.Variants.Split(',').Select(v => (v, j.Seed))).Distinct().Count().ShouldBe(280);
        secondary.Count(j => j.Variants.Split(',').Length == 15).ShouldBe(10);
    }

    [Fact]
    public void A_sensitivity_run_changes_one_thing_against_its_primary_run()
    {
        foreach (var variant in Variant.All.Where(v => v.Stage == 2 && !v.Id.StartsWith("asis-min", StringComparison.Ordinal)))
        {
            var primary = Variant.All.Where(v => v.Stage == 1 && v.Forecast == ForecastPolicy.Served && variant.Id.StartsWith(v.Id, StringComparison.Ordinal)).MaxBy(v => v.Id.Length)!;
            bool[] changes =
            [
                variant.Transfers != primary.Transfers, variant.Forecast != primary.Forecast, variant.ServiceLevel != primary.ServiceLevel,
                variant.Data.UnadjustedStart, variant.Data.WholePartsStop, variant.Backorders, variant.FullDemandSeen, variant.Legacy != primary.Legacy,
            ];
            changes.Count(c => c).ShouldBe(1, variant.Id);
        }
    }

    [Fact]
    public void An_estimate_is_the_t_interval_of_the_ten_seeds()
    {
        var e = Estimate.Of([1, 2, 3, 4, 5, 6, 7, 8, 9, 10]);

        (e.Mean, e.Min, e.Max).ShouldBe((5.5, 1.0, 10.0));
        e.Sd.ShouldBe(3.02765, 1e-5);
        e.Lower.ShouldBe(3.33415, 1e-5);
        e.Upper.ShouldBe(7.66585, 1e-5);
        Should.Throw<ArgumentException>(() => Estimate.Of([1, 2, 3])).Message.ShouldContain("all 10 seeds");
    }

    [Fact]
    public void The_verdicts_use_the_end_of_the_interval_that_the_protocol_names()
    {
        Evaluation.FillTargetMet(new Estimate(93, 1, 90, 95, 92.0, 94)).ShouldBeTrue();
        Evaluation.FillTargetMet(new Estimate(93, 1, 90, 95, 91.99, 94)).ShouldBeFalse("the mean is above the target, its lower end is not");
        Evaluation.NonMovingTargetMet(new Estimate(9, 1, 7, 11, 8, 10.0)).ShouldBeTrue();
        Evaluation.NonMovingTargetMet(new Estimate(9, 1, 7, 11, 8, 10.01)).ShouldBeFalse();
        Evaluation.NotLower(new Estimate(0, 1, -1, 1, -0.5, 0.5)).ShouldBeTrue();
        Evaluation.NotLower(new Estimate(0, 1, -1, 1, -0.51, 0.51)).ShouldBeFalse();
    }

    [Fact]
    public void The_report_prints_the_primary_results_with_the_companion_of_KPI_05_and_every_variant()
    {
        var report = new Evaluation([.. Results()]).Report();

        report.ShouldContain("| KPI-01 | (c), pieces, peak of year 1 | 95.00 % | 95.00 to 95.00 | lower end at least 92.0 % | met |");
        report.ShouldContain("| KPI-01, baseline | (a), the same measure; BA estimate 74.5 % | 80.00 % |");
        report.ShouldContain("| KPI-05 | (c), year 2 | 9.00 % | 9.00 to 9.00 | upper end at most 10.0 % | met |");
        report.ShouldContain("| KPI-05, companion | (c), year 2, whole parts stop | 13.00 % | 13.00 to 13.00 | the same | **not met** |");
        report.ShouldContain("the target is met only when the parts still sell at another hub");
        report.ShouldContain("served minus benchmark forecast, points | 1.00 | 1.00 to 1.00 |");
        report.ShouldContain("KPI-02 stays not met whatever its second condition shows");
        foreach (var variant in Variant.All)
        {
            report.ShouldContain($"| {variant.Id} | Fill rate, % |");
        }
    }

    [Fact]
    public void An_incomplete_set_a_second_commit_other_data_and_the_pilot_are_refused()
    {
        var results = Results().ToList();
        void Refused(List<RunResult> changed, string reason) => Should.Throw<ArgumentException>(() => new Evaluation(changed)).Message.ShouldContain(reason);

        Refused(results[1..], "missing");
        Refused([results[0] with { Commit = "b" }, .. results[1..]], "more than one commit");
        Refused([results[0] with { DatasetSha256 = "other" }, .. results[1..]], "same data");
        Refused([results[0] with { Seed = Seeds.Pilot }, .. results[1..]], "never the pilot");
        Refused([results[0] with { Measures = null }, .. results[1..]], "never the pilot");
    }

    [Fact]
    public void The_pilot_s_measures_are_never_stored_and_other_seeds_are_refused()
    {
        var variant = Variant.Find(Variant.AsIs);
        RunResult Run(int seed)
        {
            var data = DatasetGenerator.Generate(seed, variant.Data, 10);
            return RunResult.Of(variant, data, "a", "", new Simulator(data, variant, new LegacyRules(data, variant.Legacy!)).Run(), 0, 0, 0);
        }

        var pilot = Run(Seeds.Pilot);
        pilot.Measures.ShouldBeNull();
        var stored = JsonSerializer.Serialize(pilot, RunResult.Json);
        stored.ShouldContain("\"Measures\": null");
        stored.ShouldNotContain("NonMoving");
        stored.ShouldNotContain("\"Served\":");
        pilot.Checks.Decisions.ShouldBe(Timeline.Weeks - Timeline.StartWeek);

        var full = Run(2601);
        var read = JsonSerializer.Deserialize<RunResult>(JsonSerializer.Serialize(full, RunResult.Json), RunResult.Json)!;
        read.Measures.ShouldNotBeNull().Fill.ShouldBe(full.Measures!.Fill, "a stored result reads back as it was");
        read.Settings.ShouldBe(variant);
        read.Checks.Requested.ShouldBe(full.Checks.Requested);
        Should.Throw<ArgumentOutOfRangeException>(() => Seeds.Require(2611));
    }

    [Fact]
    public void The_checks_report_shows_what_is_wrong_and_never_a_result()
    {
        var variant = Variant.Find(Variant.AsIs);
        var run = new RunResult(variant.Id, Seeds.Pilot, "a", "h", variant, "", new RunChecks { Decisions = 117, BalancesVerified = 5, Requested = 9 }, new RuleRecord(), 0, 60, 0, null);
        var smart = Variant.Find(Variant.WithTransfers);

        RunReport.Problems([run]).ShouldBeEmpty();
        RunReport.Of([run]).ShouldContain("Every check holds.");
        RunReport.Problems([run, run with { Variant = smart.Id, Settings = smart, DatasetSha256 = "other" }]).ShouldBe([
            "smartspare 2699: 0 trainings instead of 9.",
            "Seed 2699: variants with the same data options did not run on the same demand.",
        ]);
        RunReport.Problems([run with { Checks = new RunChecks { Decisions = 116, Transfers = 1 } }]).Count.ShouldBe(4);
        RunReport.Problems([run with { Measures = Measures(variant) }]).ShouldHaveSingleItem().ShouldContain("measures were stored");
        RunReport.Of([run with { Seed = 2601, Measures = Measures(variant) }]).ShouldNotContain("80");
    }

    private static IEnumerable<RunResult> Results() => Variant.All.SelectMany(v => Seeds.Full.Select(seed => new RunResult(
        v.Id, seed, "a", $"{seed} {v.Data}", v, "", new RunChecks { Requested = seed }, new RuleRecord(), 0, 0, 0, Measures(v))));

    private static RunMeasures Measures(Variant variant)
    {
        var served = variant.Id switch
        {
            Variant.WithTransfers => 95,
            Variant.BenchmarkForecast => 94,
            _ => 80,
        };
        var share = variant.Data.WholePartsStop ? 0.13 : 0.09;
        int[] years = [2024, 2025];
        bool[] seasons = [false, true];
        return new RunMeasures(
            [.. Enum.GetValues<Unit>().SelectMany(u => years.SelectMany(y => seasons.Select(p => new FillCell(u, y, p, 100, served))))],
            [.. years.Select(y => new StockYear(y, 1e7, share, share, share))], [.. years.Select(y => new OrderYear(y, 1, 1, 1, 1, 1))]);
    }
}
