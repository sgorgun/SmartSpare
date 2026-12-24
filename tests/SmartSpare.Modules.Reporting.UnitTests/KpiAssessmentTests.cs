using SmartSpare.Modules.Reporting.Domain.Kpis;

namespace SmartSpare.Modules.Reporting;

/// <summary>The KPI dashboard's verdicts (STAGE_9_PLAN 1, PR 9b): every KPI against its BA target, and the honest gaps.</summary>
public sealed class KpiAssessmentTests
{
    private static readonly DateTimeOffset AsOf = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_dashboard_lists_the_five_kpis_in_the_bas_order_with_their_targets()
    {
        var results = KpiAssessment.Assess([], demoData: false);

        results.Select(r => r.Definition.Code).ShouldBe(["KPI-01", "KPI-02", "KPI-03", "KPI-04", "KPI-05"]);
        results.Select(r => r.Definition.Target).ShouldBe([92.0m, 10.0m, 15.0m, 80.0m, 10.0m]);
        results.Select(r => r.Definition.Comparison).ShouldBe(
            [KpiComparison.AtLeast, KpiComparison.AtLeast, KpiComparison.AtMost, KpiComparison.AtLeast, KpiComparison.AtMost]);
        results.ShouldAllBe(r => r.Definition.Basis.Length > 0 && r.Definition.Title.Length > 0);
    }

    [Fact]
    public void Without_any_figure_every_kpi_has_no_data_except_the_fill_rate_which_is_not_measured()
    {
        var verdicts = KpiAssessment.Assess([], demoData: false).Select(r => r.Verdict);

        verdicts.ShouldBe([KpiVerdict.NotMeasured, KpiVerdict.NoData, KpiVerdict.NoData, KpiVerdict.NoData, KpiVerdict.NoData]);
    }

    [Fact]
    public void The_fill_rate_is_never_judged_even_when_a_figure_arrives()
    {
        var result = KpiAssessment.Assess([Figure("KPI-01", 99m)], demoData: false)[0];

        result.Verdict.ShouldBe(KpiVerdict.NotMeasured);
        result.Definition.Basis.ShouldContain("simulation");
    }

    [Theory]
    [InlineData("KPI-03", 2.5, true)]        // a run of 2.5 minutes against at most 15
    [InlineData("KPI-03", 15.0, true)]       // the target itself is met
    [InlineData("KPI-03", 15.01, false)]
    [InlineData("KPI-04", 80.0, true)]       // at least 80 % accepted
    [InlineData("KPI-04", 79.9, false)]
    [InlineData("KPI-05", 10.0, true)]       // at most 10 % of stock value without demand
    [InlineData("KPI-05", 10.1, false)]
    public void A_figure_is_judged_against_its_target_in_its_direction(string code, double value, bool met)
    {
        var result = KpiAssessment.Assess([Figure(code, (decimal)value)], demoData: false).Single(r => r.Definition.Code == code);

        result.Verdict.ShouldBe(met ? KpiVerdict.Met : KpiVerdict.NotMet);
        result.Figure!.Value.ShouldBe((decimal)value);
    }

    [Fact]
    public void Forecast_accuracy_is_judged_per_class_and_never_met_overall_whatever_the_rounded_figure_shows()
    {
        // The owner's decision P2: "N of M classes pass the 10 % gate", no overall verdict. Smooth rounds to 10.0 % but did not
        // pass: the gate compares the unrounded RMSSEs, so its flag counts.
        var nonePassed = Figure("KPI-02", 10.0m, new KpiPart("SMOOTH", 10.0m, false, null), new KpiPart("LUMPY", 4.6m, false, null));
        var onePassed = Figure("KPI-02", 12.1m, new KpiPart("ERRATIC", null, null, null), new KpiPart("LUMPY", 4.6m, false, null),
            new KpiPart("SMOOTH", 12.1m, true, null));

        var none = KpiAssessment.Assess([nonePassed], demoData: false)[1];
        var one = KpiAssessment.Assess([onePassed], demoData: false)[1];

        none.Verdict.ShouldBe(KpiVerdict.PerClass);
        none.Classes.ShouldBe(new ClassTally(0, 2));
        one.Verdict.ShouldBe(KpiVerdict.PerClass);
        one.Classes.ShouldBe(new ClassTally(1, 2), "a class the gate did not decide is not counted");
    }

