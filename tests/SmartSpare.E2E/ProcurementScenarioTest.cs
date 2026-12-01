using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace SmartSpare.E2E;

/// <summary>
/// Scenario B of STAGE_7_PLAN 7 (PR 7s1) with three real, separate demo users and none of them the Superadministrator,
/// who would bypass the rules the scenario proves:
/// <list type="number">
/// <item>the inventory planner (buyer) creates an order above the EUR threshold from the supplier's offers on a desktop,
/// submits it and sees the four-eyes note instead of Approve;</item>
/// <item>the brand manager of the line's brand approves it on a tablet, and Inventory expects the receipt;</item>
/// <item>the Klaipėda keeper receives it on a phone, and Inventory books one RECEIPT_PO, raises the stock and drops the
/// expected receipt.</item>
/// </list>
/// Each hand-over between modules is checked where it lands, in Inventory's own tables, not only on the screen.
/// </summary>
[Trait("Category", "E2E")]
[Collection(E2EGroup.Name)]
public sealed partial class ProcurementScenarioTest(E2EEnvironment app)
{
    private const string Buyer = "ignas.zukauskas";
    private const string Keeper = "egle.stankeviciute";   // keeper of KLP, the receiving hub
    private const string Hub = "KLP";

    /// <summary>Console errors and warnings of every page of the scenario, reported when a write does not go through.</summary>
    private readonly List<string> _console = [];

    /// <summary>The brand managers of the demo data (README), by the brands they approve; never the Superadministrator.</summary>
    private static readonly Dictionary<string, string> ApproverByBrand = new(StringComparer.Ordinal)
    {
        ["JD"] = "rasa.kazlauskiene",
        ["VAD"] = "rasa.kazlauskiene",
        ["CLAAS"] = "tomas.radzevicius",
        ["LEMKEN"] = "tomas.radzevicius",
    };

