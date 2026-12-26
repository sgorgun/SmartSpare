using System.Globalization;
using Microsoft.Playwright;

namespace SmartSpare.E2E;

/// <summary>
/// The light layout check of 7s (product owner, 1 December 2026; STAGE_7_PLAN 14.17): every screen the scenarios touch is
/// opened at 390, 820 and 1280 px, so no screen is only ever seen at one width. Each opening asserts no horizontal scroll
/// of the page, the screen's primary action visible, and no console error. No business steps: the screens are opened on
/// demo data as the demo user who works there, and one sign-in serves all three widths. 7s2 and 7s3 add their screens to
/// <see cref="Screens"/>.
/// </summary>
[Trait("Category", "E2E")]
[Collection(E2EGroup.Name)]
public sealed class LayoutCheckTest(E2EEnvironment app)
{
    private static readonly (int Width, int Height)[] Viewports = [(390, 844), (820, 1180), (1280, 800)];

    /// <summary>
    /// The screens of the scenarios, by the user who works there, with the element that is the screen's primary action
    /// (or, for a final document, its main content). A path may name a demo record found by SQL.
    /// </summary>
    private static readonly Screen[] Screens =
    [
        // Scenario B (7s1): the buyer.
        new("ignas.zukauskas", "purchase orders", _ => Task.FromResult("/procurement/orders"), "[data-testid=new-purchase-order]"),
        new("ignas.zukauskas", "new purchase order", _ => Task.FromResult("/procurement/orders/new"), "[data-testid=new-po-save]"),
        new("ignas.zukauskas", "draft purchase order", async e => "/procurement/orders/" + await IdAsync(e,
            "SELECT min(id) FROM procurement.purchase_order WHERE status = 'draft'"), "[data-testid=action-submit]"),

        // Scenario B (7s1): the keeper at the dock.
        new("egle.stankeviciute", "goods receipts", _ => Task.FromResult("/procurement/receipts"), "[data-testid=new-receipt]"),
        new("egle.stankeviciute", "new goods receipt", _ => Task.FromResult("/procurement/receipts/new"),
            "input[data-testid=receipt-supplier], [data-testid=receipt-supplier] input"),
        new("egle.stankeviciute", "posted goods receipt", async e => "/procurement/receipts/" + await IdAsync(e,
            "SELECT min(id) FROM procurement.goods_receipt"), "[data-testid=receipt-final]"),

        // Stage 9 (9e, #479): the keeper's counter sale on a stock position of the own hub; its primary action records the sale.
        new("egle.stankeviciute", "counter sale", async e => "/inventory/stock/"
            + await IdAsync(e, "SELECT id::bigint FROM inventory.warehouse WHERE code = 'KLP'") + "/"
            + await IdAsync(e, "SELECT min(b.part_id) FROM inventory.stock_balance b JOIN inventory.warehouse w ON w.id = b.warehouse_id "
                               + "JOIN catalog.part p ON p.id = b.part_id WHERE w.code = 'KLP' AND NOT p.is_archived"), "[data-testid=record-sale]"),

        // Stage 9 (9e2): the brand manager finds the position in the stock overview after the sale.
        new("tomas.radzevicius", "stock overview", _ => Task.FromResult("/inventory/stock"), "input[inputmode=search]"),

        // Scenario A (7s2): the administrator.
        new("admin.smartspare", "employees", _ => Task.FromResult("/admin/employees"), "[data-testid=new-employee]"),
        new("admin.smartspare", "responsibilities", _ => Task.FromResult("/admin/responsibilities"), "[data-testid=brand-records] .mud-list-item"),
        new("admin.smartspare", "users and their rights", _ => Task.FromResult("/admin/users"), "[data-testid=users-grid] [data-testid=user-rights]"),

        // Scenario C (7s3): the planner's warehouses catalogue.
        new("ignas.zukauskas", "warehouses", _ => Task.FromResult("/inventory/warehouses"), "[data-testid=catalog-new]"),

        // Scenario D (8j): the planner's overview, the brand manager's recommendations, and the model and series screens.
        new("ignas.zukauskas", "forecasting overview", _ => Task.FromResult("/forecasting"), "[data-testid=run-now]"),
        new("ignas.zukauskas", "forecasting models", _ => Task.FromResult("/forecasting/models"), "[data-testid=try-run]"),
        new("ignas.zukauskas", "forecasting series", _ => Task.FromResult("/forecasting/series"), "[data-testid=series-show]"),
        new("tomas.radzevicius", "recommendations", _ => Task.FromResult("/forecasting/recommendations"), "[data-testid=recommendation-status]"),

        // Stage 9 (9b): the sponsor's KPI dashboard; its main content is the five KPI cards.
        new("vida.mockute", "KPI dashboard", _ => Task.FromResult("/reporting"), "[data-testid=kpi-KPI-05]"),

        // Stage 9 (9d): the sponsor (the BA's auditor) browses the audit ledger; its primary action is the search.
        new("vida.mockute", "audit ledger", _ => Task.FromResult("/reporting/audit"), "[data-testid=audit-search]"),

        // The other screens the walk through the live application changed (#662).
        new("ignas.zukauskas", "transfers", _ => Task.FromResult("/inventory/transfers"), "[data-testid=new-transfer]"),
        new("ignas.zukauskas", "new transfer", _ => Task.FromResult("/inventory/transfers/new"), "[data-testid=propose]"),
        new("ignas.zukauskas", "imports", _ => Task.FromResult("/inventory/imports"), "[data-testid=import-rules]"),
        new("admin.smartspare", "roles", _ => Task.FromResult("/admin/roles"), "[data-testid=new-role]"),
    ];

