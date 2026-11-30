using Bunit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using MudBlazor;
using SmartSpare.ApiContracts;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Identity;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.ApiContracts.Procurement;
using SmartSpare.Web.Client.Features.Identity;
using SmartSpare.Web.Client.Features.MasterData;
using SmartSpare.Web.Client.Features.Procurement;
using SmartSpare.Web.Client.Http;

namespace SmartSpare.Web.Tests;

/// <summary>
/// The goods-receipt screens of PR 7r3, built for the keeper at the dock: the keeper's own hub comes first (and is chosen
/// when it is the only one), the receivable lines start at their open quantity, which is also the maximum (no
/// over-receipt, STAGE_7_PLAN 14.15 item 2), the server's SS403 and SS302 sentences are shown as they come, and a posted
/// receipt is final.
/// </summary>
public sealed class GoodsReceiptPagesTests : ClientTestContext
{
    private static readonly CatalogLookupItem Supplier = new(7, "JD-PD", "John Deere Parts Distribution", "EUR");

    private readonly FakeReceiptClient _receipts = new();
    private readonly FakeIdentityClient _identity = new()
    {
        Me = new CurrentUserResponse(true, Guid.NewGuid(), "keeper", [AppRoles.WarehouseKeeper], [], [2], []),
    };

    public GoodsReceiptPagesTests()
    {
        Services.AddScoped<ProcurementClient>(_ => _receipts);
        Services.AddScoped<CatalogClient>(_ => new FakeHubCatalog());
        Services.AddScoped<IdentityClient>(_ => _identity);
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero)));
        Services.AddLogging();
        Services.AddPermissionAuthorization();
        Services.AddTransient<IAuthorizationService, DefaultAuthorizationService>();
        UseWebAssemblyRenderer();
        Render<MudPopoverProvider>();
    }

    [Fact]
    public void A_receipt_never_asks_for_more_than_is_open_and_skips_lines_at_zero()
    {
        var oil = new ReceiptLineRow(FakeReceiptClient.Open[0]) { Quantity = 41 };
        var filter = new ReceiptLineRow(FakeReceiptClient.Open[1]) { Quantity = 0 };

        var (refused, problems) = ReceiptLines.Build(7, 2, null, [oil, filter]);

        refused.ShouldBeNull();
        problems.ShouldHaveSingleItem().Key.ShouldBe("Receipt.OverReceipt");

        oil.Quantity = 40;
        var (request, none) = ReceiptLines.Build(7, 2, " DN-88412 ", [oil, filter]);
        none.ShouldBeEmpty();
        request.ShouldNotBeNull().Lines.ShouldBe([new GoodsReceiptLineRequest(9021, 40)], "a line at zero is skipped");
        request.DeliveryNote.ShouldBe("DN-88412");

        ReceiptLines.Build(7, 2, null, [filter]).Problems.ShouldHaveSingleItem().Key.ShouldBe("Receipt.NoLines");
    }

    [Fact]
    public void The_keepers_own_hubs_come_first_in_catalogue_order_otherwise()
    {
        CatalogLookupItem[] hubs = [new(1, "VLN", "Vilnius", null), new(2, "KLP", "Klaipėda", null), new(3, "PNV", "Panevėžys", null)];

        ReceiptLines.OwnFirst(hubs, h => h.Id, [3, 2]).Select(h => h.Code).ShouldBe(["KLP", "PNV", "VLN"]);
        ReceiptLines.OwnFirst(hubs, h => h.Id, []).Select(h => h.Code).ShouldBe(["VLN", "KLP", "PNV"]);
    }

    [Fact]
    public async Task A_keeper_with_one_hub_receives_there_and_each_line_starts_at_its_open_quantity()
    {
        var page = Render<NewGoodsReceiptPage>();
        page.WaitForAssertion(() => page.Find("[data-testid=receipt-pick]"));

        await ChooseSupplierAsync(page);

        page.WaitForAssertion(() => page.FindAll("[data-testid=receipt-line]").Count.ShouldBe(2));
        _receipts.ReceivableFor.ShouldBe([(7, (short)2)], "the keeper's only hub, KLP, was chosen for them");
        page.FindAll("input[data-testid=receipt-quantity], [data-testid=receipt-quantity] input").Select(i => i.GetAttribute("value")).ShouldBe(["40", "5"]);
        page.Find("[data-testid=receipt-line]").TextContent.ShouldContain("At most 40");
    }

    [Fact]
    public async Task An_over_receipt_cannot_be_entered()
    {
        // The field's maximum is the open quantity, so the screen never sends more (STAGE_7_PLAN 14.15 item 2); the
        // rule behind it, with its sentence, is ReceiptLines (tested above), and the server refuses anyway (SS403).
        var page = Render<NewGoodsReceiptPage>();
        page.WaitForAssertion(() => page.Find("[data-testid=receipt-pick]"));
        await ChooseSupplierAsync(page);
        page.WaitForAssertion(() => page.FindAll("[data-testid=receipt-line]").Count.ShouldBe(2));

        page.Find("input[data-testid=receipt-quantity], [data-testid=receipt-quantity] input").Change("45");
        page.WaitForElement("[data-testid=receipt-post]").Click();

        page.WaitForAssertion(() => _receipts.Posted.ShouldHaveSingleItem().Lines[0].ShouldBe(new GoodsReceiptLineRequest(9021, 40)));
    }

    [Fact]
    public async Task A_receipt_is_posted_with_the_quantities_entered_and_opens_the_receipt()
    {
        var page = Render<NewGoodsReceiptPage>();
        page.WaitForAssertion(() => page.Find("[data-testid=receipt-pick]"));
        await ChooseSupplierAsync(page);
        page.WaitForAssertion(() => page.FindAll("[data-testid=receipt-skip]").Count.ShouldBe(2));

        page.FindAll("[data-testid=receipt-skip]")[1].Click();
        page.WaitForElement("[data-testid=receipt-post]").Click();

        page.WaitForAssertion(() => _receipts.Posted.ShouldHaveSingleItem().Lines.ShouldBe([new GoodsReceiptLineRequest(9021, 40)]));
        _receipts.Posted.Single().WarehouseId.ShouldBe((short)2);
        page.WaitForAssertion(() => Services.GetRequiredService<NavigationManager>().Uri.ShouldEndWith("procurement/receipts/77"));
    }

    [Fact]
    public async Task The_servers_refusal_is_shown_and_the_open_lines_are_read_again()
    {
        const string NotYourHub = "You can only receive goods at your own hub.";
        _receipts.NextPost = ApiResult.Failure<GoodsReceiptDetails>(new ProblemInfo(403, "SS302", null, NotYourHub, "t5"));
        var page = Render<NewGoodsReceiptPage>();
        page.WaitForAssertion(() => page.Find("[data-testid=receipt-pick]"));
        await ChooseSupplierAsync(page);
        page.WaitForElement("[data-testid=receipt-post]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=receipt-error]").TextContent.ShouldContain(NotYourHub));
        _receipts.ReceivableFor.Count.ShouldBe(2, "the open lines are read again after a refusal");
    }

    [Fact]
    public async Task Nothing_open_says_so()
    {
        _receipts.OpenLines = [];
        var page = Render<NewGoodsReceiptPage>();
        page.WaitForAssertion(() => page.Find("[data-testid=receipt-pick]"));

        await ChooseSupplierAsync(page);

        page.WaitForAssertion(() => page.Find("[data-testid=receipt-nothing-open]").TextContent.ShouldContain("Nothing from JD-PD is open for hub KLP"));
        page.FindAll("[data-testid=receipt-post]").ShouldBeEmpty();
    }

    [Fact]
    public void A_posted_receipt_is_final_and_its_lines_carry_labels_for_a_phone()
    {
        var page = Render<GoodsReceiptPage>(p => p.Add(x => x.Id, 77));

        page.WaitForAssertion(() => page.Find("[data-testid=receipt-number]").TextContent.ShouldBe("GR-2026-000077"));
        page.Find("[data-testid=receipt-final]").TextContent.ShouldContain("final");
        page.FindAll("[data-testid=receipt-lines] td[data-label]").Count.ShouldBe(4);
        page.FindAll("button").Where(b => b.TextContent.Contains("Cancel", StringComparison.Ordinal)).ShouldBeEmpty("a posted receipt offers no action");
    }

    [Fact]
    public void Only_a_receiver_gets_the_receive_button()
    {
        var keeper = Render<GoodsReceiptsPage>(p => p.AddCascadingValue(State(User("keeper", AppRoles.WarehouseKeeper))));
        keeper.WaitForAssertion(() => keeper.Find("[data-testid=receipts-grid]").TextContent.ShouldContain("GR-2026-000077"));
        keeper.FindAll("[data-testid=new-receipt]").ShouldHaveSingleItem();

        var sponsor = Render<GoodsReceiptsPage>(p => p.AddCascadingValue(State(User("sponsor", AppRoles.Sponsor))));
        sponsor.WaitForAssertion(() => sponsor.Find("[data-testid=receipts-grid]").TextContent.ShouldContain("GR-2026-000077"));
        sponsor.FindAll("[data-testid=new-receipt]").ShouldBeEmpty();
    }

    private static async Task ChooseSupplierAsync(IRenderedComponent<NewGoodsReceiptPage> page)
    {
        page.WaitForAssertion(() => page.FindComponent<CatalogAutocomplete>());
        await page.InvokeAsync(() => page.FindComponent<CatalogAutocomplete>().Instance.ValueChanged.InvokeAsync(Supplier));
    }
}

