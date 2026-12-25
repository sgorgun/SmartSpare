using System.Diagnostics;
using Bunit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Web.Client.Features.Forecasting;
using SmartSpare.Web.Client.Features.MasterData;
using SmartSpare.Web.Client.Http;

namespace SmartSpare.Web.Tests;

/// <summary>
/// The rendering work (FRONTEND.md 9.5, #585), measured: with 100 recommendation cards, opening one explanation renders one
/// card, not all of them (the cards were inline markup of the page, so each change of the page rendered all 100); 200
/// model series render only the rows <c>Virtualize</c> needs. The times are written to the test output as a measurement;
/// only the render counts are asserted.
/// </summary>
public sealed class RenderingPerformanceTests : ClientTestContext
{
    private static readonly DateTimeOffset At = new(2026, 12, 7, 5, 0, 0, TimeSpan.Zero);

    private readonly ManyItemsClient _forecasting = new();

    public RenderingPerformanceTests()
    {
        Services.AddScoped<ForecastingClient>(_ => _forecasting);
        Services.AddScoped<CatalogClient>(_ => new FakeCatalogClient());
        Services.AddLogging();
        Services.AddPermissionAuthorization();
        Services.AddTransient<IAuthorizationService, DefaultAuthorizationService>();
        UseWebAssemblyRenderer();
        Render<MudPopoverProvider>();
    }

    [Fact]
    public void Opening_one_explanation_renders_only_its_card()
    {
        var page = Render<RecommendationsPage>(p => p.AddCascadingValue(State(User("planner", AppRoles.InventoryPlanner))));
        ShowAll(page);
        var before = Settled(page);

        var watch = Stopwatch.StartNew();
        page.Find("[data-testid=explain-1042]").Click();
        page.WaitForElement("[data-testid=explanation-1042]");
        watch.Stop();
        var after = Settled(page);

        var changed = after.Where(card => card.Value != before[card.Key]).Select(card => card.Key).ToList();
        changed.ShouldBe([1042L], "only the card whose explanation opened renders again; before #585 the cards were the page's own markup, so all 100 did");
        Xunit.TestContext.Current.TestOutputHelper?.WriteLine($"#585: explanation opened among {ManyItemsClient.Count} cards: {changed.Count} card rendered again, {watch.Elapsed.TotalMilliseconds:0.0} ms to the explanation");
    }

    [Fact]
    public void The_cards_render_in_steps_and_the_rest_on_request()
    {
        var page = Render<RecommendationsPage>(p => p.AddCascadingValue(State(User("planner", AppRoles.InventoryPlanner))));
        page.WaitForAssertion(() => page.FindComponents<RecommendationCard>().Count.ShouldBe(RecommendationsPage.CardsPerStep));
        page.Find("[data-testid=recommendations-more]").TextContent.ShouldContain($"Show {RecommendationsPage.CardsPerStep} more ({ManyItemsClient.Count - RecommendationsPage.CardsPerStep} not shown)");

        page.Find("[data-testid=recommendations-more]").Click();
        page.WaitForAssertion(() => page.FindComponents<RecommendationCard>().Count.ShouldBe(2 * RecommendationsPage.CardsPerStep));

        ShowAll(page);
        page.FindAll("[data-testid=recommendations-more]").ShouldBeEmpty("every card is shown");
    }

    [Fact]
    public void Choosing_one_purchase_for_a_batch_renders_only_its_card()
    {
        var page = Render<RecommendationsPage>(p => p.AddCascadingValue(State(User("planner", AppRoles.InventoryPlanner))));
        ShowAll(page);
        var before = Settled(page);

        page.Find("input[data-testid=select-1042], [data-testid=select-1042] input").Change(true);
        page.WaitForElement("[data-testid=batch-accept-selected]");
        var after = Settled(page);

        after.Where(card => card.Value != before[card.Key]).Select(card => card.Key).ShouldBe([1042L]);
    }

    private static void ShowAll(IRenderedComponent<RecommendationsPage> page)
    {
        page.WaitForElement("[data-testid=recommendations-more]");
        while (page.FindAll("[data-testid=recommendations-more]").Count > 0)
        {
            var shown = page.FindComponents<RecommendationCard>().Count;
            page.Find("[data-testid=recommendations-more]").Click();
            page.WaitForAssertion(() => page.FindComponents<RecommendationCard>().Count.ShouldBeGreaterThan(shown));
        }

        page.FindComponents<RecommendationCard>().Count.ShouldBe(ManyItemsClient.Count);
    }

