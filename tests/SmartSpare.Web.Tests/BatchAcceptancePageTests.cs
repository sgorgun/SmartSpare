using System.Net;
using Bunit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.Web.Client.Features.Forecasting;
using SmartSpare.Web.Client.Features.MasterData;
using SmartSpare.Web.Client.Http;

namespace SmartSpare.Web.Tests;

/// <summary>
/// Accepting purchases in batches on the recommendations page (#657): the filters and the total, which cards can be chosen
/// and why the others cannot, the confirmation, requests of at most 100 with exactly the confirmed versions, and the result.
/// </summary>
public sealed class BatchAcceptancePageTests : ClientTestContext
{
    private static readonly DateTimeOffset At = new(2026, 12, 25, 5, 0, 0, TimeSpan.Zero);

    private readonly BatchClient _forecasting = new();
    private readonly IRenderedComponent<MudDialogProvider> _dialogs;

    public BatchAcceptancePageTests()
    {
        Services.AddScoped<ForecastingClient>(_ => _forecasting);
        Services.AddScoped<CatalogClient>(_ => new FakeCatalogClient());
        Services.AddLogging();
        Services.AddPermissionAuthorization();
        Services.AddTransient<IAuthorizationService, DefaultAuthorizationService>();
        UseWebAssemblyRenderer();
        Render<MudPopoverProvider>();
        _dialogs = Render<MudDialogProvider>();
    }

    [Fact]
    public void The_page_says_how_many_match_and_filters_by_supplier_and_brand()
    {
        var page = Planner();

        page.Find("[data-testid=recommendations-total]").TextContent.ShouldContain("5 shown of 730 that match");

        var pickers = page.FindComponents<CatalogAutocomplete>();
        pickers.Select(p => p.Instance.Route).ShouldBe(["api/v1/procurement/suppliers", "api/v1/inventory/brands"]);
        page.InvokeAsync(() => pickers[0].Instance.ValueChanged.InvokeAsync(new CatalogLookupItem(7, "SUP-7", "Supplier seven", null)));
        page.WaitForAssertion(() => _forecasting.Queries[^1].SupplierId.ShouldBe(7));
        page.InvokeAsync(() => page.FindComponents<CatalogAutocomplete>()[1].Instance.ValueChanged.InvokeAsync(new CatalogLookupItem(3, "CLAAS", "CLAAS", null)));
        page.WaitForAssertion(() => _forecasting.Queries[^1].ShouldBe(new RecommendationQuery("open", null, 3, 7)));
    }

    [Fact]
    public void Only_an_open_purchase_that_can_be_accepted_is_selectable_and_the_others_say_why()
    {
        var page = Planner();

        Box(page, 601).HasAttribute("disabled").ShouldBeFalse();
        Box(page, 603).HasAttribute("disabled").ShouldBeTrue();
        page.Find("[data-testid=not-in-batch-603]").TextContent.ShouldContain("no known price in EUR");
        page.Find("[data-testid=not-in-batch-605]").TextContent.ShouldContain("no primary supplier");
        page.FindAll("[data-testid=select-604]").ShouldBeEmpty("a transfer has no box");
        page.Find("[data-testid=recommendation-601]").TextContent.ShouldContain("Select CP-601 for KLP");
    }

    [Fact]
    public void Someone_who_may_not_decide_sees_no_batch_controls()
    {
        var page = Open(AppRoles.Sponsor);

        page.FindAll("[data-testid^=batch-]").ShouldBeEmpty();
        page.FindAll("[data-testid^=select-]").ShouldBeEmpty();
    }