    [Theory]
    [InlineData("KPI-03", true, 2.5, 20.0, "ComputingTimeOnly")]
    [InlineData("KPI-03", false, 2.5, 20.0, "ComputingTimeOnly")]   // computing time wherever it runs
    [InlineData("KPI-04", true, 85.0, 60.0, "DemoData")]
    [InlineData("KPI-05", true, 9.0, 12.0, "DemoData")]
    [InlineData("KPI-04", false, 85.0, 60.0, null)]                 // an installation with real data shows no such label
    [InlineData("KPI-05", false, 9.0, 12.0, null)]
    public void A_verdict_says_what_it_must_be_read_with_and_stays_the_same(
        string code, bool demoData, double met, double missed, string? qualifier)
    {
        KpiResult Assess(double value) =>
            KpiAssessment.Assess([Figure(code, (decimal)value)], demoData).Single(r => r.Definition.Code == code);

        Assess(met).Verdict.ShouldBe(KpiVerdict.Met);
        Assess(missed).Verdict.ShouldBe(KpiVerdict.NotMet);
        (Assess(met).Qualifier?.ToString()).ShouldBe(qualifier);
        (Assess(missed).Qualifier?.ToString()).ShouldBe(qualifier);
    }

    [Fact]
    public void Without_a_met_or_missed_target_there_is_nothing_to_qualify()
    {
        KpiAssessment.Assess([], demoData: true).ShouldAllBe(r => r.Qualifier == null);
        KpiAssessment.Assess([Figure("KPI-02", 1m, new KpiPart("LUMPY", 1m, false, null))], demoData: true)[1].Qualifier.ShouldBeNull();
    }

    [Fact]
    public void The_planning_lead_time_says_that_the_planners_work_is_not_included() =>
        KpiAssessment.Definitions.Single(d => d.Code == "KPI-03").Basis
            .ShouldContain("The planner's own work, such as reviewing and deciding the recommendations, is not included.");

    [Fact]
    public void Only_forecast_accuracy_carries_a_class_tally()
    {
        var results = KpiAssessment.Assess([Figure("KPI-03", 2.5m), Figure("KPI-02", 1m, new KpiPart("LUMPY", 1m, false, null))], demoData: false);

        results.Where(r => r.Definition.Code != "KPI-02").ShouldAllBe(r => r.Classes == null);
        KpiAssessment.Tally([]).ShouldBe(new ClassTally(0, 0));
    }

    [Fact]
    public void The_planning_lead_time_keeps_the_run_it_comes_from()
    {
        var run = new KpiFigure("KPI-03", 2.5m, AsOf, 140, [], SourceId: 42);

        KpiAssessment.Assess([run], demoData: false)[2].Figure!.SourceId.ShouldBe(42);
    }

    [Fact]
    public void Forecast_accuracy_has_no_data_when_no_class_was_decided_by_the_gate()
    {
        // A class without a benchmark (passed is null) was not judged; neither was a training without classes.
        KpiAssessment.Gate([new KpiPart("ERRATIC", null, null, null)]).ShouldBe(KpiVerdict.NoData);
        KpiAssessment.Gate([]).ShouldBe(KpiVerdict.NoData);
        KpiAssessment.Assess([Figure("KPI-02", null)], demoData: false)[1].Verdict.ShouldBe(KpiVerdict.NoData);
    }

    [Fact]
    public void A_kpi_whose_figure_is_missing_has_no_data_and_keeps_its_figure_for_the_as_of_time()
    {
        var noDecisions = new KpiFigure("KPI-04", null, null, null, []);

        var result = KpiAssessment.Assess([noDecisions], demoData: false)[3];

        result.Verdict.ShouldBe(KpiVerdict.NoData);
        result.Figure.ShouldBe(noDecisions);
    }

    [Fact]
    public void Compare_reads_at_least_and_at_most_both_ways()
    {
        KpiAssessment.Compare(92.0m, 92.0m, KpiComparison.AtLeast).ShouldBe(KpiVerdict.Met);
        KpiAssessment.Compare(91.9m, 92.0m, KpiComparison.AtLeast).ShouldBe(KpiVerdict.NotMet);
        KpiAssessment.Compare(9.9m, 10.0m, KpiComparison.AtMost).ShouldBe(KpiVerdict.Met);
        KpiAssessment.Compare(10.1m, 10.0m, KpiComparison.AtMost).ShouldBe(KpiVerdict.NotMet);
    }

    private static KpiFigure Figure(string code, decimal? value, params KpiPart[] parts) =>
        new(code, value, AsOf, 10, parts);
}