    [Fact]
    public async Task A_buyer_orders_above_the_threshold_a_brand_manager_approves_and_a_keeper_receives_on_a_phone()
    {
        var fixture = await FindOrderableAsync();
        var approver = ApproverByBrand[fixture.Brand];
        approver.ShouldNotBe(Buyer, "four-eyes needs a second person");
        var hubId = await app.ScalarAsync<short>("SELECT id FROM inventory.warehouse WHERE code = @hub", ("hub", Hub));
        var onHandBefore = await OnHandAsync(hubId, fixture.PartId);

        // 1. The buyer, on a desktop: a draft from the supplier's offers, above the threshold, submitted.
        var buyer = await SignInAsync(Buyer, "/procurement/orders/new", 1280, 800);
        await PickAsync(buyer, "new-po-supplier", fixture.SupplierCode);
        await PickAsync(buyer, "new-po-hub", Hub);
        await PickAsync(buyer, "order-part", fixture.OemPartNumber);
        await buyer.Locator("[data-testid=order-add-line]").ClickAsync();
        var quantity = buyer.Locator("input[data-testid=order-line-quantity], [data-testid=order-line-quantity] input");
        await quantity.FillAsync(fixture.Quantity.ToString(CultureInfo.InvariantCulture));
        await quantity.PressAsync("Tab");
        await buyer.ScreenshotAsync(new PageScreenshotOptions { Path = Artifact("po-1-new-desktop.png"), FullPage = true });
        await buyer.Locator("[data-testid=new-po-save]").ClickAsync();
        await ExpectNextPageAsync(buyer, OrderUrl(), "[data-testid=new-po-error]", "po-1-save-failed.png");
        var orderId = long.Parse(OrderUrl().Match(buyer.Url).Groups[1].Value, CultureInfo.InvariantCulture);

        await buyer.Locator("[data-testid=action-submit]").ClickAsync();
        await buyer.Locator("[data-testid=confirm]").ClickAsync();
        await Assertions.Expect(buyer.Locator("[data-testid=po-status]")).ToContainTextAsync("Waiting for approval", new() { Timeout = 15_000 });
        await Assertions.Expect(buyer.Locator("[data-testid=action-approve]")).ToHaveCountAsync(0);
        await Assertions.Expect(buyer.Locator("[data-testid=po-approve-blocked]")).ToContainTextAsync("Four-eyes rule");
        await buyer.ScreenshotAsync(new PageScreenshotOptions { Path = Artifact("po-2-four-eyes-desktop.png"), FullPage = true });
        (await app.ScalarAsync<bool>("SELECT approval_required FROM procurement.purchase_order WHERE id = @id", ("id", orderId)))
            .ShouldBeTrue("the total is above the EUR threshold, so submit stored that approval is required");

        // 2. The brand manager of the line's brand, on a tablet: approves; Inventory then expects the receipt.
        var manager = await SignInAsync(approver, $"/procurement/orders/{orderId}", 820, 1180);
        await manager.Locator("[data-testid=action-approve]").ClickAsync(new() { Timeout = 30_000 });
        await manager.Locator("[data-testid=confirm]").ClickAsync();
        await Assertions.Expect(manager.Locator("[data-testid=po-status]")).ToContainTextAsync("Released", new() { Timeout = 15_000 });
        await Assertions.Expect(manager.Locator("[data-testid=po-timeline]")).ToContainTextAsync("Approved and released");
        await manager.ScreenshotAsync(new PageScreenshotOptions { Path = Artifact("po-3-approved-tablet.png"), FullPage = true });
        await EventuallyAsync(
            async () => await app.ScalarAsync<decimal?>(
                "SELECT sum(open_qty) FROM inventory.expected_receipt WHERE purchase_order_id = @id AND warehouse_id = @hub AND part_id = @part",
                ("id", orderId), ("hub", hubId), ("part", fixture.PartId)) == fixture.Quantity,
            "Inventory expects the ordered quantity at KLP (PurchaseOrderReleased)");

        // 3. The keeper of KLP, on a phone: receives exactly this order's line; any other open line is skipped.
        var keeper = await SignInAsync(Keeper, "/procurement/receipts/new", 390, 844);
        await PickAsync(keeper, "receipt-supplier", fixture.SupplierCode);
        var number = await OrderNumberAsync(orderId);
        var lines = keeper.Locator("[data-testid=receipt-line]");
        await Assertions.Expect(lines.Filter(new() { HasText = number })).ToHaveCountAsync(1, new() { Timeout = 15_000 });

        for (var i = 0; i < await lines.CountAsync(); i++)
        {
            if (!(await lines.Nth(i).TextContentAsync() ?? string.Empty).Contains(number, StringComparison.Ordinal))
            {
                await lines.Nth(i).Locator("[data-testid=receipt-skip]").ClickAsync();
                await Assertions.Expect(lines.Nth(i).Locator("input[data-testid=receipt-quantity], [data-testid=receipt-quantity] input"))
                    .ToHaveValueAsync("0", new() { Timeout = 15_000 });
            }
        }

        await keeper.ScreenshotAsync(new PageScreenshotOptions { Path = Artifact("po-4-receive-phone.png"), FullPage = true });
        // Wait after every click (the bUnit rule, 12.1): each Skip re-renders the post button with its new count, and a click
        // that lands while that render is in flight is dropped by Blazor, so post only once the screen shows one line.
        var post = keeper.Locator("[data-testid=receipt-post]");
        await Assertions.Expect(post).ToContainTextAsync("(1 lines)", new() { Timeout = 15_000 });
        await post.ClickAsync();
        await ExpectNextPageAsync(keeper, ReceiptUrl(), "[data-testid=receipt-error]", "po-4-post-failed.png");
        await Assertions.Expect(keeper.Locator("[data-testid=receipt-final]")).ToBeVisibleAsync();
        await keeper.ScreenshotAsync(new PageScreenshotOptions { Path = Artifact("po-5-receipt-phone.png"), FullPage = true });

        // The effect in Inventory: one RECEIPT_PO for the order line, the stock raised by exactly that, the receipt no longer expected.
        var lineId = await app.ScalarAsync<long>("SELECT id FROM procurement.purchase_order_line WHERE purchase_order_id = @id", ("id", orderId));
        await EventuallyAsync(
            async () => await app.ScalarAsync<long>(
                "SELECT count(*) FROM inventory.stock_movement WHERE movement_type_code = 'RECEIPT_PO' AND purchase_order_line_id = @line AND warehouse_id = @hub AND quantity = @qty",
                ("line", lineId), ("hub", hubId), ("qty", fixture.Quantity)) == 1,
            "Inventory posts one RECEIPT_PO for the received line (GoodsReceiptPosted)");
        (await OnHandAsync(hubId, fixture.PartId)).ShouldBe(onHandBefore + fixture.Quantity, "the stock at KLP grows by the received quantity");
        await EventuallyAsync(
            async () => await app.ScalarAsync<long>("SELECT count(*) FROM inventory.expected_receipt WHERE purchase_order_id = @id", ("id", orderId)) == 0,
            "a fully received order is no longer expected");
        (await app.ScalarAsync<string>("SELECT status::text FROM procurement.purchase_order WHERE id = @id", ("id", orderId))).ShouldBe("received");
    }