    [Fact]
    public async Task Every_scenario_screen_fits_390_820_and_1280_px_with_its_primary_action_and_no_console_error()
    {
        var failures = new List<string>();
        foreach (var user in Screens.GroupBy(s => s.User))
        {
            var page = await SignInAsync(user.Key);
            var errors = new List<string>();
            page.Console += (_, message) =>
            {
                if (message.Type == "error")
                {
                    errors.Add(message.Text);
                }
            };
            page.PageError += (_, error) => errors.Add(error);

            foreach (var screen in user)
            {
                var path = await screen.Path(app);
                foreach (var (width, height) in Viewports)
                {
                    errors.Clear();
                    await page.SetViewportSizeAsync(width, height);
                    await page.GotoAsync(path);
                    await Assertions.Expect(page.Locator("[data-interactive=true]")).ToBeVisibleAsync(new() { Timeout = 60_000 });
                    var where = $"{screen.Name} ({path}) at {width} px as {user.Key}";
                    try
                    {
                        await Assertions.Expect(page.Locator(screen.PrimaryAction).First).ToBeVisibleAsync(new() { Timeout = 15_000 });
                    }
                    catch (PlaywrightException)
                    {
                        failures.Add($"{where}: the primary action {screen.PrimaryAction} is not visible");
                    }

                    var overflow = await page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - document.documentElement.clientWidth");
                    if (overflow > 1)
                    {
                        failures.Add($"{where}: the page scrolls sideways by {overflow.ToString(CultureInfo.InvariantCulture)} px");
                    }

                    if (errors.Count > 0)
                    {
                        failures.Add($"{where}: console errors: {string.Join(" | ", errors)}");
                    }

                    await page.ScreenshotAsync(new PageScreenshotOptions
                    {
                        Path = Path.Combine(app.ArtifactsDirectory, $"layout-{Slug(screen.Name)}-{width.ToString(CultureInfo.InvariantCulture)}.png"),
                    });
                }
            }

            await page.Context.CloseAsync();
        }

        failures.ShouldBeEmpty();
    }

    private static async Task<string> IdAsync(E2EEnvironment app, string sql)
    {
        var id = await app.ScalarAsync<long?>(sql);
        id.ShouldNotBeNull($"the demo data has the record the layout check opens: {sql}");
        return id.Value.ToString(CultureInfo.InvariantCulture);
    }

    private async Task<IPage> SignInAsync(string user)
    {
        var context = await app.Browser.NewContextAsync(new BrowserNewContextOptions
        {
            IgnoreHTTPSErrors = true,
            BaseURL = app.BaseAddress.ToString(),
            ViewportSize = new ViewportSize { Width = 1280, Height = 800 },
        });
        var page = await context.NewPageAsync();
        await page.GotoAsync("/login");
        await Assertions.Expect(page.Locator("[data-interactive=true]")).ToBeVisibleAsync(new() { Timeout = 60_000 });
        await page.Locator("input[autocomplete=username]").FillAsync(user);
        await page.Locator("input[autocomplete=current-password]").FillAsync(app.DemoPassword);
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign in" }).ClickAsync();
        await Assertions.Expect(page.Locator("input[autocomplete=username]")).ToHaveCountAsync(0, new() { Timeout = 30_000 });
        return page;
    }

    private static string Slug(string name) => name.Replace(' ', '-');

    private sealed record Screen(string User, string Name, Func<E2EEnvironment, Task<string>> Path, string PrimaryAction);
}
