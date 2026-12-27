using Microsoft.Playwright;

namespace SmartSpare.E2E;

/// <summary>
/// Edit, New and History of a lower row (#662): the panel above the list opens in view with the focus on its heading, and
/// Save and Cancel lead back to the row's button, on a phone and on a desktop.
/// </summary>
[Trait("Category", "E2E")]
[Collection(E2EGroup.Name)]
public sealed class PanelFocusTest(E2EEnvironment app)
{
    [Theory]
    [InlineData(390, 844)]
    [InlineData(1280, 800)]
    public async Task The_shared_catalogue_opens_its_panels_in_view_and_returns_to_the_row(int width, int height)
    {
        var page = await app.SignInAsync("ignas.zukauskas", width, height);
        await page.EmulateMediaAsync(new() { ReducedMotion = ReducedMotion.Reduce });
        await page.OpenAsync("/inventory");
        var edit = page.Locator("[data-testid=catalog-edit]").Last;
        var editId = await IdAsync(edit);

        await edit.ClickAsync();
        await ShouldBeInViewWithFocusAsync(page, "[data-testid=catalog-editor]");
        await page.Locator("[data-testid=catalog-cancel]").ClickAsync();
        await ShouldBeBackAtAsync(page, editId);

        // Saving loads the list again; the row is found by its record, not by its place.
        await page.Locator("#" + editId).ClickAsync();
        await ShouldBeInViewWithFocusAsync(page, "[data-testid=catalog-editor]");
        await page.Locator("[data-testid=catalog-save]").ClickAsync();
        await Assertions.Expect(page.Locator("[data-testid=catalog-editor]")).ToHaveCountAsync(0);
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
        await ShouldBeBackAtAsync(page, editId);

        var history = page.Locator("[data-testid=catalog-history]").Last;
        var historyId = await IdAsync(history);
        await history.ClickAsync();
        await ShouldBeInViewWithFocusAsync(page, "[data-testid=history-panel]");
        await page.Locator("#" + historyId).ClickAsync();
        await Assertions.Expect(page.Locator("[data-testid=history-panel]")).ToHaveCountAsync(0);

        await page.Locator("[data-testid=catalog-new]").ClickAsync();
        await ShouldBeInViewWithFocusAsync(page, "[data-testid=catalog-editor]");
        await page.Context.CloseAsync();
    }

    [Theory]
    [InlineData(390, 844)]
    [InlineData(1280, 800)]
    public async Task Employees_opens_each_form_in_view_and_returns_to_the_row(int width, int height)
    {
        var page = await app.SignInAsync("admin.smartspare", width, height);
        await page.OpenAsync("/admin/employees");
        foreach (var (button, form) in new[] { ("edit-employee", "employee-form"), ("create-account", "account-form"), ("leave-employee", "leave-form") })
        {
            var opener = page.Locator($"[data-testid={button}]").Last;
            var id = await IdAsync(opener);
            await opener.ClickAsync();
            await ShouldBeInViewWithFocusAsync(page, $"[data-testid={form}]");
            await page.Locator($"[data-testid={form}] button").Last.ClickAsync();
            await ShouldBeBackAtAsync(page, id);
        }

        await page.Context.CloseAsync();
    }

    /// <summary>The history of an order is always on its page: opening the page must not jump to it.</summary>
    [Theory]
    [InlineData(390, 844)]
    [InlineData(1280, 800)]
    public async Task A_purchase_order_opens_at_its_top_although_its_history_is_always_shown(int width, int height)
    {
        var page = await app.SignInAsync("ignas.zukauskas", width, height);
        await page.OpenAsync("/procurement/orders");
        await page.Locator("a[href*='procurement/orders/'][aria-label]").First.ClickAsync();
        await Assertions.Expect(page.Locator("[data-testid=history-entry]").First).ToBeAttachedAsync(new() { Timeout = 30_000 });
        await page.WaitForTimeoutAsync(500);

        (await page.EvaluateAsync<double>("() => window.scrollY")).ShouldBe(0);
        (await page.EvaluateAsync<bool>("() => !!document.activeElement.closest('[data-testid=history-panel]')")).ShouldBeFalse();
        await page.Context.CloseAsync();
    }

    private static async Task<string> IdAsync(ILocator button)
    {
        await Assertions.Expect(button).ToBeVisibleAsync(new() { Timeout = 30_000 });
        return (await button.GetAttributeAsync("id")).ShouldNotBeNull();
    }

    private static async Task ShouldBeInViewWithFocusAsync(IPage page, string panel)
    {
        var heading = page.Locator($"{panel} .panel-heading");
        await Assertions.Expect(heading).ToBeFocusedAsync();
        await Assertions.Expect(heading).ToBeInViewportAsync(new() { Ratio = 1 });
        (await heading.BoundingBoxAsync())!.Y.ShouldBeGreaterThanOrEqualTo(56, $"{panel}: the heading is below the app bar");
    }

    private static async Task ShouldBeBackAtAsync(IPage page, string id)
    {
        await Assertions.Expect(page.Locator("#" + id)).ToBeFocusedAsync();
        await Assertions.Expect(page.Locator("#" + id)).ToBeInViewportAsync(new() { Ratio = 1 });
    }
}