    /// <summary>
    /// A EUR supplier's offer a new line accepts today (the orderable-parts rules), of a brand a demo brand manager approves,
    /// with a quantity that is a whole number of packs, at least the minimum and above the EUR approval threshold.
    /// </summary>
    private async Task<Orderable> FindOrderableAsync()
    {
        var row = await app.ScalarAsync<string>(
            """
            SELECT concat_ws('|', s.code, ps.part_id, ps.oem_part_number, ps.brand_code,
                   sp.pack_size * ceil(greatest(sp.moq, floor(t.amount / pr.unit_price) + 1) / sp.pack_size))
            FROM procurement.supplier_part sp
            JOIN procurement.supplier s ON s.id = sp.supplier_id AND NOT s.is_archived AND s.currency_code = 'EUR'
            JOIN procurement.part_snapshot ps ON ps.part_id = sp.part_id AND ps.is_active
            JOIN procurement.approval_threshold t ON t.currency_code = 'EUR'
            JOIN LATERAL (SELECT p.unit_price, p.currency_code FROM procurement.supplier_price p
                          WHERE p.supplier_part_id = sp.id AND p.valid_from <= current_date ORDER BY p.valid_from DESC LIMIT 1) pr
              ON pr.currency_code = 'EUR'
            WHERE NOT sp.is_archived AND ps.brand_code IN ('JD', 'VAD', 'CLAAS', 'LEMKEN')
            ORDER BY pr.unit_price DESC, ps.part_id
            LIMIT 1
            """);
        row.ShouldNotBeNull("the demo data offers a priced part of a brand with a demo brand manager");
        var parts = row.Split('|');
        return new Orderable(parts[0], long.Parse(parts[1], CultureInfo.InvariantCulture), parts[2], parts[3],
            decimal.Parse(parts[4], CultureInfo.InvariantCulture));
    }

    private Task<string> OrderNumberAsync(long orderId) =>
        app.ScalarAsync<string>("SELECT number FROM procurement.purchase_order WHERE id = @id", ("id", orderId))!;

    private async Task<decimal> OnHandAsync(short hubId, long partId) =>
        await app.ScalarAsync<decimal?>("SELECT on_hand_qty FROM inventory.stock_balance WHERE warehouse_id = @hub AND part_id = @part",
            ("hub", hubId), ("part", partId)) ?? 0;

