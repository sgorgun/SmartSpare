using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace SmartSpare.E2E;

/// <summary>
/// Scenario A of STAGE_7_PLAN 7 (PR 7s2): rights come only from the organisation (ADR 0026), and a change reaches a
/// running session within the check interval. Two real people, three widths, never the Superadministrator:
/// <list type="number">
/// <item>the PNV keeper is signed in on a phone;</item>
/// <item>the administrator, on a desktop, moves the keeper's employee record to the brand-manager position and makes them
/// the manager of a brand on the responsibilities page (brand assignments moved there from the brand page in #210);</item>
/// <item>on a tablet, the administrator sees both rights with their origin on the users page;</item>
/// <item>the change rotates the keeper's security stamp, so the open session ends within the check interval (plan 1.4:
/// "rebuilds the claims or ends the session"); signed in again, the session carries the role and the brand
/// (Identity's projection of Inventory's assignment);</item>
/// <item>the administrator archives the employee: the keeper's phone is signed out within the check interval, and a new
/// sign-in is refused at once.</item>
/// </list>
/// </summary>
[Trait("Category", "E2E")]
[Collection(E2EGroup.Name)]
public sealed partial class RightsScenarioTest(E2EEnvironment app)
{
    private const string Administrator = "admin.smartspare";
    private const string Employee = "lukas.vaitkus";   // E0007, keeper of PNV; no other E2E test signs in as him
    private const string EmployeeCode = "E0007";
    private const string EmployeeName = "Lukas Vaitkus";
    private const string BrandManagerPosition = "Brand manager";

