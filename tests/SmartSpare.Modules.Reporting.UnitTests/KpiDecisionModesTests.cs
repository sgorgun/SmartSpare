using SmartSpare.Modules.Reporting.Infrastructure.Queries;

namespace SmartSpare.Modules.Reporting.UnitTests;

/// <summary>KPI-04's decisions by mode (#657) are shown for KPI-04 only, and only when there is a decision.</summary>
public sealed class KpiDecisionModesTests
{
    private static readonly KpiDashboardQueryHandler.KpiRow Row = new("KPI-04", 83.3m, null, 24, "[]", null, false);

    [Fact]
    public void Individual_and_batch_decisions_are_shown_next_to_the_figure()
    {
        var modes = KpiDashboardQueryHandler.Modes(Row with { IndividualDecided = 18, IndividualAcceptanceRatePct = 77.8m, BatchAccepted = 6 })!;

        (modes.IndividualDecisions, modes.IndividualAcceptanceRate, modes.BatchAccepted).ShouldBe((18, 77.8m, 6));
    }

    [Fact]
    public void Batches_alone_have_no_individual_rate() =>
        KpiDashboardQueryHandler.Modes(Row with { IndividualDecided = 0, BatchAccepted = 6 })!.IndividualAcceptanceRate.ShouldBeNull();

    [Fact]
    public void Without_a_decision_or_for_another_kpi_there_is_nothing_to_show()
    {
        KpiDashboardQueryHandler.Modes(Row with { IndividualDecided = 0, BatchAccepted = 0 }).ShouldBeNull();
        KpiDashboardQueryHandler.Modes(Row).ShouldBeNull();
        KpiDashboardQueryHandler.Modes(null).ShouldBeNull();
    }
}
