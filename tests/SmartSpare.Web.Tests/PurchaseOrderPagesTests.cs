using Bunit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using MudBlazor;
using SmartSpare.ApiContracts;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.ApiContracts.Procurement;
using SmartSpare.Web.Client.Features.MasterData;
using SmartSpare.Web.Client.Features.Procurement;
using SmartSpare.Web.Client.Http;

namespace SmartSpare.Web.Tests;

/// <summary>
/// The purchase-order screens of PR 7r1 show the server's rules and nothing else: the buttons are exactly
/// <c>allowedActions</c>, the author is told why approve is missing in the server's words, the release note and the price
/// changes come from the API, every step sends the version read, and a stale version reloads the order.
/// </summary>
public sealed class PurchaseOrderPagesTests : ClientTestContext
{
    private const string FourEyes = "Four-eyes rule: purchase order PO-2026-000412 must be approved by someone other than its author.";

    private readonly FakePurchaseOrderClient _orders = new();
    private readonly FakeOrderCatalog _catalog = new();

    public PurchaseOrderPagesTests()
    {
        Services.AddScoped<ProcurementClient>(_ => _orders);
        Services.AddScoped<CatalogClient>(_ => _catalog);
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero)));
        Services.AddLogging();
        Services.AddPermissionAuthorization();
        Services.AddTransient<IAuthorizationService, DefaultAuthorizationService>();
        UseWebAssemblyRenderer();
        Render<MudPopoverProvider>();
    }

    [Fact]
    public void The_list_shows_status_and_urgency_in_words_and_a_status_tab_filters_on_the_server()
    {
        var page = Render<PurchaseOrdersPage>(p => p.AddCascadingValue(State(User("keeper", AppRoles.WarehouseKeeper))));
        page.WaitForAssertion(() => page.Find("[data-testid=po-grid]").TextContent.ShouldContain("PO-2026-000412"));
        page.Find("[data-testid=po-grid]").TextContent.ShouldContain("Waiting for approval");
        page.FindAll("[data-testid=po-urgent]").ShouldHaveSingleItem("only the urgent order carries the chip");
        _orders.Listed.Last().Status.ShouldBeNull("the first tab is every status");

        page.FindAll(".mud-tab")[2].Click();   // All, Draft, Waiting for approval, ...

        page.WaitForAssertion(() => _orders.Listed.Last().Status.ShouldBe(PurchaseOrderStatuses.PendingApproval));
    }

    [Fact]
    public void The_author_sees_no_approve_and_the_four_eyes_sentence_of_the_server()
    {
        _orders.Order = FakePurchaseOrderClient.Pending with { AllowedActions = [PurchaseOrderActions.Cancel], ApproveBlockedBy = FourEyes };

        var page = Render<PurchaseOrderPage>(p => p.Add(x => x.Id, 412));

        page.WaitForAssertion(() => page.Find("[data-testid=po-approve-blocked]").TextContent.ShouldContain(FourEyes));
        page.FindAll("[data-testid=action-approve]").ShouldBeEmpty();
        page.FindAll("[data-testid^=action-]").Select(b => b.GetAttribute("data-testid")).ShouldBe(["action-cancel"], "exactly allowedActions");
    }

    [Fact]
    public void Another_approver_gets_approve_and_it_sends_the_version_read()
    {
        _orders.Order = FakePurchaseOrderClient.Pending with { AllowedActions = [PurchaseOrderActions.Approve, PurchaseOrderActions.ReturnToDraft, PurchaseOrderActions.Cancel] };
        var page = Render<PurchaseOrderPage>(p => p.Add(x => x.Id, 412));
        page.WaitForElement("[data-testid=action-approve]");
        page.FindAll("[data-testid=po-approve-blocked]").ShouldBeEmpty();

        page.Find("[data-testid=action-approve]").Click();
        page.WaitForElement("[data-testid=confirm]").Click();

        page.WaitForAssertion(() => _orders.Steps.ShouldHaveSingleItem().ShouldBe((PurchaseOrderActions.Approve, (string?)null, "17")));
        page.WaitForAssertion(() => page.Find("[data-testid=po-release-note]").TextContent.ShouldBe("Approved by a second person"));
    }

    [Fact]
    public void A_release_below_the_threshold_is_shown_in_the_servers_words()
    {
        _orders.Order = FakePurchaseOrderClient.Pending with
        {
            Order = FakePurchaseOrderClient.Pending.Order with
            {
                Status = PurchaseOrderStatuses.Approved,
                ApprovalRequired = false,
                ReleaseKind = ReleaseKinds.AutoBelowThreshold,
                ReleasedAt = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero),
                ReleaseNote = "Released automatically: below the EUR threshold",
            },
            AllowedActions = [PurchaseOrderActions.Export],
        };

        var page = Render<PurchaseOrderPage>(p => p.Add(x => x.Id, 412));

        page.WaitForAssertion(() => page.Find("[data-testid=po-release-note]").TextContent.ShouldBe("Released automatically: below the EUR threshold"));
        page.Find("[data-testid=po-timeline]").TextContent.ShouldContain("Released");
        page.Find("[data-testid=po-timeline]").TextContent.ShouldNotContain("Approved and released", Case.Sensitive, "a release is not an approval");
    }

    [Fact]
    public void Exporting_downloads_the_suppliers_file_and_an_exported_order_keeps_the_link()
    {
        _orders.Order = FakePurchaseOrderClient.Pending with
        {
            Order = FakePurchaseOrderClient.Pending.Order with { Status = PurchaseOrderStatuses.Approved },
            AllowedActions = [PurchaseOrderActions.Export],
            ApproveBlockedBy = null,
        };
        var navigation = Services.GetRequiredService<NavigationManager>();
        var page = Render<PurchaseOrderPage>(p => p.Add(x => x.Id, 412));
        page.WaitForElement("[data-testid=action-export]");
        page.FindAll("[data-testid=po-supplier-file]").ShouldBeEmpty("a released order has not been sent yet");

        page.Find("[data-testid=action-export]").Click();
        page.WaitForElement("[data-testid=confirm]").Click();

        page.WaitForAssertion(() => navigation.Uri.ShouldEndWith("api/v1/procurement/purchase-orders/412/export.csv", Case.Sensitive, "the export step downloads the file"));
        page.WaitForAssertion(() => page.Find("[data-testid=po-supplier-file]").GetAttribute("href")
            .ShouldBe("api/v1/procurement/purchase-orders/412/export.csv"));
        _orders.Steps.ShouldHaveSingleItem().Action.ShouldBe(PurchaseOrderActions.Export);
    }

    [Fact]
    public void A_changed_price_shows_both_prices_and_is_refreshed_only_on_request()
    {
        _orders.Order = FakePurchaseOrderClient.Draft;
        var page = Render<PurchaseOrderPage>(p => p.Add(x => x.Id, 412));
        page.WaitForAssertion(() => page.Find("[data-testid=po-price-change]").TextContent.ShouldContain("RE504836"));
        var change = page.Find("[data-testid=po-price-change]").TextContent;
        change.ShouldContain(46.00m.ToString("N2", System.Globalization.CultureInfo.CurrentCulture) + " EUR");
        change.ShouldContain(47.50m.ToString("N2", System.Globalization.CultureInfo.CurrentCulture) + " EUR");

        page.Find("[data-testid=action-refreshPrices]").Click();
        page.WaitForAssertion(() => page.Find("[data-testid=confirm-text]").TextContent.ShouldContain("recorded in the order's history"));
        _orders.Steps.ShouldBeEmpty("never refreshed silently");
        page.Find("[data-testid=confirm]").Click();

        page.WaitForAssertion(() => _orders.Steps.ShouldHaveSingleItem().Action.ShouldBe(PurchaseOrderActions.RefreshPrices));
    }

    [Fact]
    public void An_approver_without_refresh_sees_both_prices_and_that_the_order_keeps_them()
    {
        _orders.Order = FakePurchaseOrderClient.Draft with { AllowedActions = [PurchaseOrderActions.Approve] };

        var page = Render<PurchaseOrderPage>(p => p.Add(x => x.Id, 412));

        page.WaitForAssertion(() => page.Find("[data-testid=po-price-changes]").TextContent.ShouldContain("Only a draft can be re-priced"));
        page.FindAll("[data-testid=action-refreshPrices]").ShouldBeEmpty();
    }

    [Fact]
    public void Cancelling_needs_a_reason_checked_with_the_shared_validator()
    {
        _orders.Order = FakePurchaseOrderClient.Pending with { AllowedActions = [PurchaseOrderActions.Cancel] };
        var page = Render<PurchaseOrderPage>(p => p.Add(x => x.Id, 412));
        page.WaitForElement("[data-testid=action-cancel]").Click();
        page.WaitForElement("[data-testid=confirm]").Click();
        page.WaitForAssertion(() => page.Find("[data-testid=action-error]").TextContent.ShouldContain("Reason"));
        _orders.Steps.ShouldBeEmpty();

        page.Find("textarea[data-testid=po-reason], input[data-testid=po-reason], [data-testid=po-reason] input, [data-testid=po-reason] textarea").Change("Supplier cannot deliver");
        page.WaitForElement("[data-testid=confirm]").Click();

        page.WaitForAssertion(() => _orders.Steps.ShouldHaveSingleItem().ShouldBe((PurchaseOrderActions.Cancel, "Supplier cannot deliver", "17")));
    }

    [Fact]
    public void A_stale_version_reloads_the_order_and_says_so()
    {
        _orders.Order = FakePurchaseOrderClient.Pending with { AllowedActions = [PurchaseOrderActions.Approve] };
        _orders.NextStep = ApiResult.Failure<PurchaseOrderDetails>(
            new ProblemInfo(409, "Database.ConcurrencyConflict", null, "The record was changed by someone else. Reload it and try again.", "t9"));
        var page = Render<PurchaseOrderPage>(p => p.Add(x => x.Id, 412));
        page.WaitForElement("[data-testid=action-approve]").Click();
        _orders.Order = FakePurchaseOrderClient.Pending with
        {
            Order = FakePurchaseOrderClient.Pending.Order with { Status = PurchaseOrderStatuses.Cancelled, Version = "18" },
            AllowedActions = [],
        };

        page.WaitForElement("[data-testid=confirm]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=po-reloaded]").TextContent.ShouldContain("reloaded"));
        page.Find("[data-testid=po-status]").TextContent.ShouldContain("Cancelled");
        page.FindAll("[data-testid=action-approve]").ShouldBeEmpty("the reloaded order offers what the server allows now");
        _orders.Reads.ShouldBe(2);
    }

    [Fact]
    public void Lines_carry_their_labels_for_the_phone_card_layout_and_the_history_is_the_orders()
    {
        _orders.Order = FakePurchaseOrderClient.Pending;

        var page = Render<PurchaseOrderPage>(p => p.Add(x => x.Id, 412));

        page.WaitForAssertion(() => page.FindAll("[data-testid=po-lines] td[data-label]").Count.ShouldBe(6));
        page.WaitForAssertion(() => page.Find("[data-testid=history-panel]").TextContent.ShouldContain("Supplier confirmed a lower price next week"));
        _catalog.HistoryRoutes.ShouldAllBe(r => r == "api/v1/procurement/purchase-orders/412");
        page.FindAll("[data-testid=history-panel] .panel-heading").ShouldBeEmpty("nobody opened the history, so it takes no focus");
        page.FindAll("[data-testid=history-change]")[1].TextContent.ShouldContain("Submitted: 1\u00A0Dec\u00A02026, ");
    }
}

