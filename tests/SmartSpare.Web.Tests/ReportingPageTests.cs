using Bunit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Reporting;
using SmartSpare.Web.Client.Features.Reporting;
using SmartSpare.Web.Client.Http;

namespace SmartSpare.Web.Tests;

/// <summary>
/// The KPI dashboard (STAGE_9_PLAN 1, PR 9b): one card per KPI with its figure, target and status in words, what the figure
/// rests on and its breakdown; the simulated results stand apart under "Simulated" (#645) and a KPI without data says so instead of showing a number.
/// </summary>
public sealed class ReportingPageTests : ClientTestContext
{
    private static readonly DateTimeOffset At = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeReportingClient _reporting = new();

    public ReportingPageTests()
    {
        Services.AddScoped<ReportingClient>(_ => _reporting);
        Services.AddLogging();
        Services.AddPermissionAuthorization();
        Services.AddTransient<IAuthorizationService, DefaultAuthorizationService>();
        UseWebAssemblyRenderer();
        Render<MudPopoverProvider>();
    }

    [Fact]
    public void Every_kpi_shows_its_figure_target_and_status_in_words()
    {
        var page = Render<ReportingPage>(p => p.AddCascadingValue(State(User("sponsor", AppRoles.Sponsor))));

        page.WaitForAssertion(() => page.FindAll("[data-testid^=kpi-KPI-0]").Count.ShouldBe(5));

        var leadTime = page.Find("[data-testid=kpi-KPI-03]");
        leadTime.QuerySelector("[data-testid=kpi-value]")!.TextContent.ShouldContain("2.95 minutes");
        leadTime.QuerySelector("[data-testid=kpi-target]")!.TextContent.ShouldContain("at most 15 minutes");
        leadTime.TextContent.ShouldContain("Target met");
        leadTime.QuerySelector("[data-testid=kpi-as-of]")!.TextContent.ShouldContain("Run 318 of"); // P3: the run's id and date

        // P2: forecast accuracy per class only, "N of M classes pass the 10 % gate", never "Target met" or "not met".
        var accuracy = page.Find("[data-testid=kpi-KPI-02]");
        accuracy.QuerySelector("[data-testid=kpi-value]")!.TextContent.ShouldContain("0 of 2 classes pass the 10 % gate");
        accuracy.TextContent.ShouldContain("Judged per class");
        accuracy.TextContent.ShouldNotContain("Target met");
        accuracy.TextContent.ShouldNotContain("Target not met");
        accuracy.QuerySelector("[data-testid=kpi-target]")!.TextContent.ShouldContain("at least 10 % lower RMSSE");
        var classes = page.Find("[data-testid=kpi-breakdown-KPI-02]").TextContent;
        classes.ShouldContain("LUMPY");
        classes.ShouldContain("below the gate");

        page.Find("[data-testid=kpi-breakdown-KPI-04]").TextContent.ShouldContain("24 decisions");
    }

    [Fact]
    public void The_acceptance_card_shows_the_individual_decisions_next_to_the_overall_figure()
    {
        var page = Render<ReportingPage>(p => p.AddCascadingValue(State(User("planner", AppRoles.InventoryPlanner))));
        page.WaitForAssertion(() => page.Find("[data-testid=kpi-KPI-04]"));

        var card = page.Find("[data-testid=kpi-KPI-04]");
        card.QuerySelector("[data-testid=kpi-value]")!.TextContent.ShouldContain("83.3");
        card.QuerySelector("[data-testid=kpi-decision-modes]")!.TextContent.Trim()
            .ShouldBe("Individual decisions: 77.8 % of 18 accepted. Accepted in batches: 6.");
        page.FindAll("[data-testid=kpi-decision-modes]").Count.ShouldBe(1, "only KPI-04 has them");
    }

    [Fact]
    public void A_qualified_verdict_says_so_in_visible_text_next_to_the_verdict()
    {
        var page = Render<ReportingPage>(p => p.AddCascadingValue(State(User("planner", AppRoles.InventoryPlanner))));
        page.WaitForAssertion(() => page.Find("[data-testid=kpi-KPI-04]"));

        Header("KPI-03").ShouldContain("Target met");
        Header("KPI-03").ShouldContain("Computing time only");
        Header("KPI-04").ShouldContain("Target met");
        Header("KPI-04").ShouldContain("Demo data");

        Header("KPI-01").ShouldContain("Target not met");
        Header("KPI-01").ShouldContain("Simulated");

        // The other cards carry no qualifier (as KPI-04 and KPI-05 without the demo dataset): no label.
        page.FindAll("[data-testid=kpi-qualifier]").Count.ShouldBe(3);

        string Header(string code) => page.Find($"[data-testid=kpi-{code}] .mud-card-header").TextContent;
    }

