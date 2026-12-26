using Bunit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.ApiContracts.Inventory;
using SmartSpare.Web.Client.Features.Forecasting;
using SmartSpare.Web.Client.Features.Inventory;
using SmartSpare.Web.Client.Features.MasterData;
using SmartSpare.Web.Client.Http;

namespace SmartSpare.Web.Tests;

/// <summary>
/// The forecasting screens (STAGE_8_PLAN 9, PR 8j): the overview with runs, models and the planning policy; the recommendation
/// cards with all four drivers (NFR08's automated rendering assertion), "Explain calculation" and the decisions; the model
/// evaluation with "try a series"; and one series with its forecast.
/// </summary>
public sealed class ForecastingPagesTests : ClientTestContext
{
    private static readonly DateTimeOffset At = new(2026, 12, 7, 5, 0, 0, TimeSpan.Zero);

    private readonly FakeForecastingClient _forecasting = new();

    public ForecastingPagesTests()
    {
        Services.AddScoped<ForecastingClient>(_ => _forecasting);
        Services.AddScoped<CatalogClient>(_ => new FakeCatalogClient());
        Services.AddScoped<InventoryClient>(_ => new FakeHubs());
        Services.AddLogging();
        Services.AddPermissionAuthorization();
        Services.AddTransient<IAuthorizationService, DefaultAuthorizationService>();
        UseWebAssemblyRenderer();
        Render<MudPopoverProvider>();
    }

