using Microsoft.Playwright;

namespace SmartSpare.E2E;

/// <summary>
/// The code split in a real browser (ADR 0037): after sign-in the home page has downloaded no area's assembly; opening
/// Inventory from the menu downloads Inventory's and no other; a deep link to a Fleet page downloads Fleet's and renders
/// the page.
/// </summary>
[Trait("Category", "E2E")]
[Collection(E2EGroup.Name)]
public sealed class CodeSplittingTest(E2EEnvironment app)
{
    private const string BrandManager = "tomas.radzevicius";

    private static readonly string[] Areas =
    [
        "SmartSpare.Web.Inventory", "SmartSpare.Web.Fleet", "SmartSpare.Web.Procurement", "SmartSpare.Web.Forecasting",
        "SmartSpare.Web.Reporting", "SmartSpare.Web.Audit", "SmartSpare.Web.Organisation",
    ];

    [Fact]
    public async Task An_areas_assembly_is_downloaded_on_its_first_route_and_not_at_start()
    {
        await using var context = await app.Browser.NewContextAsync(new BrowserNewContextOptions
        {
            IgnoreHTTPSErrors = true,
            BaseURL = app.BaseAddress.ToString(),
            ViewportSize = new ViewportSize { Width = 1280, Height = 800 },
        });
        var requested = new List<string>();
        context.Request += (_, request) =>
        {
            lock (requested)
            {
                requested.Add(request.Url);
            }
        };
        var page = await context.NewPageAsync();

        await page.GotoAsync("/login");
        await Interactive(page);
        await page.Locator("input[autocomplete=username]").FillAsync(BrandManager);
        await page.Locator("input[autocomplete=current-password]").FillAsync(app.DemoPassword);
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign in" }).ClickAsync();
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToHaveTextAsync($"Welcome, {BrandManager}");
        await Interactive(page);

        Downloaded(requested).ShouldBeEmpty("the shell, sign-in and home load without any area");

        await page.Locator(".mud-nav-link").Filter(new() { HasText = "Inventory" }).ClickAsync();
        await Assertions.Expect(page).ToHaveURLAsync(new Uri(app.BaseAddress, "/inventory").ToString());
        await Assertions.Expect(page).ToHaveTitleAsync("Inventory");

        Downloaded(requested).ShouldBe(["SmartSpare.Web.Inventory"], "only the area that was opened");

        var deepLink = await context.NewPageAsync();
        await deepLink.GotoAsync("/fleet/machines");
        await Interactive(deepLink);
        await Assertions.Expect(deepLink).ToHaveTitleAsync("Machines");

        Downloaded(requested).ShouldBe(["SmartSpare.Web.Fleet", "SmartSpare.Web.Inventory"], ignoreOrder: true, "a deep link loads its area");
    }

    private static List<string> Downloaded(List<string> requested)
    {
        lock (requested)
        {
            // The assembly itself (Webcil, .wasm). A build that is not published also fetches every assembly's .pdb at start
            // for the debugger, lazy ones included; production serves no .pdb.
            return [.. Areas.Where(area => requested.Any(url =>
                url.Contains("/_framework/" + area + ".", StringComparison.Ordinal)
                && new Uri(url).AbsolutePath.EndsWith(".wasm", StringComparison.Ordinal)))];
        }
    }

    private static Task Interactive(IPage page) =>
        Assertions.Expect(page.Locator("[data-interactive=true]")).ToBeVisibleAsync(new() { Timeout = 60_000 });
}