    /// <summary>The render count of every card once MudBlazor's components stop rendering after their first render.</summary>
    private static Dictionary<long, int> Settled(IRenderedComponent<RecommendationsPage> page)
    {
        Dictionary<long, int> Counts() => page.FindComponents<RecommendationCard>().ToDictionary(c => c.Instance.Item.Id, c => c.RenderCount);
        var counts = Counts();
        for (var i = 0; i < 50; i++)
        {
            Thread.Sleep(20);
            var next = Counts();
            if (next.All(c => counts[c.Key] == c.Value))
            {
                return next;
            }

            counts = next;
        }

        return counts;
    }

    [Fact]
    public void A_long_series_list_renders_only_the_rows_in_view()
    {
        var page = Render<ModelsPage>(p => p.AddCascadingValue(State(User("planner", AppRoles.InventoryPlanner))));
        page.WaitForAssertion(() => page.Find("[data-testid=model-versions]").TextContent.ShouldContain("v7.2"));
        page.Find("[data-testid=model-versions] tbody tr").Click();
        page.WaitForAssertion(() => page.Find("[data-testid=model-series]").TextContent.ShouldContain("CP-1"));

        var rows = page.FindAll("[data-testid=model-series] tbody tr:not([style*=height])").Count;

        rows.ShouldBeLessThan(ManyItemsClient.SeriesCount, "Virtualize renders the rows in view and an overscan, not all 200");
        Xunit.TestContext.Current.TestOutputHelper?.WriteLine($"#585: {ManyItemsClient.SeriesCount} series, {rows} rows rendered");
    }

    private sealed class ManyItemsClient() : ForecastingClient(new HttpClient())
    {
        public const int Count = 100;
        public const int SeriesCount = 200;

        public override Task<ApiResult<RecommendationList>> ListRecommendationsAsync(RecommendationQuery query, CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult.Success(new RecommendationList(Enumerable.Range(1000, Count).Select(id => new RecommendationSummary(
                id, "Purchase", "Open", At, 1, "KLP", id, $"CP-{id}", "Seal kit", "CLAAS", 1m, 0m, 2m, 1.5m, -2m, 4m, null, null, false, null, null, false,
                id.ToString(System.Globalization.CultureInfo.InvariantCulture))).ToList(), Count)));

        public override Task<ApiResult<RecommendationExplanation>> ExplainAsync(long id, CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult.Success(new RecommendationExplanation(
                id, "Purchase", "Open", At, 41, "v7.2", "KLP", id, $"CP-{id}", "Seal kit", "CLAAS",
                [new("a", "Base demand", 1m, 22m), new("b", "Maintenance", 0m, 0m), new("c", "Lead-time buffer", 2m, 44m), new("d", "Safety stock", 1.5m, 33m)],
                4.5m, 0m, 0m, -2m, 4m, 4m, new RecommendationMethod("tsb", "Intermittent", false, 0.71m, 0.74m, "tsb_fasttree", 0.76m, "ma3", 0.81m),
                new RecommendationPolicy(2m, "supplier", 1.645m, 1, 1.3m, "computed"), [], [], [],
                new RecommendationSource("KLP", 6m, null, false, null, null, null, 45m, 280m, 235m), Version: "1")));

        public override Task<ApiResult<List<ModelVersionSummary>>> ListModelsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult.Success(new List<ModelVersionSummary> { new(7, "v7.2", "fasttree", "INTERMITTENT", "candidate", 0.74m, 0.9m, At, null, false, null, 2000, 0.16m) }));

        public override Task<ApiResult<ModelVersionDetails>> GetModelAsync(int id, CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult.Success(new ModelVersionDetails(
                new ModelVersionSummary(7, "v7.2", "fasttree", "INTERMITTENT", "candidate", 0.74m, 0.9m, At, null, false, null), "{}", new DateOnly(2024, 12, 2),
                new DateOnly(2026, 9, 27), new DateOnly(2026, 9, 28), new DateOnly(2026, 11, 29), null, null, [], null, null, null)));

        public override Task<ApiResult<List<ModelSeriesChoice>>> ListModelSeriesAsync(int id, string? search, CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult.Success(Enumerable.Range(1, SeriesCount)
                .Select(i => new ModelSeriesChoice("KLP", i, $"CP-{i}", "INTERMITTENT", "tsb", "tsb", 0.71m)).ToList()));
    }
}