    [Fact]
    public void All_shown_are_confirmed_with_their_cost_and_what_is_left_out_and_the_result_names_the_refused()
    {
        _forecasting.Refuse[602] = "The record was changed by someone else. Reload it and try again.";
        var page = Planner();

        page.Find("[data-testid=batch-select-shown]").Click();
        page.WaitForElement("[data-testid=batch-accept-selected]").Click();

        var lines = _dialogs.WaitForElement("[data-testid=batch-lines]");
        lines.TextContent.ShouldContain("Purchases: 2");
        _dialogs.Find("[data-testid=batch-suppliers]").TextContent.ShouldContain("Suppliers: 2");
        _dialogs.Find("[data-testid=batch-total]").TextContent.ShouldContain("EUR 1,240.50");
        var leftOut = _dialogs.Find("[data-testid=batch-left-out]").TextContent;
        leftOut.ShouldContain("no known price in EUR: 1 (CP-603)");
        leftOut.ShouldContain("a transfer, decided on its own: 1 (CP-604)");
        _forecasting.Sent.ShouldBeEmpty("nothing is sent before the confirmation");

        _dialogs.Find("[data-testid=batch-confirm]").Click();

        var result = _dialogs.WaitForElement("[data-testid=batch-result]").TextContent;
        result.ShouldContain("1 of 2 purchases accepted.");
        result.ShouldContain("await fulfilment");
        result.ShouldNotContain("ordered", Case.Insensitive, "an accepted purchase is not an order yet");
        _dialogs.Find("[data-testid=batch-refused]").TextContent.ShouldContain("CP-602 · PNV: The record was changed by someone else.");
        _forecasting.Sent.ShouldHaveSingleItem().ShouldBe([new AcceptBatchItem(601, "v601"), new AcceptBatchItem(602, "v602")]);

        var loads = _forecasting.Queries.Count;
        _dialogs.Find("[data-testid=batch-close]").Click();
        page.WaitForAssertion(() => _forecasting.Queries.Count.ShouldBe(loads + 1, "the list is read again"));
        page.WaitForAssertion(() => page.FindAll("[data-testid=batch-accept-selected]").ShouldBeEmpty("nothing stays selected"));
    }

    [Fact]
    public void One_chosen_card_is_confirmed_alone_and_cancelling_sends_nothing()
    {
        var page = Planner();
        Box(page, 601).Change(true);
        page.WaitForElement("[data-testid=batch-accept-selected]").Click();

        _dialogs.WaitForElement("[data-testid=batch-lines]").TextContent.ShouldContain("Purchases: 1");
        _dialogs.FindAll("[data-testid=batch-left-out]").ShouldBeEmpty("the planner chose the card; nothing was passed over");
        var loads = _forecasting.Queries.Count;
        _dialogs.Find("[data-testid=batch-cancel]").Click();

        _dialogs.WaitForAssertion(() => _dialogs.FindAll("[data-testid=batch-dialog]").ShouldBeEmpty());
        _forecasting.Sent.ShouldBeEmpty();
        _forecasting.Queries.Count.ShouldBe(loads);
        page.Find("[data-testid=batch-accept-selected]").TextContent.ShouldContain("(1)", customMessage: "the selection stays");
    }

    [Fact]
    public async Task The_late_end_of_a_closed_dialog_does_not_close_the_next_one()
    {
        var page = Planner();
        await page.Find("[data-testid=batch-select-shown]").ClickAsync(new());
        page.WaitForElement("[data-testid=batch-accept-selected]").Click();
        _dialogs.WaitForElement("[data-testid=batch-confirm]");
        var closedLate = page.FindComponent<BatchAcceptDialog>().Instance.OnClosed;
        _dialogs.Find("[data-testid=batch-cancel]").Click();
        _dialogs.WaitForAssertion(() => _dialogs.FindAll("[data-testid=batch-dialog]").ShouldBeEmpty());

        page.WaitForElement("[data-testid=batch-accept-selected]").Click();
        _dialogs.WaitForElement("[data-testid=batch-confirm]");
        await page.InvokeAsync(() => closedLate.InvokeAsync(false));

        page.FindComponent<BatchAcceptDialog>().Instance.Plan.ShouldNotBeNull("the next dialog stays open");
        _dialogs.FindAll("[data-testid=batch-confirm]").Count.ShouldBe(1);
    }

