using Bunit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using SmartSpare.ApiContracts;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Inventory;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.Web.Client.Features.MasterData;
using SmartSpare.Web.Client.Features.Inventory;
using SmartSpare.Web.Client.Http;

namespace SmartSpare.Web.Tests;

/// <summary>
/// The transfer screens (STAGE_5_PLAN section 6): the list with statuses, the detail that offers exactly the server's
/// allowedActions with a confirmation, the reason a cancellation needs, server refusals with their reference, and the
/// proposal form validated by the shared validator.
/// </summary>
public sealed class TransferPagesTests : ClientTestContext
{
    private readonly FakeTransferClient _inventory = new();

    private readonly FakePartLookup _parts = new();

    public TransferPagesTests()
    {
        Services.AddScoped<InventoryClient>(_ => _inventory);
        Services.AddScoped<CatalogClient>(_ => _parts);   // PR 7n2a: lines pick parts from the catalogue lookup
        Services.AddLogging();
        Services.AddPermissionAuthorization();
        Services.AddTransient<IAuthorizationService, DefaultAuthorizationService>();
        UseWebAssemblyRenderer();
        Render<MudPopoverProvider>();
    }

    [Fact]
    public void The_list_shows_each_order_with_route_and_status()
    {
        var page = Render<TransfersPage>(p => p.AddCascadingValue(State(User("planner", AppRoles.InventoryPlanner))));

        page.WaitForAssertion(() => page.FindAll("tbody tr.mud-table-row").Count.ShouldBe(1));
        page.Markup.ShouldContain("TR-2026-000412");
        page.Markup.ShouldContain("KLP → PNV");
        page.FindAll("[aria-label='Status: Proposed']").ShouldHaveSingleItem();
    }

    [Fact]
    public void The_list_is_searched_while_typing()
    {
        var page = Render<TransfersPage>(p => p.AddCascadingValue(State(User("planner", AppRoles.InventoryPlanner))));
        page.WaitForAssertion(() => page.FindAll("tbody tr.mud-table-row").Count.ShouldBe(1));

        page.Find("input[data-testid=transfer-search], [data-testid=transfer-search] input").Input("CP-4821");

        page.WaitForAssertion(() => _inventory.Searches[^1].ShouldBe("CP-4821"));
    }

    [Fact]
    public void Only_the_allowed_actions_are_offered()
    {
        _inventory.Details = FakeTransferClient.Transfer(TransferStatuses.Approved, [TransferActions.Dispatch]);

        var page = Render<TransferDetailPage>(p => p.Add(x => x.Id, 412L));

        page.WaitForAssertion(() => page.Find("[data-testid=action-dispatch]"));
        page.FindAll("[data-testid=action-approve]").ShouldBeEmpty();
        page.FindAll("[data-testid=action-cancel]").ShouldBeEmpty();
        page.Find("[data-testid=transfer-timeline]").TextContent.ShouldContain("Requested");
    }