/// <summary>A <see cref="ProcurementClient"/> with one order to read and the steps it was asked for.</summary>
public sealed class FakePurchaseOrderClient() : ProcurementClient(new HttpClient())
{
    private static readonly PurchaseOrderSummary Summary = new(
        412, "PO-2026-000412", 7, "JD-PD", "John Deere Parts Distribution", 1, "VLN", PurchaseOrderStatuses.PendingApproval, false, "EUR", 6440.00m,
        null, new DateTimeOffset(2026, 11, 30, 9, 12, 0, TimeSpan.Zero), new DateTimeOffset(2026, 11, 30, 9, 20, 0, TimeSpan.Zero),
        true, null, null, null, "17");

    public static readonly PurchaseOrderDetails Pending = new(
        Summary, null, [new PurchaseOrderLineResponse(9021, 1042, "JD", "RE504836", "Engine oil filter", 140, 46.00m, 6440.00m, 0)], [], []);

    public static readonly PurchaseOrderDetails Draft = Pending with
    {
        Order = Summary with { Status = PurchaseOrderStatuses.Draft, SubmittedAt = null, ApprovalRequired = null },
        AllowedActions = [PurchaseOrderActions.EditLines, PurchaseOrderActions.RefreshPrices, PurchaseOrderActions.Submit, PurchaseOrderActions.Cancel],
        PriceChanges = [new PurchaseOrderPriceChange(1042, "RE504836", 46.00m, 47.50m)],
    };