    [Fact]
    public void Everything_matching_goes_out_in_requests_of_a_hundred_with_the_confirmed_versions()
    {
        _forecasting.Preview = Preview(250);
        var page = Planner();

        page.Find("[data-testid=batch-accept-matching]").Click();
        _dialogs.WaitForElement("[data-testid=batch-lines]").TextContent.ShouldContain("Purchases: 250");
        _dialogs.Find("[data-testid=batch-confirm]").Click();

        _dialogs.WaitForElement("[data-testid=batch-result]").TextContent.ShouldContain("250 of 250 purchases accepted.");
        _forecasting.Sent.Select(s => s.Count).ShouldBe([100, 100, 50]);
        _forecasting.Sent.SelectMany(s => s).ShouldBe(_forecasting.Preview.Items.Select(i => new AcceptBatchItem(i.Id, i.Version)));
    }

    [Fact]
    public void A_failed_request_stops_the_rest_and_says_what_is_unknown_and_what_was_not_sent()
    {
        _forecasting.Preview = Preview(250);
        _forecasting.FailFrom = 2;
        var page = Planner();

        page.Find("[data-testid=batch-accept-matching]").Click();
        _dialogs.WaitForElement("[data-testid=batch-confirm]").Click();

        _dialogs.WaitForElement("[data-testid=batch-result]").TextContent.ShouldContain("100 of 250 purchases accepted.");
        var failed = _dialogs.Find("[data-testid=batch-failed]").TextContent;
        failed.ShouldContain("the result of 100 purchases is unknown");
        failed.ShouldContain("Not sent: 50.");
        _forecasting.Sent.Count.ShouldBe(2);
    }

    [Fact]
    public void Too_many_matches_ask_for_a_narrower_filter()
    {
        _forecasting.PreviewProblem = new ProblemInfo(400, Code: "Forecasting.BatchTooLarge", Title: null, Detail: "More than 2000 open recommendations match; narrow the filter.", TraceId: null);
        var page = Planner();

        page.Find("[data-testid=batch-accept-matching]").Click();

        page.WaitForElement("[data-testid=recommendations-error]").TextContent.ShouldContain("narrow the filter");
        _dialogs.FindAll("[data-testid=batch-dialog]").ShouldBeEmpty();
    }

    [Fact]
    public void With_nothing_to_accept_the_confirmation_cannot_be_sent()
    {
        _forecasting.Preview = new AcceptBatchPreview(0, 0, 0, [], [new(603, "CP-603", "KLP", BatchRefusals.NoEurPrice)]);
        var page = Planner();

        page.Find("[data-testid=batch-accept-matching]").Click();

        _dialogs.WaitForElement("[data-testid=batch-confirm]").HasAttribute("disabled").ShouldBeTrue();
    }

    [Fact]
    public async Task The_client_sends_the_filters_and_reads_the_total_from_the_header()
    {
        var requests = new List<string>();
        using var http = new HttpClient(new Answers(request =>
        {
            requests.Add(request.RequestUri!.PathAndQuery);
            var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[]", System.Text.Encoding.UTF8, "application/json") };
            response.Headers.Add("X-Total-Count", "731");
            return response;
        }))
        { BaseAddress = new Uri("https://localhost") };
        var client = new ForecastingClient(http);

        var list = await client.ListRecommendationsAsync(new RecommendationQuery("open", "purchase", 3, 7, " PNV ", "seal & o-ring"), Xunit.TestContext.Current.CancellationToken);

        list.Value!.Total.ShouldBe(731);
        requests.ShouldHaveSingleItem()
            .ShouldBe("/api/v1/forecasting/recommendations?take=200&status=open&kind=purchase&brandId=3&supplierId=7&hub=PNV&search=seal%20%26%20o-ring");
    }

