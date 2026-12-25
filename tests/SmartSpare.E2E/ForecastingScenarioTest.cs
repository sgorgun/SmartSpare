using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace SmartSpare.E2E;

/// <summary>
/// Scenario D (STAGE_8_PLAN 9, 14.17: three people, three widths) on the T001 demo data:
/// <list type="number">
/// <item>the planner (820 px, tablet) asks for a forecast run with "Run now" and sees it listed;</item>
/// <item>the brand manager of CP-4821 (1280 px, desktop) opens its open transfer recommendation, explains the calculation and
/// accepts it; Inventory creates and approves the transfer through the event flow and the donor holds the stock firmly;</item>
/// <item>the KLP keeper (390 px, phone) opens the approved transfer and dispatches it;</item>
/// <item>the scenario ends in Inventory: the transfer is dispatched and its reservation at KLP was firm before.</item>
/// </list>
/// The CP-4821 proposal is prepared by SQL on the planner's run, after it succeeds, as that run would propose it (the run
/// supersedes the open proposals of earlier runs, and the demo's own UC01 transfer is already decided by T002).
/// </summary>
[Trait("Category", "E2E")]
[Collection(E2EGroup.Name)]
public sealed partial class ForecastingScenarioTest(E2EEnvironment app)
{
    private const string Planner = "ignas.zukauskas";
    private const string BrandManager = "tomas.radzevicius";
    private const string Keeper = "egle.stankeviciute";

    [Fact]
    public async Task A_planner_runs_the_forecast_a_brand_manager_accepts_the_explained_transfer_and_the_keeper_dispatches_it()
    {
        var before = await app.ScalarAsync<long>("SELECT coalesce(max(id), 0) FROM forecast.forecast_run");

        // 1. The planner, on a tablet, asks for a run.
        var planner = await SignInAsync(Planner, "/forecasting", 820, 1180);
        await planner.Locator("[data-testid=run-now]").ClickAsync();
        await Assertions.Expect(planner.Locator("[data-testid=forecasting-notice]")).ToContainTextAsync("was requested", new() { Timeout = 15_000 });
        await Assertions.Expect(planner.Locator("[data-testid=forecast-runs]")).ToContainTextAsync("#", new() { Timeout = 15_000 });
        await planner.ScreenshotAsync(new PageScreenshotOptions { Path = Artifact("forecasting-1-run.png"), FullPage = true });

        // The run succeeds on the demo's models and supersedes the open proposals of earlier runs for what it plans, so the
        // scenario's proposal is prepared on it, after it, as that run would have proposed it.
        await EventuallyAsync(
            async () => await app.ScalarAsync<long>("SELECT count(*) FROM forecast.forecast_run WHERE id > @b AND status = 'succeeded'", ("b", before)) > 0,
            "the planner's run succeeded");

        var recommendation = await app.ScalarAsync<long>(
            """
            INSERT INTO forecast.recommendation (forecast_run_id, kind, warehouse_id, part_id, donor_warehouse_id, base_demand_qty, maintenance_demand_qty,
                lead_time_buffer_qty, safety_stock_qty, available_qty, in_transit_qty, net_position_qty, recommended_qty, estimated_cost_eur, alternative_cost_eur)
            SELECT (SELECT max(id) FROM forecast.forecast_run WHERE status = 'succeeded'), 'transfer', t.id, p.id, f.id, 1, 1, 0.5, 0.5, 1, 0, -2, 2, 45, 280
            FROM inventory.warehouse f, inventory.warehouse t, catalog.part p
            WHERE f.code = 'KLP' AND t.code = 'PNV' AND p.oem_part_number = 'CP-4821'
            RETURNING id
            """);

        // 2. The brand manager, at a desk, explains and accepts the transfer of CP-4821.
        var manager = await SignInAsync(BrandManager, "/forecasting/recommendations", 1280, 800);
        var card = manager.Locator($"[data-testid=recommendation-{recommendation}]");
        await Assertions.Expect(card).ToContainTextAsync("CP-4821", new() { Timeout = 15_000 });
        foreach (var driver in new[] { "a", "b", "c", "d" })
        {
            await Assertions.Expect(card.Locator($"[data-testid=driver-{driver}]")).ToBeVisibleAsync();
        }

        await manager.Locator($"[data-testid=explain-{recommendation}]").ClickAsync();
        await Assertions.Expect(manager.Locator($"[data-testid=explanation-{recommendation}]")).ToContainTextAsync("Requirement", new() { Timeout = 15_000 });
        await manager.ScreenshotAsync(new PageScreenshotOptions { Path = Artifact("forecasting-2-explained.png"), FullPage = true });
        await manager.Locator($"[data-testid=accept-{recommendation}]").ClickAsync();
        await Assertions.Expect(manager.Locator("[data-testid=recommendations-notice]")).ToContainTextAsync("accepted", new() { Timeout = 15_000 });

        await EventuallyAsync(
            async () => await app.ScalarAsync<long>("SELECT coalesce(transfer_order_id, 0) FROM forecast.recommendation WHERE id = @r", ("r", recommendation)) > 0,
            "Inventory approved the transfer and Forecasting linked it");
        var order = await app.ScalarAsync<long>("SELECT transfer_order_id FROM forecast.recommendation WHERE id = @r", ("r", recommendation));
        (await app.ScalarAsync<string>(
                """
                SELECT r.status::text FROM inventory.stock_reservation r
                JOIN inventory.transfer_order_line l ON l.id = r.transfer_order_line_id
                JOIN inventory.warehouse w ON w.id = r.warehouse_id
                WHERE l.transfer_order_id = @o AND w.code = 'KLP'
                """,
                ("o", order)))
            .ShouldBe("firm", "the donor holds the stock of the accepted transfer");

        // 3. The KLP keeper, on a phone, dispatches it.
        var keeper = await SignInAsync(Keeper, $"/inventory/transfers/{order}", 390, 844);
        await Assertions.Expect(keeper.Locator("[data-testid=transfer-status]")).ToContainTextAsync("Approved", new() { Timeout = 15_000 });
        await keeper.Locator("[data-testid=action-dispatch]").ClickAsync();
        await keeper.Locator("[data-testid=confirm]").ClickAsync();
        await Assertions.Expect(keeper.Locator("[data-testid=transfer-status]")).ToContainTextAsync("Dispatched", new() { Timeout = 15_000 });
        await keeper.ScreenshotAsync(new PageScreenshotOptions { Path = Artifact("forecasting-3-dispatched.png"), FullPage = true });

        // 4. The effect in Inventory.
        (await app.ScalarAsync<string>("SELECT status::text FROM inventory.transfer_order WHERE id = @o AND recommendation_id = @r", ("o", order), ("r", recommendation)))
            .ShouldBe("dispatched");
    }