    public PurchaseOrderDetails Order { get; set; } = Pending;

    public ApiResult<PurchaseOrderDetails>? NextStep { get; set; }

    public int Reads { get; private set; }

    public List<(string? Status, int? SupplierId, short? WarehouseId)> Listed { get; } = [];

    public List<(string Action, string? Reason, string Version)> Steps { get; } = [];

    public override Task<ApiResult<PagedResponse<PurchaseOrderSummary>>> ListPurchaseOrdersAsync(
        string? status, int? supplierId, short? warehouseId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        Listed.Add((status, supplierId, warehouseId));
        List<PurchaseOrderSummary> items =
        [
            Summary,
            Summary with { Id = 413, Number = "PO-2026-000413", Status = PurchaseOrderStatuses.Draft, IsUrgent = true, ApprovalRequired = null },
        ];
        return Task.FromResult(ApiResult.Success(new PagedResponse<PurchaseOrderSummary>(items, page, pageSize, items.Count)));
    }

    /// <summary>What the server's orderable-parts list answers for the supplier (PR 7r2).</summary>
    public static readonly List<OrderablePart> Orderable =
    [
        new(1042, "JD", "RE504836", "Engine oil filter", "JD-OF-836", 20, 20, 46.00m, "EUR", 14, true),
        new(1043, "JD", "AL221345", "Air filter", null, 1, 1, 31.20m, "EUR", 21, false),
    ];

