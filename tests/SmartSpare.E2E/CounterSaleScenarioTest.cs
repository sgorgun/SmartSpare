using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace SmartSpare.E2E;

/// <summary>
/// The counter sale end to end (STAGE_9_PLAN 4, 9e2, #479) on the T001 demo dataset, one person per viewport:
/// <list type="number">
/// <item>the warehouse keeper of Klaipėda, on a phone (390 px), sells one CP-4821 over the counter with its receipt number;</item>
/// <item>the inventory planner, on a tablet (820 px), sees the sale in the position's movements and has no sale form;</item>
/// <item>the brand manager, on a desktop (1280 px), finds the KLP position in the stock overview.</item>
/// </list>
/// It ends in the other modules' terms: the ledger holds one ISSUE_SALE with the receipt, the balance fell by one, and the
/// week is handed to Forecasting's demand copy (marked for publication, or already published). That the copy then counts the
/// sale for the next forecast run is the host test <c>CounterSaleApiTests</c>; E2E does not wait for a scheduled job.
/// </summary>
[Trait("Category", "E2E")]
[Collection(E2EGroup.Name)]
public sealed partial class CounterSaleScenarioTest(E2EEnvironment app)
{
    private const string Keeper = "egle.stankeviciute";
    private const string Planner = "ignas.zukauskas";
    private const string BrandManager = "tomas.radzevicius";

    [Fact]
    public async Task A_keeper_sells_over_the_counter_and_the_sale_reaches_stock_and_demand()
    {
        var klp = await app.ScalarAsync<long>("SELECT id::bigint FROM inventory.warehouse WHERE code = 'KLP'");
        var part = await app.ScalarAsync<long>("SELECT id FROM catalog.part WHERE oem_part_number = 'CP-4821'");
        var onHand = await OnHandAsync(klp, part);
        var receipt = "E2E-POS-" + RandomNumberGenerator.GetHexString(6);
        var position = $"/inventory/stock/{klp}/{part}";

        // 1. The keeper, on a phone.
        var keeper = await SignInAsync(Keeper, position, 390, 844);
        await Assertions.Expect(keeper.Locator("[data-testid=sale-form]")).ToBeVisibleAsync(new() { Timeout = 30_000 });
        await keeper.Locator("input[data-testid=sale-quantity], [data-testid=sale-quantity] input").FillAsync("1");
        await keeper.Locator("input[data-testid=sale-document], [data-testid=sale-document] input").FillAsync(receipt);
        await keeper.ScreenshotAsync(new PageScreenshotOptions { Path = Artifact("sale-1-keeper-phone.png"), FullPage = true });
        await keeper.Locator("[data-testid=record-sale]").ClickAsync();
        await Assertions.Expect(keeper.Locator("[data-testid=movements]")).ToContainTextAsync(receipt, new() { Timeout = 15_000 });
        await Assertions.Expect(keeper.Locator("[data-testid=sale-error]")).ToHaveCountAsync(0);

        // 2. The planner, on a tablet: the sale is in the movements, and selling is not the planner's.
        var planner = await SignInAsync(Planner, position, 820, 1180);
        await Assertions.Expect(planner.Locator("[data-testid=movements]")).ToContainTextAsync(receipt, new() { Timeout = 30_000 });
        await Assertions.Expect(planner.Locator("[data-testid=movements]")).ToContainTextAsync("ISSUE_SALE");
        await Assertions.Expect(planner.Locator("[data-testid=sale-form]")).ToHaveCountAsync(0);
        await planner.ScreenshotAsync(new PageScreenshotOptions { Path = Artifact("sale-2-planner-tablet.png"), FullPage = true });

        // 3. The brand manager, on a desktop: the KLP position in the stock overview.
        var manager = await SignInAsync(BrandManager, "/inventory/stock", 1280, 800);
        await manager.Locator("input[inputmode=search]").FillAsync("cp-4821");
        var rows = manager.Locator("[data-testid=stock-grid] tbody tr.mud-table-row");
        await Assertions.Expect(rows.Filter(new() { HasText = "KLP" })).ToHaveCountAsync(1, new() { Timeout = 15_000 });
        await manager.ScreenshotAsync(new PageScreenshotOptions { Path = Artifact("sale-3-manager-desktop.png"), FullPage = true });

        // The effect in the other modules: one ledger line with the receipt, the balance one lower, the week handed to Forecasting.
        (await app.ScalarAsync<long>(
                "SELECT count(*) FROM inventory.stock_movement WHERE external_doc_ref = @r AND movement_type_code = 'ISSUE_SALE' AND quantity = 1",
                ("r", receipt)))
            .ShouldBe(1L);
        (await OnHandAsync(klp, part)).ShouldBe(onHand - 1, "the sale took one unit from Klaipėda's stock");
        (await app.ScalarAsync<bool>(
                """
                SELECT EXISTS (SELECT 1 FROM inventory.demand_week_publication p
                               WHERE p.warehouse_id = @w AND p.week_start = (date_trunc('week', now() AT TIME ZONE 'Europe/Vilnius'))::date
                                 AND p.dirty_since IS NOT NULL)
                    OR EXISTS (SELECT 1 FROM forecast.demand_week_copy c
                               WHERE c.warehouse_id = @w AND c.part_id = @p AND c.sale_qty >= 1
                                 AND c.week_start = (date_trunc('week', now() AT TIME ZONE 'Europe/Vilnius'))::date)
                """,
                ("w", (short)klp), ("p", part)))
            .ShouldBeTrue("the sale's week is marked for Forecasting's demand copy, or already published to it");
    }

    private async Task<decimal> OnHandAsync(long warehouse, long part) =>
        await app.ScalarAsync<decimal>(
            "SELECT on_hand_qty FROM inventory.stock_balance WHERE warehouse_id = @w AND part_id = @p", ("w", (short)warehouse), ("p", part));

    private async Task<IPage> SignInAsync(string user, string path, int width, int height)
    {
        var context = await app.Browser.NewContextAsync(new BrowserNewContextOptions
        {
            IgnoreHTTPSErrors = true,
            BaseURL = app.BaseAddress.ToString(),
            ViewportSize = new ViewportSize { Width = width, Height = height },
        });
        var page = await context.NewPageAsync();
        await page.GotoAsync(path);
        await Assertions.Expect(page).ToHaveURLAsync(LoginUrl());
        await WaitUntilInteractiveAsync(page);
        await page.Locator("input[autocomplete=username]").FillAsync(user);
        await page.Locator("input[autocomplete=current-password]").FillAsync(app.DemoPassword);
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign in" }).ClickAsync();
        await Assertions.Expect(page).Not.ToHaveURLAsync(LoginUrl(), new() { Timeout = 30_000 });
        await WaitUntilInteractiveAsync(page);
        return page;
    }

    private static Task WaitUntilInteractiveAsync(IPage page) =>
        Assertions.Expect(page.Locator("[data-interactive=true]")).ToBeVisibleAsync(new() { Timeout = 60_000 });

    private string Artifact(string name) => Path.Combine(app.ArtifactsDirectory, name);

    [GeneratedRegex("/login")]
    private static partial Regex LoginUrl();
}