    /// <summary>#662: the filter applies while typing, and until its cards are shown nothing on the old cards can be accepted.</summary>
    [Fact]
    public async Task While_a_new_filter_is_typed_and_loads_the_old_cards_stay_and_nothing_can_be_accepted()
    {
        var page = Planner();
        Box(page, 601).Change(true);
        Box(page, 602).Change(true);
        page.WaitForAssertion(() => page.Find("[data-testid=batch-accept-selected]").TextContent.ShouldContain("(2)"));
        AcceptButtons(page).ShouldAllBe(b => !b.HasAttribute("disabled"));

        var answer = new TaskCompletionSource();
        _forecasting.Answer = answer.Task;
        Field(page, "recommendation-hub").Input("PNV");

        page.WaitForAssertion(() => AcceptButtons(page).ShouldAllBe(b => b.HasAttribute("disabled"), "from the first keystroke on"));
        page.WaitForAssertion(() => _forecasting.Queries[^1].Hub.ShouldBe("PNV", "the field was not left"));
        page.FindAll("[data-testid^=recommendation-60]").Count.ShouldBe(5, "the old cards stay in place while the new ones load");
        page.Find("[data-testid=recommendations-total]").TextContent.ShouldContain("5 shown of 730", customMessage: "the count belongs to the visible cards");
        await page.Find("[data-testid=accept-601]").ClickAsync(new());
        await page.Find("[data-testid=batch-accept-matching]").ClickAsync(new());
        _forecasting.Accepted.ShouldBeEmpty();
        _forecasting.Previewed.ShouldBeEmpty();

        answer.SetResult();

        page.WaitForAssertion(() => page.FindAll("[data-testid^=recommendation-60]").Count.ShouldBe(2));
        page.WaitForAssertion(() => AcceptButtons(page).ShouldAllBe(b => !b.HasAttribute("disabled")));
        page.Find("[data-testid=batch-accept-selected]").TextContent.ShouldContain("(1)", customMessage: "601 is no longer shown, 602 is");
        await page.Find("[data-testid=batch-accept-matching]").ClickAsync(new());
        page.WaitForAssertion(() => _forecasting.Previewed.ShouldHaveSingleItem().Hub.ShouldBe("PNV", "the filter of the visible cards"));
        await page.Find("[data-testid=accept-602]").ClickAsync(new());
        page.WaitForAssertion(() => _forecasting.Accepted.ShouldBe([602L]));
    }

    [Fact]
    public void An_answer_of_an_earlier_filter_that_comes_late_is_ignored()
    {
        var page = Planner();
        var late = new TaskCompletionSource();
        _forecasting.Answer = late.Task;
        Field(page, "recommendation-hub").Input("KLP");
        page.WaitForAssertion(() => _forecasting.Queries[^1].Hub.ShouldBe("KLP"));

        _forecasting.Answer = Task.CompletedTask;
        Field(page, "recommendation-hub").Input("PNV");
        page.WaitForAssertion(() => page.FindAll("[data-testid^=recommendation-60]").Count.ShouldBe(2));
        late.SetResult();

        page.WaitForAssertion(() => page.Find("[data-testid=accept-602]").HasAttribute("disabled").ShouldBeFalse());
        page.FindAll("[data-testid^=recommendation-60]").Count.ShouldBe(2, "the cards of PNV, not of KLP");
    }

    private static AngleSharp.Dom.IElement Field(IRenderedComponent<RecommendationsPage> page, string id) =>
        page.Find($"input[data-testid={id}], [data-testid={id}] input");

    private static IReadOnlyList<AngleSharp.Dom.IElement> AcceptButtons(IRenderedComponent<RecommendationsPage> page) =>
        page.FindAll("[data-testid=accept-601], [data-testid=accept-602], [data-testid=batch-accept-selected], [data-testid=batch-accept-matching]");

    private IRenderedComponent<RecommendationsPage> Planner() => Open(AppRoles.InventoryPlanner);

    private IRenderedComponent<RecommendationsPage> Open(string role)
    {
        var page = Render<RecommendationsPage>(p => p.AddCascadingValue(State(User("someone", role))));
        page.WaitForAssertion(() => page.FindAll("[data-testid^=recommendation-60]").Count.ShouldBe(5));
        return page;
    }

    private static AngleSharp.Dom.IElement Box(IRenderedComponent<RecommendationsPage> page, long id) =>
        page.Find($"input[data-testid=select-{id}], [data-testid=select-{id}] input");