    /// <summary>
    /// After a write: the next page, or a failure that names what the screen showed instead (the server's sentence with its
    /// reference), with a screenshot, so a CI failure says why and not only that the URL did not change.
    /// </summary>
    private async Task ExpectNextPageAsync(IPage page, Regex next, string errorSelector, string screenshot)
    {
        var error = page.Locator(errorSelector);
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (!next.IsMatch(page.Url))
        {
            if (await error.CountAsync() > 0 && await error.First.IsVisibleAsync())
            {
                await page.ScreenshotAsync(new PageScreenshotOptions { Path = Artifact(screenshot), FullPage = true });
                throw new InvalidOperationException($"The write was refused on {page.Url}: {await error.First.TextContentAsync()}. Console: {string.Join(" | ", _console)}");
            }

            if (DateTime.UtcNow > deadline)
            {
                await page.ScreenshotAsync(new PageScreenshotOptions { Path = Artifact(screenshot), FullPage = true });
                throw new TimeoutException($"No next page within 30 seconds; still on {page.Url}. Console: {string.Join(" | ", _console)}");
            }

            await Task.Delay(250);
        }
    }

    /// <summary>Signs a demo user in from a fresh browser context at the given size and lands on the page asked for.</summary>
    private async Task<IPage> SignInAsync(string user, string path, int width, int height)
    {
        var context = await app.Browser.NewContextAsync(new BrowserNewContextOptions
        {
            IgnoreHTTPSErrors = true,
            BaseURL = app.BaseAddress.ToString(),
            ViewportSize = new ViewportSize { Width = width, Height = height },
        });
        var page = await context.NewPageAsync();
        page.Console += (_, message) =>
        {
            if (message.Type is "error" or "warning")
            {
                _console.Add($"[{user}] {message.Type}: {message.Text}");
            }
        };
        page.PageError += (_, error) => _console.Add($"[{user}] page error: {error}");
        page.Response += (_, response) =>
        {
            if (response.Url.Contains("/goods-receipts", StringComparison.Ordinal) || response.Url.Contains("/purchase-orders", StringComparison.Ordinal))
            {
                _console.Add($"[{user}] {response.Request.Method} {new Uri(response.Url).PathAndQuery} -> {response.Status}");
            }
        };
        await page.GotoAsync(path);
        await Assertions.Expect(page).ToHaveURLAsync(LoginUrl());
        await WaitUntilInteractiveAsync(page);
        await page.Locator("input[autocomplete=username]").FillAsync(user);
        await page.Locator("input[autocomplete=current-password]").FillAsync(app.DemoPassword);
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign in" }).ClickAsync();
        await Assertions.Expect(page).ToHaveURLAsync(new Regex(Regex.Escape(path) + "$"), new() { Timeout = 30_000 });
        await WaitUntilInteractiveAsync(page);
        return page;
    }

    /// <summary>Types into an autocomplete and picks the entry that shows the text.</summary>
    private static async Task PickAsync(IPage page, string testId, string text)
    {
        var input = page.Locator($"input[data-testid={testId}], [data-testid={testId}] input");
        await input.ClickAsync();
        await input.FillAsync(text);
        await page.Locator(".mud-popover-open .mud-list-item").Filter(new() { HasText = text }).First.ClickAsync(new() { Timeout = 15_000 });
    }

    /// <summary>Waits for an effect of an integration event (delivered by the outbox, a few seconds at most).</summary>
    private static async Task EventuallyAsync(Func<Task<bool>> condition, string what)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (!await condition())
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"Not within 60 seconds: {what}.");
            }

            await Task.Delay(500, TestContext.Current.CancellationToken);
        }
    }

    private static Task WaitUntilInteractiveAsync(IPage page) =>
        Assertions.Expect(page.Locator("[data-interactive=true]")).ToBeVisibleAsync(new() { Timeout = 60_000 });

    private string Artifact(string name) => Path.Combine(app.ArtifactsDirectory, name);

    private sealed record Orderable(string SupplierCode, long PartId, string OemPartNumber, string Brand, decimal Quantity);

    [GeneratedRegex("/login")]
    private static partial Regex LoginUrl();

    [GeneratedRegex(@"/procurement/orders/(\d+)$")]
    private static partial Regex OrderUrl();

    [GeneratedRegex(@"/procurement/receipts/\d+$")]
    private static partial Regex ReceiptUrl();
}
