using Bunit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using MudBlazor;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.ApiContracts.Procurement;
using SmartSpare.Web.Client.Features.MasterData;
using SmartSpare.Web.Client.Features.Procurement;
using SmartSpare.Web.Client.Http;

namespace SmartSpare.Web.Tests;

/// <summary>
/// The order editor of PR 7r2: the part picker offers exactly the server's orderable parts and a new line starts at the
/// supplier's minimum; the shared validators run before anything is sent; the server's SS400 sentence is shown as it
/// comes; a draft's lines are edited only when allowedActions says so; the approval thresholds are read by everyone and
/// changed with If-Match by a holder of the permission.
/// </summary>
public sealed class PurchaseOrderEditorTests : ClientTestContext
{
    private static readonly CatalogLookupItem Supplier = new(7, "JD-PD", "John Deere Parts Distribution", "EUR");
    private static readonly CatalogLookupItem Hub = new(1, "VLN", "Vilnius hub", null);

    private readonly FakePurchaseOrderClient _orders = new();

    public PurchaseOrderEditorTests()
    {
        Services.AddScoped<ProcurementClient>(_ => _orders);
        Services.AddScoped<CatalogClient>(_ => new FakeOrderCatalog());
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero)));
        Services.AddLogging();
        Services.AddPermissionAuthorization();
        Services.AddTransient<IAuthorizationService, DefaultAuthorizationService>();
        UseWebAssemblyRenderer();
        Render<MudPopoverProvider>();
    }

    [Fact]
    public async Task The_part_picker_offers_the_servers_orderable_parts_and_a_new_line_starts_at_the_minimum()
    {
        var page = Render<NewPurchaseOrderPage>();
        page.WaitForElement("[data-testid=new-po-pick-supplier]");
        page.FindAll("[data-testid=order-lines-editor]").ShouldBeEmpty("the parts come from the supplier's offers");

        await ChooseAsync(page, 0, Supplier);
        page.WaitForAssertion(() => _orders.OfferedFor.ShouldBe([7]));
        var picker = page.FindComponent<MudAutocomplete<OrderablePart>>();
        (await OfferedAsync(picker.Instance)).ShouldBe([1042L, 1043L]);

        await page.InvokeAsync(() => picker.Instance.ValueChanged.InvokeAsync(FakePurchaseOrderClient.Orderable[0]));
        page.WaitForElement("[data-testid=order-add-line]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=order-lines]").TextContent.ShouldContain("RE504836"));
        page.Find("[data-testid=order-lines]").TextContent.ShouldContain("Minimum 20, packs of 20");
        (await OfferedAsync(picker.Instance)).ShouldBe([1043L], "a part is on the order once");
    }

    [Fact]
    public async Task A_new_draft_is_sent_with_its_lines_and_opens_the_order()
    {
        var page = Render<NewPurchaseOrderPage>();
        page.WaitForElement("[data-testid=new-po-pick-supplier]");
        await ChooseAsync(page, 0, Supplier);
        await ChooseAsync(page, 1, Hub);
        page.WaitForAssertion(() => page.FindComponent<MudAutocomplete<OrderablePart>>());
        await page.InvokeAsync(() => page.FindComponent<MudAutocomplete<OrderablePart>>().Instance.ValueChanged.InvokeAsync(FakePurchaseOrderClient.Orderable[1]));
        page.WaitForElement("[data-testid=order-add-line]").Click();
        page.WaitForElement("[data-testid=order-lines]");

        page.Find("[data-testid=new-po-save]").Click();

        page.WaitForAssertion(() => _orders.Created.ShouldHaveSingleItem());
        var request = _orders.Created.Single();
        (request.SupplierId, request.WarehouseId, request.IsUrgent).ShouldBe((7, (short)1, false));
        request.Lines.ShouldNotBeNull().ShouldBe([new PurchaseOrderLineRequest(1043, 1)]);
        page.WaitForAssertion(() => Services.GetRequiredService<NavigationManager>().Uri.ShouldEndWith("procurement/orders/500"));
    }

    [Fact]
    public async Task An_urgent_order_needs_a_reason_before_anything_is_sent()
    {
        var page = Render<NewPurchaseOrderPage>();
        page.WaitForElement("[data-testid=new-po-pick-supplier]");
        await ChooseAsync(page, 0, Supplier);
        await ChooseAsync(page, 1, Hub);
        page.Find("input[data-testid=new-po-urgent], [data-testid=new-po-urgent] input").Change(true);
        page.WaitForElement("[data-testid=new-po-urgent-reason]");

        page.Find("[data-testid=new-po-save]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=new-po-error]").TextContent.ShouldContain("An urgent order needs a reason (US16)."));
        _orders.Created.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_servers_quantity_sentence_is_shown_as_it_comes()
    {
        const string Ss400 = "Part RE504836: order at least 20 in packs of 20; the nearest valid quantity is 40.";
        _orders.NextWrite = ApiResult.Failure<PurchaseOrderDetails>(new ProblemInfo(422, "SS400", null, Ss400, "t4"));
        var page = Render<NewPurchaseOrderPage>();
        page.WaitForElement("[data-testid=new-po-pick-supplier]");
        await ChooseAsync(page, 0, Supplier);
        await ChooseAsync(page, 1, Hub);

        page.Find("[data-testid=new-po-save]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=new-po-error]").TextContent.ShouldContain(Ss400));
    }

    [Fact]
    public void A_drafts_lines_are_edited_only_when_allowed_and_keep_the_other_lines()
    {
        _orders.Order = FakePurchaseOrderClient.Draft;
        var page = Render<PurchaseOrderPage>(p => p.Add(x => x.Id, 412));
        page.WaitForElement("[data-testid=action-editLines]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=order-lines]").TextContent.ShouldContain("Minimum 20, packs of 20"));
        page.Find("input[data-testid=order-line-quantity], [data-testid=order-line-quantity] input").Change("160");
        page.WaitForElement("[data-testid=po-lines-save]").Click();

        page.WaitForAssertion(() => _orders.Replaced.ShouldHaveSingleItem().ShouldBe(
            (412L, new ReplacePurchaseOrderLinesRequest([new PurchaseOrderLineRequest(1042, 160)])), new ReplaceComparer()));
        page.WaitForAssertion(() => page.FindAll("[data-testid=po-lines-editing]").ShouldBeEmpty());
    }

    [Fact]
    public void Without_edit_lines_in_allowed_actions_there_is_no_editor()
    {
        _orders.Order = FakePurchaseOrderClient.Pending with { AllowedActions = [PurchaseOrderActions.Cancel] };

        var page = Render<PurchaseOrderPage>(p => p.Add(x => x.Id, 412));

        page.WaitForElement("[data-testid=action-cancel]");
        page.FindAll("[data-testid=action-editLines]").ShouldBeEmpty();
    }

    [Fact]
    public void Everyone_reads_the_thresholds_and_only_a_holder_of_the_permission_changes_them()
    {
        var reader = Render<ApprovalThresholdsCard>(p => p.Add(x => x.MayEdit, false));
        reader.WaitForAssertion(() => reader.Find("[data-testid=threshold-value]").TextContent.ShouldContain("EUR"));
        reader.FindAll("[data-testid=threshold-amount]").ShouldBeEmpty();
        reader.FindAll("[data-testid=threshold-add]").ShouldBeEmpty();

        var editor = Render<ApprovalThresholdsCard>(p => p.Add(x => x.MayEdit, true));
        editor.WaitForElement("input[data-testid=threshold-amount], [data-testid=threshold-amount] input").Change("7500");
        editor.WaitForElement("[data-testid=threshold-save]").Click();

        editor.WaitForAssertion(() => _orders.ThresholdsSet.ShouldHaveSingleItem().ShouldBe(("EUR", 7500m, (string?)"41")));
    }

    [Fact]
    public void A_new_threshold_needs_a_currency_code_and_removing_one_asks_first()
    {
        var card = Render<ApprovalThresholdsCard>(p => p.Add(x => x.MayEdit, true));
        card.WaitForElement("input[data-testid=threshold-new-amount], [data-testid=threshold-new-amount] input").Change("2000");
        card.WaitForElement("[data-testid=threshold-add]").Click();
        card.WaitForAssertion(() => card.Find("[data-testid=thresholds-error]").TextContent.ShouldContain("three-letter currency code"));
        _orders.ThresholdsSet.ShouldBeEmpty();

        card.Find("input[data-testid=threshold-new-currency], [data-testid=threshold-new-currency] input").Change("pln");
        card.WaitForElement("[data-testid=threshold-add]").Click();
        card.WaitForAssertion(() => _orders.ThresholdsSet.ShouldHaveSingleItem().ShouldBe(("PLN", 2000m, (string?)null), "a new threshold has no version"));

        card.WaitForElement("[data-testid=threshold-remove]").Click();
        card.WaitForElement("[data-testid=threshold-confirm]");
        _orders.ThresholdsRemoved.ShouldBeEmpty();
        card.Find("[data-testid=threshold-confirm-yes]").Click();
        card.WaitForAssertion(() => _orders.ThresholdsRemoved.ShouldBe([("EUR", "41")]));
    }

    private static async Task<long[]> OfferedAsync(MudAutocomplete<OrderablePart> picker)
    {
        var search = picker.SearchFunc ?? throw new InvalidOperationException("The picker has no search.");
        var pending = search(string.Empty, CancellationToken.None);
        var found = pending is null ? null : await pending;
        return found is null ? [] : [.. found.OfType<OrderablePart>().Select(p => p.PartId)];
    }

    private static async Task ChooseAsync(IRenderedComponent<NewPurchaseOrderPage> page, int index, CatalogLookupItem item)
    {
        page.WaitForAssertion(() => page.FindComponents<CatalogAutocomplete>().Count.ShouldBe(2));
        await page.InvokeAsync(() => page.FindComponents<CatalogAutocomplete>()[index].Instance.ValueChanged.InvokeAsync(item));
    }

    /// <summary>Records with a list compare by reference; this compares the lines.</summary>
    private sealed class ReplaceComparer : IEqualityComparer<(long, ReplacePurchaseOrderLinesRequest)>
    {
        public bool Equals((long, ReplacePurchaseOrderLinesRequest) x, (long, ReplacePurchaseOrderLinesRequest) y) =>
            x.Item1 == y.Item1 && x.Item2.Lines.SequenceEqual(y.Item2.Lines);

        public int GetHashCode((long, ReplacePurchaseOrderLinesRequest) obj) => obj.Item1.GetHashCode();
    }
}
