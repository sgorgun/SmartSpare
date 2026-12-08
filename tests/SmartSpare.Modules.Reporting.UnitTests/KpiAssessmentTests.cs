using SmartSpare.Modules.Reporting.Domain.Kpis;

namespace SmartSpare.Modules.Reporting;

/// <summary>The KPI dashboard's verdicts (STAGE_9_PLAN 1, PR 9b): every KPI against its BA target, and the honest gaps.</summary>
public sealed class KpiAssessmentTests
{
    private static readonly DateTimeOffset AsOf = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void The_dashboard_lists_the_five_kpis_in_the_bas_order_with_their_targets()
    {
        var results = KpiAssessment.Assess([]);

        results.Select(r => r.Definition.Code).ShouldBe(["KPI-01", "KPI-02", "KPI-03", "KPI-04", "KPI-05"]);
        results.Select(r => r.Definition.Target).ShouldBe([92.0m, 10.0m, 15.0m, 80.0m, 10.0m]);
        results.Select(r => r.Definition.Comparison).ShouldBe(
            [KpiComparison.AtLeast, KpiComparison.AtLeast, KpiComparison.AtMost, KpiComparison.AtLeast, KpiComparison.AtMost]);
        results.ShouldAllBe(r => r.Definition.Basis.Length > 0 && r.Definition.Title.Length > 0);
    }

    [Fact]
    public void Without_any_figure_every_kpi_has_no_data_except_the_fill_rate_which_is_not_measured()
    {
        var verdicts = KpiAssessment.Assess([]).Select(r => r.Verdict);

        verdicts.ShouldBe([KpiVerdict.NotMeasured, KpiVerdict.NoData, KpiVerdict.NoData, KpiVerdict.NoData, KpiVerdict.NoData]);
    }

    [Fact]
    public void The_fill_rate_is_never_judged_even_when_a_figure_arrives()
    {
        var result = KpiAssessment.Assess([Figure("KPI-01", 99m)])[0];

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
        var result = KpiAssessment.Assess([Figure(code, (decimal)value)]).Single(r => r.Definition.Code == code);

        result.Verdict.ShouldBe(met ? KpiVerdict.Met : KpiVerdict.NotMet);
        result.Figure!.Value.ShouldBe((decimal)value);
    }

    [Fact]
    public void Forecast_accuracy_is_met_when_any_class_passed_the_gate_whatever_the_rounded_figure_shows()
    {
        // Smooth rounds to 10.0 % but did not pass: the gate compares the unrounded RMSSEs, so its flag decides.
        var notPassed = Figure("KPI-02", 10.0m, new KpiPart("SMOOTH", 10.0m, false, null), new KpiPart("LUMPY", 4.6m, false, null));
        var onePassed = Figure("KPI-02", 4.6m, new KpiPart("LUMPY", 4.6m, false, null), new KpiPart("SMOOTH", 12.1m, true, null));

        KpiAssessment.Assess([notPassed])[1].Verdict.ShouldBe(KpiVerdict.NotMet);
        KpiAssessment.Assess([onePassed])[1].Verdict.ShouldBe(KpiVerdict.Met);
    }

    [Fact]
    public void Forecast_accuracy_has_no_data_when_no_class_was_decided_by_the_gate()
    {
        // A class without a benchmark (passed is null) was not judged; neither was a training without classes.
        KpiAssessment.Gate([new KpiPart("ERRATIC", null, null, null)]).ShouldBe(KpiVerdict.NoData);
        KpiAssessment.Gate([]).ShouldBe(KpiVerdict.NoData);
        KpiAssessment.Assess([Figure("KPI-02", null)])[1].Verdict.ShouldBe(KpiVerdict.NoData);
    }

    [Fact]
    public void A_kpi_whose_figure_is_missing_has_no_data_and_keeps_its_figure_for_the_as_of_time()
    {
        var noDecisions = new KpiFigure("KPI-04", null, null, null, []);

        var result = KpiAssessment.Assess([noDecisions])[3];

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