    public List<CreatePurchaseOrderRequest> Created { get; } = [];

    public List<(long Id, ReplacePurchaseOrderLinesRequest Request)> Replaced { get; } = [];

    public List<int> OfferedFor { get; } = [];

    public ApiResult<PurchaseOrderDetails>? NextWrite { get; set; }

    public List<ApprovalThresholdDto> Thresholds { get; } = [new("EUR", 5000.00m, "41")];

    public List<(string Currency, decimal Amount, string? Version)> ThresholdsSet { get; } = [];

    public List<(string Currency, string Version)> ThresholdsRemoved { get; } = [];

    public override Task<ApiResult<List<OrderablePart>>> ListOrderablePartsAsync(int supplierId, CancellationToken cancellationToken = default)
    {
        OfferedFor.Add(supplierId);
        return Task.FromResult(ApiResult.Success(Orderable.ToList()));
    }

    public override Task<ApiResult<PurchaseOrderDetails>> CreatePurchaseOrderAsync(CreatePurchaseOrderRequest request, CancellationToken cancellationToken = default)
    {
        Created.Add(request);
        return Task.FromResult(TakeNextWrite() ?? ApiResult.Success(Draft with { Order = Draft.Order with { Id = 500, Number = "PO-2026-000500" } }));
    }

    public override Task<ApiResult<PurchaseOrderDetails>> ReplacePurchaseOrderLinesAsync(
        long id, ReplacePurchaseOrderLinesRequest request, CancellationToken cancellationToken = default)
    {
        Replaced.Add((id, request));
        return Task.FromResult(TakeNextWrite() ?? ApiResult.Success(Order with
        {
            Lines = [.. request.Lines.Select((l, i) => new PurchaseOrderLineResponse(9100 + i, l.PartId, "JD", "P" + l.PartId, "Part", l.Quantity, 1m, l.Quantity, 0))],
        }));
    }