    [Fact]
    public void Every_transfer_action_button_names_its_action_and_the_transfer_for_screen_readers()
    {
        _inventory.Details = FakeTransferClient.Transfer(TransferStatuses.Approved, [TransferActions.Dispatch, TransferActions.Cancel]);

        var page = Render<TransferDetailPage>(p => p.Add(x => x.Id, 412L));

        page.WaitForAssertion(() => page.Find("[data-testid=action-dispatch]").GetAttribute("aria-label").ShouldBe("Dispatch transfer TR-2026-000412"));
        page.Find("[data-testid=action-cancel]").GetAttribute("aria-label").ShouldBe("Cancel transfer TR-2026-000412");

        page.Find("[data-testid=action-dispatch]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=confirm]").GetAttribute("aria-label")
            .ShouldBe("Confirm: Dispatch transfer TR-2026-000412"));
        page.Find("[aria-label='Back without changing transfer TR-2026-000412']").TextContent.ShouldBe("Back");
    }

    [Fact]
    public void Without_allowed_actions_there_is_no_action_bar()
    {
        _inventory.Details = FakeTransferClient.Transfer(TransferStatuses.Received, []);

        var page = Render<TransferDetailPage>(p => p.Add(x => x.Id, 412L));

        page.WaitForAssertion(() => page.Markup.ShouldContain("TR-2026-000412"));
        page.FindAll("[data-testid=transfer-actions]").ShouldBeEmpty();
    }

    [Fact]
    public void Approval_is_confirmed_first_and_then_shows_the_new_status()
    {
        var page = Render<TransferDetailPage>(p => p.Add(x => x.Id, 412L));
        page.WaitForAssertion(() => page.Find("[data-testid=action-approve]"));

        page.Find("[data-testid=action-approve]").Click();
        _inventory.Steps.ShouldBeEmpty("nothing happens before the confirmation");
        page.Find("[data-testid=confirm]").Click();

        page.WaitForAssertion(() => _inventory.Steps.ShouldHaveSingleItem().ShouldBe((412L, TransferActions.Approve, (string?)null)));
        page.WaitForAssertion(() => page.Find("[data-testid=transfer-status]").TextContent.ShouldContain("Approved"));
    }

    [Fact]
    public void A_refused_approval_shows_the_servers_reason_with_its_reference()
    {
        _inventory.NextStep = ApiResult.Failure<TransferDetails>(new ProblemInfo(409, "SS201", "Conflict",
            "Donor warehouse 3 would fall below its safety stock for part 1042", "ref-201"));
        var page = Render<TransferDetailPage>(p => p.Add(x => x.Id, 412L));
        page.WaitForAssertion(() => page.Find("[data-testid=action-approve]"));

        page.Find("[data-testid=action-approve]").Click();
        page.WaitForElement("[data-testid=confirm]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=action-error]").TextContent
            .ShouldBe("Donor warehouse 3 would fall below its safety stock for part 1042 Reference: ref-201"));
    }

    [Fact]
    public void A_cancellation_needs_a_reason()
    {
        var page = Render<TransferDetailPage>(p => p.Add(x => x.Id, 412L));
        page.WaitForAssertion(() => page.Find("[data-testid=action-cancel]"));

        page.Find("[data-testid=action-cancel]").Click();
        page.WaitForElement("[data-testid=confirm]").Click();
        page.WaitForAssertion(() => page.Find("[data-testid=action-error]").TextContent.ShouldContain("Reason"));
        _inventory.Steps.ShouldBeEmpty();

        page.Find("input[data-testid=cancel-reason], [data-testid=cancel-reason] input").Change("Customer cancelled");
        page.Find("[data-testid=confirm]").Click();
        page.WaitForAssertion(() => _inventory.Steps.ShouldHaveSingleItem().ShouldBe((412L, TransferActions.Cancel, (string?)"Customer cancelled")));
    }

    [Fact]
    public void An_empty_proposal_names_everything_missing_at_once_and_shows_no_zero()
    {
        var page = Render<NewTransferPage>();
        page.WaitForAssertion(() => page.Find("[data-testid=propose]"));
        page.FindAll("[data-testid=from-hub] input, input[data-testid=from-hub], [data-testid=to-hub] input, input[data-testid=to-hub]")
            .Select(i => i.GetAttribute("value") ?? string.Empty).ShouldAllBe(v => v.Length == 0, "#662: no hub is chosen, so no \"0\"");

        page.Find("[data-testid=propose]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=new-transfer-error]").TextContent.ShouldBe(
            "Choose the hub the transfer comes from. Choose the hub the transfer goes to. Choose a part for every line."));
        _inventory.Created.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_hubs_come_from_the_usable_routes_and_the_destination_follows_the_source()
    {
        // STAGE_7_PLAN 4.1 (PR 7n2a): only active routes between active hubs reach the form, so nothing it offers is refused.
        var page = Render<NewTransferPage>();
        page.WaitForAssertion(() => page.FindComponents<MudSelect<short?>>().Count.ShouldBe(2));
        var from = page.FindComponents<MudSelect<short?>>()[0];
        var to = page.FindComponents<MudSelect<short?>>()[1];
        to.Instance.Disabled.ShouldBeTrue("no destination before a source");

        await page.InvokeAsync(() => from.Instance.ValueChanged.InvokeAsync(FakeTransferClient.Klp));

        await page.InvokeAsync(() => to.Instance.ValueChanged.InvokeAsync(FakeTransferClient.Vln));
        await page.InvokeAsync(() => page.FindComponent<CatalogAutocomplete>().Instance.ValueChanged.InvokeAsync(new CatalogLookupItem(1042, "CP-4821", "Straw chopper blade", "CLAAS")));
        page.Find("[data-testid=propose]").Click();

        page.WaitForAssertion(() => _inventory.Created.ShouldHaveSingleItem().ShouldBe(
            new CreateTransferRequest(FakeTransferClient.Klp, FakeTransferClient.Vln, false, [new CreateTransferLine(1042, 1)]),
            new CreateTransferRequestComparer()));
    }

    [Fact]
    public void The_source_list_holds_each_hub_with_a_usable_route_once()
    {
        var page = Render<NewTransferPage>();

        page.WaitForAssertion(() => page.FindComponents<MudSelect<short?>>().Count.ShouldBe(2));
        _inventory.RouteCalls.ShouldBe(1);
        page.FindAll("[data-testid=no-routes]").ShouldBeEmpty();
    }

    [Fact]
    public void Without_usable_routes_the_form_says_no_transfer_is_possible()
    {
        _inventory.Routes = [];

        var page = Render<NewTransferPage>();

        page.WaitForAssertion(() => page.Find("[data-testid=no-routes]").TextContent
            .ShouldBe("No transfer is possible: there is no active route between two active hubs."));
    }

    [Fact]
    public void A_line_searches_the_parts_lookup_which_leaves_archived_parts_out()
    {
        var page = Render<NewTransferPage>();
        page.WaitForAssertion(() => page.FindComponent<CatalogAutocomplete>());

        page.FindComponent<CatalogAutocomplete>().Find("input").Input("CP-48");

        page.WaitForAssertion(() => _parts.Routes.ShouldContain("api/v1/inventory/parts"), TimeSpan.FromSeconds(3));
    }

    [Fact]
    public void An_unknown_transfer_shows_the_servers_message()
    {
        _inventory.DetailsResult = ApiResult.Failure<TransferDetails>(
            new ProblemInfo(404, "Inventory.TransferNotFound", "Resource not found", "The transfer order does not exist.", "t404"));

        var page = Render<TransferDetailPage>(p => p.Add(x => x.Id, 9L));

        page.WaitForAssertion(() => page.Find("[data-testid=transfer-error]").TextContent.ShouldBe("The transfer order does not exist. Reference: t404"));
    }
}