    /// <summary>
    /// #657 (three people, three widths): the planner at a desk filters by supplier and accepts everything that matches; the
    /// brand manager on a phone chooses two cards and accepts them with the keyboard alone; a card that changed meanwhile is
    /// refused and named; both see "await fulfilment", and
    /// Procurement then has the lines on a draft order, which the planner's colleague opens on a tablet.
    /// </summary>
    [Fact]
    public async Task Purchases_are_accepted_in_batches_at_a_desk_and_on_a_phone_and_become_draft_orders()
    {
        var supplier = await app.ScalarAsync<string>(
            """
            INSERT INTO procurement.supplier (code, name, country_code, default_lead_time_days) VALUES ('E2E-BATCH', 'E2E batch supplier', 'DE', 14);
            INSERT INTO procurement.supplier_part (supplier_id, part_id, supplier_part_number, moq, pack_size, lead_time_days, is_preferred)
            SELECT s.id, p.part_id, 'E2E-' || p.part_id, 1, 1, 14, false
            FROM procurement.supplier s,
                 (SELECT f.part_id FROM forecast.part_snapshot f JOIN procurement.part_snapshot c ON c.part_id = f.part_id AND c.is_active
                  WHERE f.brand_code = 'CLAAS' AND f.oem_part_number <> 'CP-4821' ORDER BY f.part_id LIMIT 5) p
            WHERE s.code = 'E2E-BATCH';
            INSERT INTO procurement.supplier_price (supplier_part_id, valid_from, unit_price, currency_code)
            SELECT sp.id, current_date - 1, 5, 'EUR' FROM procurement.supplier_part sp JOIN procurement.supplier s ON s.id = sp.supplier_id WHERE s.code = 'E2E-BATCH';
            INSERT INTO forecast.recommendation (forecast_run_id, kind, warehouse_id, part_id, supplier_id, base_demand_qty, maintenance_demand_qty,
                lead_time_buffer_qty, safety_stock_qty, available_qty, in_transit_qty, net_position_qty, recommended_qty, estimated_cost_eur)
            SELECT (SELECT max(id) FROM forecast.forecast_run WHERE status = 'succeeded'), 'purchase', w.id, sp.part_id, sp.supplier_id, 2, 0, 0, 0, 0, 0, -2, 2,
                   CASE WHEN row_number() OVER (ORDER BY sp.part_id) = 5 THEN NULL ELSE 10 END
            FROM procurement.supplier_part sp JOIN procurement.supplier s ON s.id = sp.supplier_id, inventory.warehouse w
            WHERE s.code = 'E2E-BATCH' AND w.code = 'PNV' ORDER BY sp.part_id;
            SELECT code FROM procurement.supplier WHERE code = 'E2E-BATCH';
            """);
        var cards = new List<long>();
        for (var n = 0; n < 5; n++)
        {
            cards.Add(await app.ScalarAsync<long>(
                "SELECT r.id FROM forecast.recommendation r JOIN procurement.supplier s ON s.id = r.supplier_id WHERE s.code = @s ORDER BY r.part_id OFFSET @n LIMIT 1", ("s", supplier!), ("n", n)));
        }

        // 1. The brand manager, on a phone, chooses two cards and accepts them with the keyboard; one changes meanwhile.
        var phone = await SignInAsync(BrandManager, "/forecasting/recommendations", 390, 844);
        foreach (var card in cards.Take(2))
        {
            var box = phone.Locator($"[data-testid=recommendation-{card}] input[type=checkbox]");
            await Assertions.Expect(box).ToBeEnabledAsync(new() { Timeout = 15_000 });
            await box.FocusAsync();
            await phone.Keyboard.PressAsync("Space");
        }

        await phone.Locator("[data-testid=batch-accept-selected]").FocusAsync();
        await phone.Keyboard.PressAsync("Enter");
        var dialog = phone.GetByRole(AriaRole.Dialog, new() { Name = "Accept these purchases?" });
        await Assertions.Expect(dialog).ToContainTextAsync("Purchases: 2");
        for (var i = 0; i < 6; i++)
        {
            await phone.Keyboard.PressAsync("Tab");
            (await phone.EvaluateAsync<bool>("() => !!document.activeElement.closest('.mud-dialog-container, [role=dialog]')")).ShouldBeTrue("the focus stays in the dialog");
        }

        (await phone.EvaluateAsync<bool>("() => document.documentElement.scrollWidth <= window.innerWidth")).ShouldBeTrue("no horizontal scroll at 390 px");
        await phone.ScreenshotAsync(new PageScreenshotOptions { Path = Artifact("batch-1-phone-confirm.png") });
        await phone.Keyboard.PressAsync("Escape");
        await Assertions.Expect(dialog).ToHaveCountAsync(0);
        await phone.Locator("[data-testid=batch-accept-selected]").FocusAsync();
        await phone.Keyboard.PressAsync("Enter");
        await Assertions.Expect(phone.Locator("[data-testid=batch-confirm]")).ToBeEnabledAsync();
        await ChangeAsync(cards[1]);
        await phone.Locator("[data-testid=batch-confirm]").FocusAsync();
        await phone.Keyboard.PressAsync("Enter");
        await Assertions.Expect(phone.Locator("[data-testid=batch-result]")).ToContainTextAsync("1 of 2 purchases accepted", new() { Timeout = 15_000 });
        await Assertions.Expect(phone.Locator("[data-testid=batch-result]")).ToContainTextAsync("await fulfilment");
        await Assertions.Expect(phone.Locator("[data-testid=batch-refused] li")).ToHaveCountAsync(1);
        await Assertions.Expect(phone.Locator("[data-testid=batch-refused]")).ToContainTextAsync("changed by someone else");
        await phone.ScreenshotAsync(new PageScreenshotOptions { Path = Artifact("batch-2-phone-result.png") });

        // 2. The planner, at a desk, filters by the supplier and accepts everything that matches.
        var desk = await SignInAsync(Planner, "/forecasting/recommendations", 1280, 800);
        var picker = desk.Locator("input[data-testid=recommendation-supplier], [data-testid=recommendation-supplier] input").First;
        await picker.ClickAsync();
        await picker.FillAsync(supplier!);
        await desk.Locator(".mud-popover-open .mud-list-item", new() { HasText = supplier }).First.ClickAsync();
        await Assertions.Expect(desk.Locator("[data-testid=recommendations-total]")).ToContainTextAsync("4 shown of 4 that match", new() { Timeout = 15_000 });
        await desk.Locator("[data-testid=batch-accept-matching]").ClickAsync();
        await Assertions.Expect(desk.Locator("[data-testid=batch-lines]")).ToContainTextAsync("Purchases: 3", new() { Timeout = 15_000 });
        await Assertions.Expect(desk.Locator("[data-testid=batch-total]")).ToContainTextAsync("EUR 30.00");
        await Assertions.Expect(desk.Locator("[data-testid=batch-left-out]")).ToContainTextAsync("no known price in EUR: 1");
        await desk.ScreenshotAsync(new PageScreenshotOptions { Path = Artifact("batch-3-desk-confirm.png") });
        await ChangeAsync(cards[3]);
        await desk.Locator("[data-testid=batch-confirm]").ClickAsync();
        await Assertions.Expect(desk.Locator("[data-testid=batch-result]")).ToContainTextAsync("2 of 3 purchases accepted", new() { Timeout = 15_000 });
        await Assertions.Expect(desk.Locator("[data-testid=batch-refused] li")).ToHaveCountAsync(1);
        await desk.ScreenshotAsync(new PageScreenshotOptions { Path = Artifact("batch-4-desk-result.png") });
        await desk.Locator("[data-testid=batch-close]").ClickAsync();
        await Assertions.Expect(desk.Locator("[data-testid=recommendations-total]")).ToContainTextAsync("2 shown of 2 that match", new() { Timeout = 15_000 });

        // 3. The effect in Procurement: one draft order with the three lines, opened on a tablet.
        await EventuallyAsync(
            async () => await app.ScalarAsync<long>(
                "SELECT count(*) FROM forecast.recommendation r JOIN procurement.supplier s ON s.id = r.supplier_id WHERE s.code = @s AND r.purchase_order_id IS NOT NULL", ("s", supplier!)) == 3,
            "Procurement put the three accepted purchases on a draft order");
        var order = await app.ScalarAsync<long>(
            "SELECT min(o.id) FROM procurement.purchase_order o JOIN procurement.supplier s ON s.id = o.supplier_id WHERE s.code = @s AND o.status = 'draft'", ("s", supplier!));
        (await app.ScalarAsync<long>("SELECT count(*) FROM procurement.purchase_order_line WHERE purchase_order_id = @o", ("o", order))).ShouldBe(3);
        var tablet = await SignInAsync("rasa.kazlauskiene", $"/procurement/orders/{order}", 820, 1180);
        await Assertions.Expect(tablet.GetByText("E2E batch supplier").First).ToBeVisibleAsync(new() { Timeout = 15_000 });
    }

    /// <summary>Another user's change of a recommendation: its version is a new one.</summary>
    private Task<long> ChangeAsync(long recommendation) =>
        app.ScalarAsync<long>("UPDATE forecast.recommendation SET estimated_cost_eur = estimated_cost_eur WHERE id = @r RETURNING id", ("r", recommendation));

    private string Artifact(string name)
    {
        Directory.CreateDirectory(app.ArtifactsDirectory);
        return Path.Combine(app.ArtifactsDirectory, name);
    }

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
        await Assertions.Expect(page).ToHaveURLAsync(new Regex(Regex.Escape(path) + "$"), new() { Timeout = 30_000 });
        await WaitUntilInteractiveAsync(page);
        return page;
    }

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

    [GeneratedRegex("/login")]
    private static partial Regex LoginUrl();
}