    public override Task<ApiResult<List<ApprovalThresholdDto>>> ListApprovalThresholdsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(ApiResult.Success(Thresholds.ToList()));

    public override Task<ApiResult<ApprovalThresholdDto>> SetApprovalThresholdAsync(
        string currency, ApprovalThresholdWrite request, string? version, CancellationToken cancellationToken = default)
    {
        ThresholdsSet.Add((currency, request.Amount, version));
        return Task.FromResult(ApiResult.Success(new ApprovalThresholdDto(currency, request.Amount, "42")));
    }

    public override Task<ApiResult<NoContent>> RemoveApprovalThresholdAsync(string currency, string version, CancellationToken cancellationToken = default)
    {
        ThresholdsRemoved.Add((currency, version));
        return Task.FromResult(ApiResult.Success(default(NoContent)));
    }

    private ApiResult<PurchaseOrderDetails>? TakeNextWrite()
    {
        var next = NextWrite;
        NextWrite = null;
        return next;
    }

    public override Task<ApiResult<PurchaseOrderDetails>> GetPurchaseOrderAsync(long id, CancellationToken cancellationToken = default)
    {
        Reads++;
        return Task.FromResult(ApiResult.Success(Order));
    }

    public override Task<ApiResult<PurchaseOrderDetails>> PurchaseOrderStepAsync(
        long id, string action, string? reason, string version, CancellationToken cancellationToken = default)
    {
        if (NextStep is { } next)
        {
            NextStep = null;
            return Task.FromResult(next);
        }

        Steps.Add((action, reason, version));
        var after = Order with
        {
            Order = Order.Order with
            {
                Status = action == PurchaseOrderActions.Export ? PurchaseOrderStatuses.Exported : PurchaseOrderStatuses.Approved,
                ReleaseNote = "Approved by a second person",
                Version = "18",
            },
            AllowedActions = [],
            ApproveBlockedBy = null,
            PriceChanges = [],
        };
        return Task.FromResult(ApiResult.Success(after));
    }
}

/// <summary>A <see cref="CatalogClient"/> answering the order's history and the filter lookups.</summary>
public sealed class FakeOrderCatalog() : CatalogClient(new HttpClient())
{
    public List<string> HistoryRoutes { get; } = [];

    public override Task<ApiResult<PagedResponse<RecordHistoryEntry>>> HistoryAsync(string route, long id, int page, CancellationToken cancellationToken = default)
    {
        HistoryRoutes.Add($"{route}/{id}");
        return Task.FromResult(ApiResult.Success(new PagedResponse<RecordHistoryEntry>(
            [new RecordHistoryEntry(new DateTimeOffset(2026, 12, 1, 10, 5, 0, TimeSpan.Zero), "changed", "Rasa K.",
                [new RecordChange("Status", "pending_approval", "draft"), new RecordChange("Submitted", null, "2026-12-01T10:05:00.123766+00:00")], "Supplier confirmed a lower price next week")],
            page, CatalogLimits.DefaultHistoryPageSize, 1)));
    }

    public override Task<ApiResult<List<CatalogLookupItem>>> LookupAsync(string route, string? search, CancellationToken cancellationToken = default) =>
        Task.FromResult(ApiResult.Success(new List<CatalogLookupItem> { new(7, "JD-PD", "John Deere Parts Distribution", null) }));
}