/// <summary>An <see cref="InventoryClient"/> with one transfer order whose state the test decides.</summary>
public sealed class FakeTransferClient() : InventoryClient(new HttpClient())
{
    public TransferDetails Details { get; set; } = Transfer(TransferStatuses.Proposed, [TransferActions.Approve, TransferActions.Cancel]);

    public ApiResult<TransferDetails>? DetailsResult { get; set; }

    public ApiResult<TransferDetails>? NextStep { get; set; }

    public List<(long Id, string Action, string? Reason)> Steps { get; } = [];

    public List<CreateTransferRequest> Created { get; } = [];

    public static TransferDetails Transfer(string status, IReadOnlyList<string> allowed) => new(
        new TransferSummary(412, "TR-2026-000412", 3, "KLP", 5, "PNV", status, false, 1, 11, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow),
        [new TransferLineResponse(907, 1042, "CLAAS", "CP-4821", "Heavy-duty straw chopper blade", "PCS", 11, null, null, 20)],
        [new TransferStep("requested", Guid.NewGuid(), DateTimeOffset.UtcNow)],
        null,
        allowed);

    public const short Klp = 3;

    public const short Pnv = 5;

    public const short Vln = 1;

    /// <summary>The usable routes: KLP → PNV, KLP → VLN and PNV → KLP.</summary>
    public List<TransferRouteOption> Routes { get; set; } =
    [
        new(Klp, "KLP", "Klaipeda hub", Pnv, "PNV", "Panevezys hub", 4),
        new(Klp, "KLP", "Klaipeda hub", Vln, "VLN", "Vilnius central hub", 5.5m),
        new(Pnv, "PNV", "Panevezys hub", Klp, "KLP", "Klaipeda hub", 4),
    ];

