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
