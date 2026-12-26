using Microsoft.Playwright;

namespace SmartSpare.E2E;

/// <summary>Signing in and opening a page, shared by the browser tests that need nothing special of either.</summary>
internal static class BrowserPages
{
    public static async Task<IPage> NewPageAsync(this E2EEnvironment app, int width, int height)
    {
        var context = await app.Browser.NewContextAsync(new BrowserNewContextOptions
        {
            IgnoreHTTPSErrors = true,
            BaseURL = app.BaseAddress.ToString(),
            ViewportSize = new ViewportSize { Width = width, Height = height },
        });
        return await context.NewPageAsync();
    }

    public static async Task<IPage> SignInAsync(this E2EEnvironment app, string user, int width, int height)
    {
        var page = await app.NewPageAsync(width, height);
        await page.OpenAsync("/login");
        await page.Locator("input[autocomplete=username]").FillAsync(user);
        await page.Locator("input[autocomplete=current-password]").FillAsync(app.DemoPassword);
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign in" }).ClickAsync();
        await Assertions.Expect(page.Locator("input[autocomplete=username]")).ToHaveCountAsync(0, new() { Timeout = 30_000 });
        return page;
    }

    /// <summary>Opens the address as a person types it (or presses F5) and waits until WebAssembly runs.</summary>
    public static async Task<IResponse> OpenAsync(this IPage page, string address)
    {
        var response = await page.GotoAsync(address);
        await Assertions.Expect(page.Locator("[data-interactive=true]")).ToBeVisibleAsync(new() { Timeout = 60_000 });
        return response.ShouldNotBeNull();
    }
}
