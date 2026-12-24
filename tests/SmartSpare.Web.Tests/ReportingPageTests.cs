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
/// rests on and its breakdown; KPI-01 says "not measured" and a KPI without data says so instead of showing a number.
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
    public void A_qualified_verdict_says_so_in_visible_text_next_to_the_verdict()
    {
        var page = Render<ReportingPage>(p => p.AddCascadingValue(State(User("planner", AppRoles.InventoryPlanner))));
        page.WaitForAssertion(() => page.Find("[data-testid=kpi-KPI-04]"));

        Header("KPI-03").ShouldContain("Target met");
        Header("KPI-03").ShouldContain("Computing time only");
        Header("KPI-04").ShouldContain("Target met");
        Header("KPI-04").ShouldContain("Demo data");

        // The other cards carry no qualifier (as KPI-04 and KPI-05 without the demo dataset): no label.
        page.FindAll("[data-testid=kpi-qualifier]").Count.ShouldBe(2);

        string Header(string code) => page.Find($"[data-testid=kpi-{code}] .mud-card-header").TextContent;
    }

    [Fact]
    public void The_fill_rate_is_not_measured_and_a_kpi_without_data_shows_no_number()
    {
        var page = Render<ReportingPage>(p => p.AddCascadingValue(State(User("planner", AppRoles.InventoryPlanner))));
        page.WaitForAssertion(() => page.Find("[data-testid=kpi-KPI-01]"));

        var fillRate = page.Find("[data-testid=kpi-KPI-01]");
        fillRate.QuerySelector("[data-testid=kpi-value]")!.TextContent.ShouldContain("Not measured");
        fillRate.TextContent.ShouldContain("simulation");

        var stock = page.Find("[data-testid=kpi-KPI-05]");
        stock.QuerySelector("[data-testid=kpi-value]")!.TextContent.ShouldContain("No data yet");
        stock.QuerySelector("[data-testid=kpi-value]")!.TextContent.ShouldNotContain("%");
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
                new("KPI-01", "Unit fill rate", KpiStatuses.NotMeasured, null, "%", 92.0m, "AtLeast",
                    "It needs the inventory simulation, which was not built, so the system does not measure it.", null, null, []),
                new("KPI-02", "Forecast accuracy", KpiStatuses.PerClass, null, "% lower RMSSE", 10.0m, "AtLeast", "The gate per class.", At, 7117,
                    [new("INTERMITTENT", -0.4m, false, null), new("LUMPY", 1.5m, false, null)], ClassesPassing: 0, ClassesDecided: 2),
                new("KPI-03", "Planning lead time", KpiStatuses.Met, 2.95m, "minutes", 15.0m, "AtMost", "The newest run.", At, 7219, [], SourceId: 318, Qualifier: KpiQualifiers.ComputingTimeOnly),
                new("KPI-04", "Recommendation acceptance", KpiStatuses.Met, 83.3m, "%", 80.0m, "AtLeast", "Decisions, all time.", At, 24,
                    [new("2026-12", 83.3m, null, 24)], Qualifier: KpiQualifiers.DemoData),
                new("KPI-05", "Non-moving stock", KpiStatuses.NoData, null, "% of stock value", 10.0m, "AtMost", "Stock without demand.", null, null, []),
            ], At)));
    }
}