    [Fact]
    public async Task A_position_and_a_brand_assignment_reach_the_users_session_and_leaving_signs_them_out()
    {
        var brand = await app.ScalarAsync<string>(
            "SELECT code FROM catalog.brand WHERE NOT is_archived AND code NOT IN ('JD', 'VAD', 'CLAAS', 'LEMKEN', 'FENDT', 'MF', 'CASE', 'NH') ORDER BY code LIMIT 1")
            ?? "VAD";
        var brandId = await app.ScalarAsync<short>("SELECT id FROM catalog.brand WHERE code = @code", ("code", brand));
        var employeeId = await app.ScalarAsync<Guid>("SELECT id FROM iam.employee WHERE code = @code", ("code", EmployeeCode));

        // 1. The keeper on a phone, before any change: no brand, no brand-manager role.
        var keeper = await SignInAsync(Employee, "/procurement/receipts", 390, 844);
        var before = await MeAsync(keeper);
        before.Roles.ShouldNotContain("BRAND_MANAGER");
        before.BrandIds.ShouldNotContain(brandId);

        // 2. The administrator on a desktop: the brand-manager position, then the brand on the responsibilities page.
        var admin = await SignInAsync(Administrator, "/admin/employees", 1280, 800);
        await admin.Locator("input[inputmode=search]").FillAsync(EmployeeCode);
        var row = admin.Locator("[data-testid=employees-grid] tbody tr.mud-table-row").Filter(new() { HasText = EmployeeName });
        await Assertions.Expect(row).ToHaveCountAsync(1, new() { Timeout = 15_000 });
        await row.Locator("[data-testid=edit-employee]").ClickAsync();
        await admin.Locator("[data-testid=employee-position]").ClickAsync();
        await admin.Locator(".mud-popover-open .mud-list-item").Filter(new() { HasTextRegex = ExactText(BrandManagerPosition) }).First.ClickAsync();
        await admin.Locator("[data-testid=save-employee]").ClickAsync();
        await Assertions.Expect(row).ToContainTextAsync(BrandManagerPosition, new() { Timeout = 15_000 });
        await admin.ScreenshotAsync(new PageScreenshotOptions { Path = Artifact("rights-1-position-desktop.png"), FullPage = true });

        await admin.GotoAsync("/admin/responsibilities");
        await WaitUntilInteractiveAsync(admin);
        await admin.Locator("[data-testid=brand-records] .mud-list-item").Filter(new() { HasText = brand + " ·" }).First.ClickAsync(new() { Timeout = 15_000 });
        var employeePicker = admin.Locator("input[data-testid=responsible-employee], [data-testid=responsible-employee] input");
        await employeePicker.ClickAsync();
        await employeePicker.FillAsync("Vaitkus");
        await admin.Locator(".mud-popover-open .mud-list-item").Filter(new() { HasText = EmployeeName }).First.ClickAsync(new() { Timeout = 15_000 });
        await admin.Locator("[data-testid=responsible-role]").ClickAsync();
        await admin.Locator(".mud-popover-open .mud-list-item").Filter(new() { HasText = BrandManagerPosition }).First.ClickAsync();
        await admin.Locator("[data-testid=add-responsible]").ClickAsync();
        await admin.Locator("[data-testid=save-responsibles]").ClickAsync();
        await Assertions.Expect(admin.Locator("[data-testid=responsibles-list]")).ToContainTextAsync(EmployeeName, new() { Timeout = 15_000 });
        await admin.ScreenshotAsync(new PageScreenshotOptions { Path = Artifact("rights-2-brand-desktop.png"), FullPage = true });

        // The assignment is Inventory's; Identity derives rights only from its projection (ResponsibilitiesChanged).
        await EventuallyAsync(
            async () => await app.ScalarAsync<long>(
                "SELECT count(*) FROM iam.employee_responsibility WHERE record_kind = 'brand' AND employee_id = @employee AND record_id = @brand",
                ("employee", employeeId), ("brand", brandId)) == 1,
            "Identity's projection holds the brand assignment made in Inventory");

        // 3. The administrator on a tablet: both rights on the users page, each with its origin.
        var review = await SignInAsync(Administrator, "/admin/users", 820, 1180);
        await review.Locator("input[inputmode=search]").FillAsync(Employee);
        var users = review.Locator("[data-testid=users-grid] tbody tr.mud-table-row");
        await Assertions.Expect(users).ToHaveCountAsync(1, new() { Timeout = 15_000 });   // the search has run (debounced)
        var rights = users.Filter(new() { HasText = Employee }).Locator("[data-testid=user-rights]");
        await Assertions.Expect(rights).ToContainTextAsync($"position {BrandManagerPosition}", new() { Timeout = 15_000 });
        await Assertions.Expect(rights).ToContainTextAsync($"Brand {brand}: from");
        await review.ScreenshotAsync(new PageScreenshotOptions { Path = Artifact("rights-3-effective-tablet.png"), FullPage = true });

        // 4. The change rotated the stamp: the keeper's open session ends within the check interval, and the next sign-in
        //    carries the new rights.
        await EventuallyAsync(async () => !(await MeAsync(keeper)).IsAuthenticated, "the keeper's old session is ended by the rights change");
        await keeper.Context.CloseAsync();
        keeper = await SignInAsync(Employee, "/procurement/orders", 390, 844);
        var after = await MeAsync(keeper);
        after.Roles.ShouldContain("BRAND_MANAGER");
        after.BrandIds.ShouldContain(brandId);
        await keeper.ScreenshotAsync(new PageScreenshotOptions { Path = Artifact("rights-4-new-rights-phone.png"), FullPage = true });

        // 5. The administrator archives the employee; the keeper's phone is signed out within the check interval.
        await admin.GotoAsync("/admin/employees");
        await WaitUntilInteractiveAsync(admin);
        await admin.Locator("input[inputmode=search]").FillAsync(EmployeeCode);
        await Assertions.Expect(row).ToHaveCountAsync(1, new() { Timeout = 15_000 });
        await row.Locator("[data-testid=leave-employee]").ClickAsync();
        await admin.Locator("[data-testid=confirm-leave]").ClickAsync();
        await Assertions.Expect(admin.Locator("[data-testid=leave-form]")).ToHaveCountAsync(0, new() { Timeout = 15_000 });
        var leftAt = DateTime.UtcNow;

        await EventuallyAsync(async () => !(await MeAsync(keeper)).IsAuthenticated, "the keeper's session is ended");
        (DateTime.UtcNow - leftAt).ShouldBeLessThan(E2EEnvironment.SessionCheckInterval * 3, "signed out within the check interval");
        await keeper.GotoAsync("/procurement/orders");
        await Assertions.Expect(keeper).ToHaveURLAsync(LoginUrl(), new() { Timeout = 30_000 });
        await WaitUntilInteractiveAsync(keeper);
        await keeper.Locator("input[autocomplete=username]").FillAsync(Employee);
        await keeper.Locator("input[autocomplete=current-password]").FillAsync(app.DemoPassword);
        await keeper.GetByRole(AriaRole.Button, new() { Name = "Sign in" }).ClickAsync();
        await Assertions.Expect(keeper.GetByRole(AriaRole.Alert)).ToBeVisibleAsync(new() { Timeout = 15_000 });
        await Assertions.Expect(keeper).ToHaveURLAsync(LoginUrl());
        (await MeAsync(keeper)).IsAuthenticated.ShouldBeFalse("sign-in is refused at once for an employee who left");
        await keeper.ScreenshotAsync(new PageScreenshotOptions { Path = Artifact("rights-5-refused-phone.png"), FullPage = true });
        (await app.ScalarAsync<bool>("SELECT left_on IS NOT NULL AND is_archived FROM iam.employee WHERE id = @id", ("id", employeeId)))
            .ShouldBeTrue("Identity records the leaving");
    }

    private static async Task<Me> MeAsync(IPage page)
    {
        var response = await page.Context.APIRequest.GetAsync("/bff/me");
        using var document = JsonDocument.Parse(await response.TextAsync());
        var root = document.RootElement;
        return new Me(
            root.GetProperty("isAuthenticated").GetBoolean(),
            [.. root.GetProperty("roles").EnumerateArray().Select(r => r.GetString()!)],
            [.. root.GetProperty("brandIds").EnumerateArray().Select(b => b.GetInt16())]);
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

            await Task.Delay(500);
        }
    }

    private static Task WaitUntilInteractiveAsync(IPage page) =>
        Assertions.Expect(page.Locator("[data-interactive=true]")).ToBeVisibleAsync(new() { Timeout = 60_000 });

    private string Artifact(string name) => Path.Combine(app.ArtifactsDirectory, name);

    private static Regex ExactText(string text) => new("^\\s*" + Regex.Escape(text) + "\\s*$");

    private sealed record Me(bool IsAuthenticated, IReadOnlyList<string> Roles, IReadOnlyList<short> BrandIds);

    [GeneratedRegex("/login")]
    private static partial Regex LoginUrl();
}