    [Fact]
    public void The_overview_lists_the_runs_the_models_and_the_policy_and_a_planner_runs_now()
    {
        var page = Render<ForecastingPage>(p => p.AddCascadingValue(State(User("planner", AppRoles.InventoryPlanner))));

        page.WaitForAssertion(() => page.Find("[data-testid=forecast-runs]").TextContent.ShouldContain("#41"));
        page.Find("[data-testid=forecast-runs]").TextContent.ShouldContain("1020 / 0 / 0 / 60 / 970 ms");
        page.Find("[data-testid=active-models]").TextContent.ShouldContain("INTERMITTENT");
        page.Find("[data-testid=planning-policy]").TextContent.ShouldContain("1.645");

        page.Find("[data-testid=run-now]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=forecasting-notice]").TextContent.ShouldContain("#42"));
        _forecasting.Started.ShouldBe(1);
    }

    [Fact]
    public void Every_recommendation_card_shows_all_four_drivers_with_their_numbers()
    {
        var page = Render<RecommendationsPage>(p => p.AddCascadingValue(State(User("planner", AppRoles.InventoryPlanner))));

        page.WaitForAssertion(() => page.FindAll("[data-testid^=recommendation-5]").Count.ShouldBe(2));
        foreach (var item in FakeForecastingClient.Items)
        {
            var drivers = page.Find($"[data-testid=drivers-{item.Id}]");
            drivers.QuerySelector("[data-testid=driver-a]")!.TextContent.ShouldContain(item.BaseDemand.ToString("0.###", System.Globalization.CultureInfo.CurrentCulture));
            drivers.QuerySelector("[data-testid=driver-b]")!.TextContent.ShouldContain(item.Maintenance.ToString("0.###", System.Globalization.CultureInfo.CurrentCulture));
            drivers.QuerySelector("[data-testid=driver-c]")!.TextContent.ShouldContain(item.LeadTimeBuffer.ToString("0.###", System.Globalization.CultureInfo.CurrentCulture));
            drivers.QuerySelector("[data-testid=driver-d]")!.TextContent.ShouldContain(item.SafetyStock.ToString("0.###", System.Globalization.CultureInfo.CurrentCulture));
        }

        page.Find("[data-testid=recommendation-512]").TextContent.ShouldContain("Move 11 from KLP to PNV");
        page.Find("[data-testid=recommendation-513]").TextContent.ShouldContain("No primary supplier");
    }

    /// <summary>
    /// #582: the prerendered page already holds its largest text, the introduction, so the largest paint lands at the first
    /// paint; the list is loaded only once the page is interactive (the prerender has no session cookie).
    /// </summary>
    [Fact]
    public void While_prerendering_the_page_shows_its_introduction_and_loads_no_recommendations()
    {
        Renderer.SetRendererInfo(new Microsoft.AspNetCore.Components.RendererInfo("Static", isInteractive: false));

        var page = Render<RecommendationsPage>(p => p.AddCascadingValue(State(User("planner", AppRoles.InventoryPlanner))));

        page.Find("[data-testid=recommendations-intro]").TextContent.ShouldContain("Each card proposes a transfer between hubs or a purchase");
        page.FindAll("[data-testid^=recommendation-5]").ShouldBeEmpty();
    }

    [Fact]
    public void The_status_filter_names_each_status_in_words_not_by_its_resource_key()
    {
        var page = Render<RecommendationsPage>(p => p.AddCascadingValue(State(User("planner", AppRoles.InventoryPlanner))));
        page.WaitForAssertion(() => page.FindAll("[data-testid^=recommendation-5]").Count.ShouldBe(2));

        var shown = page.Find("[data-testid=recommendation-status] input, input[data-testid=recommendation-status]").GetAttribute("value");
        shown.ShouldBe("Open");
        page.Markup.ShouldNotContain("RecommendationStatus.");
    }

    [Fact]
    public void A_card_is_found_by_hub_and_part_among_the_decided_ones()
    {
        var page = Render<RecommendationsPage>(p => p.AddCascadingValue(State(User("planner", AppRoles.InventoryPlanner))));
        page.WaitForAssertion(() => page.FindAll("[data-testid^=recommendation-5]").Count.ShouldBe(2));

        page.Find("input[data-testid=recommendation-hub], [data-testid=recommendation-hub] input").Input("pnv");
        page.WaitForAssertion(() => page.FindAll("[data-testid^=recommendation-5]").Count.ShouldBe(1));
        page.Find("[data-testid=recommendation-512]").TextContent.ShouldContain("Move 11 from KLP to PNV");

        page.Find("input[data-testid=recommendation-search], [data-testid=recommendation-search] input").Input(" cp-4821 ");
        page.WaitForAssertion(() => _forecasting.Listed[^1].ShouldBe(("pnv", "cp-4821")));
        page.FindAll("[data-testid^=recommendation-5]").Count.ShouldBe(1);

        page.Find("input[data-testid=recommendation-hub], [data-testid=recommendation-hub] input").Input(string.Empty);
        page.Find("input[data-testid=recommendation-search], [data-testid=recommendation-search] input").Input("seal");
        page.WaitForAssertion(() => page.Find("[data-testid=recommendation-513]").TextContent.ShouldContain("No primary supplier"));
        _forecasting.Listed[^1].ShouldBe(((string?)null, "seal"));
    }

    [Fact]
    public void Explain_shows_the_calculation_and_a_planner_accepts_overrides_with_a_reason_or_rejects()
    {
        var page = Render<RecommendationsPage>(p => p.AddCascadingValue(State(User("planner", AppRoles.InventoryPlanner))));
        page.WaitForAssertion(() => page.Find("[data-testid=explain-512]"));

        page.Find("[data-testid=explain-512]").Click();
        page.WaitForAssertion(() => page.Find("[data-testid=explanation-512]").TextContent.ShouldContain("Requirement"));
        page.Find("[data-testid=explanation-method]").TextContent.ShouldContain("tsb");

        page.Find("[data-testid=accept-512]").Click();
        page.WaitForAssertion(() => _forecasting.Decisions.ShouldContain(("accept", 512L, "9311")));

        page.Find("[data-testid=change-512]").Click();
        page.WaitForAssertion(() => page.Find("[data-testid=override-512]"));
        page.Find("[data-testid=override-512]").Click();
        page.WaitForAssertion(() => page.Find("[data-testid=recommendations-error]").TextContent.ShouldContain("say why"));
        _forecasting.Decisions.Count.ShouldBe(1, "no override without a reason");

        page.Find("input[data-testid=decision-reason], [data-testid=decision-reason] input").Change("Covered by a customer return");
        page.Find("[data-testid=reject-512]").Click();
        page.WaitForAssertion(() => _forecasting.Decisions.ShouldContain(("reject", 512L, "9311")));
    }

    [Fact]
    public void The_model_page_shows_the_evaluation_and_tries_a_series_with_the_model_for_comparison()
    {
        var page = Render<ModelsPage>(p => p.AddCascadingValue(State(User("planner", AppRoles.InventoryPlanner))));
        page.WaitForAssertion(() => page.Find("[data-testid=model-versions]").TextContent.ShouldContain("v7.2"));
        page.Find("[data-testid=model-ethics]").TextContent.ShouldContain("never decides alone", customMessage: "the ethical-use note (15.3)");

        page.Find("[data-testid=model-versions] tbody tr").Click();
        page.WaitForAssertion(() => page.Find("[data-testid=model-benchmarks]").TextContent.ShouldContain("tsb_fasttree"));
        page.WaitForAssertion(() => page.Find("[data-testid=model-series]").TextContent.ShouldContain("CP-4821"));
        page.Find("[data-testid=model-gate]").TextContent.ShouldContain("has not passed the gate");

        page.Find("textarea[data-testid=try-weeks], [data-testid=try-weeks] textarea").Change("0 2 0 1 0 3");
        page.Find("[data-testid=try-run]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=try-comparison]").TextContent.ShouldContain("not promoted by the gate"));
        _forecasting.Tried.ShouldHaveSingleItem().Weeks.ShouldBe([0m, 2m, 0m, 1m, 0m, 3m]);
    }

    [Fact]
    public void The_series_page_opens_from_its_query_and_shows_the_history_and_the_forecast()
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo("forecasting/series?warehouseId=2&partId=4821");
        var page = Render<SeriesPage>(p => p.AddCascadingValue(State(User("planner", AppRoles.InventoryPlanner))));

        page.WaitForAssertion(() => page.Find("[data-testid=series-method]").TextContent.ShouldContain("tsb"));
        page.Find("[data-testid=series-table]").TextContent.ShouldContain("3.4");
        page.Find("[data-testid=series-chart]").TextContent.ShouldContain("Forecast");
        page.Find("[data-testid=series-chart]").TextContent.ShouldNotContain("Total");

        // The fields name the link's hub and part, so Show works again without choosing them (#662).
        page.WaitForAssertion(() => page.FindAll("input").Select(i => i.GetAttribute("value")).ShouldContain("PNV"));
        page.WaitForAssertion(() => page.FindAll("input").Select(i => i.GetAttribute("value")).ShouldContain("CP-4821 — Hydraulic filter"));
        page.Find("[data-testid=series-show]").Click();
        page.WaitForAssertion(() => _forecasting.SeriesRead.ShouldBe([((short)2, 4821L), ((short)2, 4821L)]));
    }

    [Fact]
    public void The_series_page_asks_for_a_hub_and_a_part_by_name()
    {
        var page = Render<SeriesPage>(p => p.AddCascadingValue(State(User("planner", AppRoles.InventoryPlanner))));

        page.Find("[data-testid=series-show]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=series-error]").TextContent.ShouldContain("Choose a hub and a part."));
        _forecasting.SeriesRead.ShouldBeEmpty();
    }

    /// <summary>#662: "none trained" and "trained, but none passed the gate" are different states.</summary>
    [Theory]
    [InlineData(null, "No model has been trained yet.", false)]
    [InlineData("training", "No model has been trained yet.", false)]
    [InlineData("rejected", "The statistical methods serve the forecast.", true)]
    public void The_overview_tells_untrained_from_not_passed(string? status, string message, bool link)
    {
        _forecasting.Models = status is null ? [] : [new(4, "v1.4", "fasttree", "LUMPY", status, 0.9m, 1m, At, null, false, null)];
        var page = Render<ForecastingPage>(p => p.AddCascadingValue(State(User("planner", AppRoles.InventoryPlanner))));

        page.WaitForAssertion(() => page.Find("[data-testid=no-active-models]").TextContent.ShouldContain(message));
        page.FindAll("a[data-testid=to-models][href='/forecasting/models']").Count.ShouldBe(link ? 1 : 0);
    }

    private sealed class FakeHubs() : InventoryClient(new HttpClient())
    {
        public override Task<ApiResult<IReadOnlyList<WarehouseDto>>> ListWarehousesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult.Success<IReadOnlyList<WarehouseDto>>([new(1, "KLP", "Klaipeda", "Klaipeda", null, true, null, null, false, "1")]));
    }

    private sealed class FakeForecastingClient() : ForecastingClient(new HttpClient())
    {
        public static readonly RecommendationSummary[] Items =
        [
            new(512, "Transfer", "Open", At, 2, "PNV", 4821, "CP-4821", "Hydraulic filter", "CLAAS", 3.4m, 8m, 6.8m, 3.8m, -11m, 11m, "KLP", null, false, 45m, 235m, false, "9311"),
            new(513, "Purchase", "Open", At, 1, "KLP", 4822, "CP-4822", "Seal kit", "CLAAS", 1m, 0m, 2m, 1.5m, -2m, 4m, null, null, true, null, null, false, "9312"),
        ];

        public int Started { get; private set; }

        public List<(string Decision, long Id, string Version)> Decisions { get; } = [];

        public List<PredictionRequest> Tried { get; } = [];

        public override Task<ApiResult<List<ForecastRunSummary>>> ListRunsAsync(int take = 10, CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult.Success(new List<ForecastRunSummary> { new(41, "Succeeded", "scheduler", At, At.AddSeconds(9), new DateOnly(2026, 12, 7), 7219, At, 186, 1020, 0, 0, 60, 970, null) }));

        public override Task<ApiResult<ForecastRunDto>> StartRunAsync(CancellationToken cancellationToken = default)
        {
            Started++;
            return Task.FromResult(ApiResult.Success(new ForecastRunDto(42, "Pending", "user", At, null, null, 0, 12, new DateOnly(2026, 12, 7), null, null)));
        }

        public override Task<ApiResult<PlanningPolicyDto>> GetPolicyAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult.Success(new PlanningPolicyDto(0.950m, 1.645m, 1, 12, At, "7")));

        public List<ModelVersionSummary> Models { get; set; } = [new(7, "v7.2", "fasttree", "INTERMITTENT", "candidate", 0.74m, 0.9m, At, null, false, null, 2000, 0.16m)];

        public List<(short Hub, long Part)> SeriesRead { get; } = [];

        public override Task<ApiResult<List<ModelVersionSummary>>> ListModelsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult.Success(Models));

        public override Task<ApiResult<ModelVersionDetails>> GetModelAsync(int id, CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult.Success(new ModelVersionDetails(
                new ModelVersionSummary(7, "v7.2", "fasttree", "INTERMITTENT", "candidate", 0.74m, 0.9m, At, null, false, null), "{}", new DateOnly(2024, 12, 2),
                new DateOnly(2026, 9, 27), new DateOnly(2026, 9, 28), new DateOnly(2026, 11, 29), null, null,
                [new ModelBenchmark("tsb", "validation", 2000, 0.74m, 0.9m, -0.1m), new ModelBenchmark("tsb_fasttree", "validation", 2000, 0.76m, 1.0m, 0m)], null, null, null)));

        public override Task<ApiResult<List<ModelSeriesChoice>>> ListModelSeriesAsync(int id, string? search, CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult.Success(new List<ModelSeriesChoice> { new("KLP", 4821, "CP-4821", "INTERMITTENT", "tsb", "tsb", 0.71m) }));

        public override Task<ApiResult<PredictionResult>> TrySeriesAsync(PredictionRequest request, CancellationToken cancellationToken = default)
        {
            Tried.Add(request);
            return Task.FromResult(ApiResult.Success(new PredictionResult(
                "Intermittent", "tsb", "the class's best baseline", [new(1, new DateOnly(2026, 12, 7), 0.8m, 0m, 2.6m)], null,
                new PredictionComparison("not promoted by the gate — for comparison", false, 7, [0.9m], [0.85m]), ["No peer demand."])));
        }

        public List<(string? Hub, string? Search)> Listed { get; } = [];

        public override Task<ApiResult<RecommendationList>> ListRecommendationsAsync(RecommendationQuery query, CancellationToken cancellationToken = default)
        {
            var (hub, search) = (query.Hub, query.Search);
            Listed.Add((hub, search));
            var found = Items
                .Where(i => hub is null || string.Equals(i.Hub, hub, StringComparison.OrdinalIgnoreCase))
                .Where(i => search is null || i.OemPartNumber!.Contains(search, StringComparison.OrdinalIgnoreCase)
                            || i.Description!.Contains(search, StringComparison.OrdinalIgnoreCase))
                .ToList();
            return Task.FromResult(ApiResult.Success(new RecommendationList(found, found.Count)));
        }

        public override Task<ApiResult<RecommendationExplanation>> ExplainAsync(long id, CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult.Success(Explanation(id)));

        public override Task<ApiResult<RecommendationExplanation>> AcceptAsync(long id, string version, CancellationToken cancellationToken = default) =>
            Decide("accept", id, version);

        public override Task<ApiResult<RecommendationExplanation>> OverrideAsync(long id, RecommendationOverride request, string version, CancellationToken cancellationToken = default) =>
            Decide("override", id, version);

        public override Task<ApiResult<RecommendationExplanation>> RejectAsync(long id, RecommendationRejection request, string version, CancellationToken cancellationToken = default) =>
            Decide("reject", id, version);

        public override Task<ApiResult<SeriesView>> GetSeriesAsync(short warehouseId, long partId, CancellationToken cancellationToken = default)
        {
            SeriesRead.Add((warehouseId, partId));
            return Task.FromResult(ApiResult.Success(new SeriesView(
                warehouseId, "PNV", partId, "CP-4821", "Hydraulic filter", 41, "tsb", "INTERMITTENT", 1.3m, false, null, 3.8m, 9.1m,
                [new(new DateOnly(2026, 11, 30), 2m, 0m)], [new(new DateOnly(2026, 12, 7), 3.4m, 4m, 7.4m, 4.1m, 11.2m)])));
        }

        private Task<ApiResult<RecommendationExplanation>> Decide(string decision, long id, string version)
        {
            Decisions.Add((decision, id, version));
            return Task.FromResult(ApiResult.Success(Explanation(id)));
        }

        private static RecommendationExplanation Explanation(long id) => new(
            id, "Transfer", "Open", At, 41, "v7.2", "PNV", 4821, "CP-4821", "Hydraulic filter", "CLAAS",
            [new("a", "Base demand", 3.4m, 15.5m), new("b", "Maintenance", 8m, 36.4m), new("c", "Lead-time buffer", 6.8m, 30.9m), new("d", "Safety stock", 3.8m, 17.3m)],
            22m, 6m, 5m, -11m, 11m, 11m, new RecommendationMethod("tsb", "Intermittent", false, 0.71m, 0.74m, "tsb_fasttree", 0.76m, "ma3", 0.81m),
            new RecommendationPolicy(2m, "supplier", 1.645m, 1, 1.3m, "computed"), [], [], [],
            new RecommendationSource("KLP", 6m, null, false, null, null, null, 45m, 280m, 235m), Version: "9311");
    }
}