/// <summary>A <see cref="ProcurementClient"/> with two open lines at KLP and one posted receipt.</summary>
public sealed class FakeReceiptClient() : ProcurementClient(new HttpClient())
{
    public static readonly List<ReceivableOrderLine> Open =
    [
        new(9021, 412, "PO-2026-000412", 1042, "RE504836", "Engine oil filter", 60, 20, 40, new DateOnly(2026, 12, 3)),
        new(9022, 412, "PO-2026-000412", 1043, "AL221345", "Air filter", 5, 0, 5, new DateOnly(2026, 12, 3)),
    ];

    private static readonly GoodsReceiptSummary Summary = new(77, "GR-2026-000077", 7, "JD-PD", 2, "KLP", "DN-88412",
        new DateTimeOffset(2026, 12, 1, 8, 30, 0, TimeSpan.Zero), 1);

    public List<ReceivableOrderLine> OpenLines { get; set; } = Open;

    public List<(int SupplierId, short WarehouseId)> ReceivableFor { get; } = [];

    public List<PostGoodsReceiptRequest> Posted { get; } = [];

    public ApiResult<GoodsReceiptDetails>? NextPost { get; set; }

    public override Task<ApiResult<List<ReceivableOrderLine>>> ListReceivableLinesAsync(int supplierId, short warehouseId, CancellationToken cancellationToken = default)
    {
        ReceivableFor.Add((supplierId, warehouseId));
        return Task.FromResult(ApiResult.Success(OpenLines.ToList()));
    }