    private static AcceptBatchPreview Preview(int count) => new(
        count, 1, count * 10m, [.. Enumerable.Range(1000, count).Select(i => new BatchPurchase(i, $"v{i}", $"CP-{i}", "KLP"))], []);

    private sealed class Answers(Func<HttpRequestMessage, HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(answer(request));
    }

    private sealed class BatchClient() : ForecastingClient(new HttpClient())
    {
        private static readonly RecommendationSummary[] Items =
        [
            Item(601, "Purchase", "KLP", 7, 1000m, null), Item(602, "Purchase", "PNV", 8, 240.50m, null), Item(603, "Purchase", "KLP", 7, null, BatchRefusals.NoEurPrice),
            Item(604, "Transfer", "PNV", null, 45m, BatchRefusals.Transfer), Item(605, "Purchase", "KLP", null, null, BatchRefusals.NoSupplier),
        ];

        public List<RecommendationQuery> Queries { get; } = [];

        public List<IReadOnlyList<AcceptBatchItem>> Sent { get; } = [];

        public Dictionary<long, string> Refuse { get; } = [];

        public AcceptBatchPreview? Preview { get; set; }

        public ProblemInfo? PreviewProblem { get; set; }

        /// <summary>The first request that fails, counted from 1.</summary>
        public int FailFrom { get; set; } = int.MaxValue;

        /// <summary>When the next lists are answered.</summary>
        public Task Answer { get; set; } = Task.CompletedTask;

        public List<RecommendationQuery> Previewed { get; } = [];

        public List<long> Accepted { get; } = [];

        public override async Task<ApiResult<RecommendationList>> ListRecommendationsAsync(RecommendationQuery query, CancellationToken cancellationToken = default)
        {
            Queries.Add(query);
            await Answer;
            var found = Items.Where(i => query.Hub is null || i.Hub == query.Hub).ToList();
            return ApiResult.Success(new RecommendationList(found, query.Hub is null ? 730 : found.Count));
        }

        public override Task<ApiResult<AcceptBatchPreview>> PreviewBatchAsync(RecommendationQuery query, CancellationToken cancellationToken = default)
        {
            Previewed.Add(query);
            return Task.FromResult(PreviewProblem is { } problem ? ApiResult.Failure<AcceptBatchPreview>(problem)
                : ApiResult.Success(Preview ?? new AcceptBatchPreview(0, 0, 0, [], [])));
        }

        public override Task<ApiResult<RecommendationExplanation>> AcceptAsync(long id, string version, CancellationToken cancellationToken = default)
        {
            Accepted.Add(id);
            return Task.FromResult(ApiResult.Failure<RecommendationExplanation>(new ProblemInfo(409, null, null, "Changed meanwhile.", null)));
        }

        public override Task<ApiResult<AcceptBatchResult>> AcceptBatchAsync(IReadOnlyList<AcceptBatchItem> items, CancellationToken cancellationToken = default)
        {
            Sent.Add(items);
            if (Sent.Count >= FailFrom)
            {
                throw new HttpRequestException("The connection was lost.");
            }

            var results = items.Select(i => Refuse.TryGetValue(i.Id, out var why)
                ? new AcceptBatchItemResult(i.Id, false, "Database.ConcurrencyConflict", why)
                : new AcceptBatchItemResult(i.Id, true, null, null)).ToList();
            var accepted = results.Count(r => r.Accepted);
            return Task.FromResult(ApiResult.Success(new AcceptBatchResult(accepted, results.Count - accepted, results)));
        }

        private static RecommendationSummary Item(long id, string kind, string hub, int? supplier, decimal? cost, string? refusal) => new(
            id, kind, "Open", At, 1, hub, id, $"CP-{id}", "Seal kit", "CLAAS", 1m, 0m, 2m, 1.5m, -2m, 4m, kind == "Transfer" ? "KLP" : null, supplier,
            refusal == BatchRefusals.NoSupplier, cost, null, false, $"v{id}", refusal);
    }
}
