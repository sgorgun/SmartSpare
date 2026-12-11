using Microsoft.Playwright;

namespace SmartSpare.E2E;

/// <summary>
/// The dark and light theme in a real browser (#587): a browser that prefers dark starts dark without a stored choice; the
/// toggle in the app bar switches to light, and the choice survives a reload.
/// </summary>
[Trait("Category", "E2E")]
[Collection(E2EGroup.Name)]
public sealed class ThemeToggleTest(E2EEnvironment app)
{
    private const string Planner = "ignas.zukauskas";

    [Fact]
    public async Task The_theme_follows_the_system_until_the_user_toggles_it_and_the_choice_is_kept()
    {
        await using var context = await app.Browser.NewContextAsync(new BrowserNewContextOptions
        {
            IgnoreHTTPSErrors = true,
            BaseURL = app.BaseAddress.ToString(),
            ViewportSize = new ViewportSize { Width = 1280, Height = 800 },
            ColorScheme = ColorScheme.Dark,
        });
        var page = await context.NewPageAsync();
        await page.GotoAsync("/login");
        await Interactive(page);
        await page.Locator("input[autocomplete=username]").FillAsync(Planner);
        await page.Locator("input[autocomplete=current-password]").FillAsync(app.DemoPassword);
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign in" }).ClickAsync();
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToHaveTextAsync($"Welcome, {Planner}");
        await Interactive(page);

        await Assertions.Expect(page.GetByTestId("theme-toggle")).ToHaveAttributeAsync("aria-label", "Switch to the light theme");
        await ExpectBackground(page, "#121212");   // the system prefers dark and nothing is stored

        await page.GetByTestId("theme-toggle").ClickAsync();
        await Assertions.Expect(page.GetByTestId("theme-toggle")).ToHaveAttributeAsync("aria-label", "Switch to the dark theme");
        await ExpectBackground(page, "#ffffff");

        await page.ReloadAsync();
        await Interactive(page);
        await Assertions.Expect(page.GetByTestId("theme-toggle")).ToHaveAttributeAsync("aria-label", "Switch to the dark theme");
        await ExpectBackground(page, "#ffffff");   // the choice is kept in the browser
    }

    /// <summary>Waits until the page's background colour is <paramref name="hex"/> (#rrggbb).</summary>
    private static async Task ExpectBackground(IPage page, string hex) =>
        await page.WaitForFunctionAsync(
            """
            expected => {
                const [r, g, b] = getComputedStyle(document.body).backgroundColor.match(/\d+/g).map(Number);
                return '#' + [r, g, b].map(v => v.toString(16).padStart(2, '0')).join('') === expected;
            }
            """, hex, new() { Timeout = 10_000 });

    private static Task Interactive(IPage page) =>
        Assertions.Expect(page.Locator("[data-interactive=true]")).ToBeVisibleAsync(new() { Timeout = 60_000 });
}