    public override Task<ApiResult<GoodsReceiptDetails>> PostGoodsReceiptAsync(PostGoodsReceiptRequest request, CancellationToken cancellationToken = default)
    {
        if (NextPost is { } next)
        {
            NextPost = null;
            return Task.FromResult(next);
        }

        Posted.Add(request);
        return Task.FromResult(ApiResult.Success(Details()));
    }

    public override Task<ApiResult<GoodsReceiptDetails>> GetGoodsReceiptAsync(long id, CancellationToken cancellationToken = default) =>
        Task.FromResult(ApiResult.Success(Details()));

    public override Task<ApiResult<PagedResponse<GoodsReceiptSummary>>> ListGoodsReceiptsAsync(
        int? supplierId, short? warehouseId, int page, int pageSize, CancellationToken cancellationToken = default) =>
        Task.FromResult(ApiResult.Success(new PagedResponse<GoodsReceiptSummary>([Summary], page, pageSize, 1)));

    private static GoodsReceiptDetails Details() =>
        new(Summary, [new GoodsReceiptLineResponse(1, 9021, "PO-2026-000412", 1042, "RE504836", 40, 46.00m)]);
}

/// <summary>A <see cref="CatalogClient"/> whose lookups answer three hubs and one supplier.</summary>
public sealed class FakeHubCatalog() : CatalogClient(new HttpClient())
{
    public override Task<ApiResult<List<CatalogLookupItem>>> LookupAsync(string route, string? search, CancellationToken cancellationToken = default) =>
        Task.FromResult(ApiResult.Success(route.EndsWith("warehouses", StringComparison.Ordinal)
            ? new List<CatalogLookupItem> { new(1, "VLN", "Vilnius", null), new(2, "KLP", "Klaipėda", null), new(3, "PNV", "Panevėžys", null) }
            : [new(7, "JD-PD", "John Deere Parts Distribution", "EUR")]));
}