    [Fact]
    public void A_simulated_fill_rate_stands_with_its_stock_value_and_a_kpi_without_data_shows_no_number()
    {
        var page = Render<ReportingPage>(p => p.AddCascadingValue(State(User("planner", AppRoles.InventoryPlanner))));
        page.WaitForAssertion(() => page.Find("[data-testid=kpi-KPI-01]"));

        var fillRate = page.Find("[data-testid=kpi-KPI-01]");
        fillRate.QuerySelector("[data-testid=kpi-value]")!.TextContent.ShouldContain("82.38 % with EUR 5.41 M of stock");
        var results = fillRate.QuerySelectorAll("[data-testid=kpi-simulated-result]");
        results.Length.ShouldBe(2);
        results[0].TextContent.ShouldContain("95 % interval 82.02 to 82.74");
        results[1].TextContent.ShouldContain("+7.38 points");
        results[1].TextContent.ShouldContain("95 % interval +7.10 to +7.67");
        results[1].TextContent.ShouldNotContain("Target", Case.Insensitive, "a comparison without a rule has no verdict");

        var stock = page.Find("[data-testid=kpi-KPI-05]");
        stock.QuerySelector("[data-testid=kpi-value]")!.TextContent.ShouldContain("No data yet");
        stock.QuerySelector("[data-testid=kpi-value]")!.TextContent.ShouldNotContain("%");
    }

    [Fact]
    public void The_two_simulated_results_of_non_moving_stock_are_equally_visible_and_apart_from_the_live_figure()
    {
        var page = Render<ReportingPage>(p => p.AddCascadingValue(State(User("planner", AppRoles.InventoryPlanner))));
        page.WaitForAssertion(() => page.Find("[data-testid=kpi-simulation-KPI-05]"));

        var block = page.Find("[data-testid=kpi-simulation-KPI-05]");
        block.QuerySelector("h3")!.TextContent.ShouldBe("Simulated");
        var results = block.QuerySelectorAll("[data-testid=kpi-simulated-result]");
        results.Length.ShouldBe(2);
        results[0].TextContent.ShouldContain("7.44 % of stock value");
        results[0].TextContent.ShouldContain("Target met");
        results[1].TextContent.ShouldContain("26.43 % of stock value");
        results[1].TextContent.ShouldContain("Target not met");
        Classes(results[0]).ShouldBe(Classes(results[1]), "the same size and weight");
        block.QuerySelector("[data-testid=kpi-simulation-note]")!.TextContent.ShouldBe("The target is met only when the parts still sell at another hub.");
        page.Find("[data-testid=kpi-KPI-05] [data-testid=kpi-value]").TextContent.ShouldNotContain("7.44");
        page.FindAll("[data-testid=kpi-simulation-KPI-04]").ShouldBeEmpty();

        static string Classes(AngleSharp.Dom.IElement result) => string.Join('|', result.QuerySelectorAll(".mud-typography").Select(e => e.ClassName));
    }

    [Fact]
    public void A_refusal_is_shown_as_a_readable_message()
    {
        _reporting.Next = ApiResult.Failure<KpiDashboard>(new ProblemInfo(403, "Authorization.Forbidden", null, "Not allowed.", "t1"));

        var page = Render<ReportingPage>(p => p.AddCascadingValue(State(User("planner", AppRoles.InventoryPlanner))));

        page.WaitForAssertion(() => page.Find("[data-testid=reporting-error]"));
        page.FindAll("[data-testid^=kpi-KPI-0]").ShouldBeEmpty();
    }

    private sealed class FakeReportingClient() : ReportingClient(new HttpClient())
    {
        public ApiResult<KpiDashboard>? Next { get; set; }

        public override Task<ApiResult<KpiDashboard>> GetKpisAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Next ?? ApiResult.Success(new KpiDashboard(
            [
                new("KPI-01", "Unit fill rate", KpiStatuses.NotMet, 82.38m, "%", 92.0m, "AtLeast", "From the inventory simulation.", null, null, [],
                    Qualifier: KpiQualifiers.Simulated, Simulation: new([
                        new("SmartSpare", 82.38m, 82.02m, 82.74m, "%", 5.41m, KpiStatuses.NotMet),
                        new("SmartSpare minus today's rules", 7.38m, 7.10m, 7.67m, "points", null, null)], null, "Ten generated datasets.")),
                new("KPI-02", "Forecast accuracy", KpiStatuses.PerClass, null, "% lower RMSSE", 10.0m, "AtLeast", "The gate per class.", At, 7117,
                    [new("INTERMITTENT", -0.4m, false, null), new("LUMPY", 1.5m, false, null)], ClassesPassing: 0, ClassesDecided: 2),
                new("KPI-03", "Planning lead time", KpiStatuses.Met, 2.95m, "minutes", 15.0m, "AtMost", "The newest run.", At, 7219, [], SourceId: 318, Qualifier: KpiQualifiers.ComputingTimeOnly),
                new("KPI-04", "Recommendation acceptance", KpiStatuses.Met, 83.3m, "%", 80.0m, "AtLeast", "Decisions, all time.", At, 24,
                    [new("2026-12", 83.3m, null, 24)], Qualifier: KpiQualifiers.DemoData, DecisionModes: new(18, 77.8m, 6)),
                new("KPI-05", "Non-moving stock", KpiStatuses.NoData, null, "% of stock value", 10.0m, "AtMost", "Stock without demand.", null, null, [],
                    Simulation: new([
                        new("Parts still sell at another hub", 7.44m, 7.01m, 7.87m, "% of stock value", null, KpiStatuses.Met),
                        new("Whole parts stop at every hub", 26.43m, 26.12m, 26.75m, "% of stock value", null, KpiStatuses.NotMet)],
                        "The target is met only when the parts still sell at another hub.", "Ten generated datasets.")),
            ], At)));
    }
}