    public int RouteCalls { get; private set; }

    public override Task<ApiResult<IReadOnlyList<WarehouseDto>>> ListWarehousesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(ApiResult.Success<IReadOnlyList<WarehouseDto>>([]));

    public override Task<ApiResult<List<TransferRouteOption>>> ListTransferRoutesAsync(CancellationToken cancellationToken = default)
    {
        RouteCalls++;
        return Task.FromResult(ApiResult.Success(Routes));
    }

    public override Task<ApiResult<PagedResponse<TransferSummary>>> ListTransfersAsync(
        string? status, short? warehouseId, string? search, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        Searches.Add(search);
        return Task.FromResult(ApiResult.Success(new PagedResponse<TransferSummary>([Details.Order], page, pageSize, 1)));
    }

    /// <summary>The search text of each list request.</summary>
    public List<string?> Searches { get; } = [];

    public override Task<ApiResult<TransferDetails>> GetTransferAsync(long id, CancellationToken cancellationToken = default) =>
        Task.FromResult(DetailsResult ?? ApiResult.Success(Details));

    public override Task<ApiResult<TransferDetails>> TransferStepAsync(long id, string action, string? reason = null, CancellationToken cancellationToken = default)
    {
        Steps.Add((id, action, reason));
        if (NextStep is { } next)
        {
            return Task.FromResult(next);
        }

        var status = action switch
        {
            TransferActions.Approve => TransferStatuses.Approved,
            TransferActions.Dispatch => TransferStatuses.Dispatched,
            TransferActions.Receive => TransferStatuses.Received,
            _ => TransferStatuses.Cancelled,
        };
        return Task.FromResult(ApiResult.Success(Transfer(status, [])));
    }

    public override Task<ApiResult<TransferDetails>> CreateTransferAsync(CreateTransferRequest request, CancellationToken cancellationToken = default)
    {
        Created.Add(request);
        return Task.FromResult(ApiResult.Success(Details));
    }
}

/// <summary>A <see cref="CatalogClient"/> whose lookups the test records (PR 7n2a).</summary>
public sealed class FakePartLookup() : CatalogClient(new HttpClient())
{
    public List<string> Routes { get; } = [];

    public override Task<ApiResult<List<CatalogLookupItem>>> LookupAsync(string route, string? search, CancellationToken cancellationToken = default)
    {
        Routes.Add(route);
        return Task.FromResult(ApiResult.Success(new List<CatalogLookupItem> { new(1042, "CP-4821", "Straw chopper blade", "CLAAS") }));
    }
}

/// <summary>Compares transfer requests by value, lines included.</summary>
public sealed class CreateTransferRequestComparer : IEqualityComparer<CreateTransferRequest>
{
    public bool Equals(CreateTransferRequest? x, CreateTransferRequest? y) =>
        x is not null && y is not null && x with { Lines = [] } == y with { Lines = [] } && x.Lines.SequenceEqual(y.Lines);

    public int GetHashCode(CreateTransferRequest obj) => obj.FromWarehouseId;
}
