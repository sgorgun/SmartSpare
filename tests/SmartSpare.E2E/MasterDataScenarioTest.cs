using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Playwright;

namespace SmartSpare.E2E;

/// <summary>
/// Scenario C of STAGE_7_PLAN 7 (PR 7s3): one master-data mechanism for every catalogue (ADR 0025), shown on the
/// warehouses, whose copies live in three other modules. Two people, three widths, never the Superadministrator:
/// <list type="number">
/// <item>the inventory planner, on a desktop, imports a new hub from CSV: a dry run shows the preview, Apply writes it,
/// and Fleet's, Identity's and Procurement's warehouse copies receive it (WarehouseCatalogChanged);</item>
/// <item>the administrator, on a tablet, tries to archive Klaipėda and is refused with the reasons (stock, open documents),
/// then archives the new hub, and the copies mark it archived;</item>
/// <item>the planner, on a phone, restores it, and the copies mark it active again.</item>
/// </list>
/// </summary>
[Trait("Category", "E2E")]
[Collection(E2EGroup.Name)]
public sealed partial class MasterDataScenarioTest(E2EEnvironment app)
{
    private const string Planner = "ignas.zukauskas";
    private const string Administrator = "admin.smartspare";
    private const string Route = "/api/v1/inventory/warehouses";

    [Fact]
    public async Task A_hub_imported_from_csv_reaches_every_copy_cannot_be_archived_while_used_and_is_restored()
    {
        var code = "E" + string.Concat(Enumerable.Range(0, 5).Select(_ => (char)('A' + Random.Shared.Next(26))));

        // 1. The planner on a desktop: the template, a dry run of one new hub, then Apply.
        var planner = await SignInAsync(Planner, "/inventory/warehouses", 1280, 800);
        var template = await (await planner.Context.APIRequest.GetAsync(Route + "/csv/template")).TextAsync();
        var csv = Row(template, code);
        await planner.GetByText("CSV: template, export, import").ClickAsync();
        await planner.Locator("[data-testid=csv-file] input[type=file], input[type=file]").First.SetInputFilesAsync(new FilePayload
        {
            Name = "warehouses.csv",
            MimeType = "text/csv",
            Buffer = Encoding.UTF8.GetBytes(csv),
        });
        await Assertions.Expect(planner.Locator("[data-testid=csv-counts]")).ToContainTextAsync("1 rows: 1 new", new() { Timeout = 15_000 });
        // #586: the file's structure was checked in a .NET Web Worker under the host's CSP, not on the UI thread.
        await Assertions.Expect(planner.Locator("[data-testid=csv-local-check]")).ToContainTextAsync("in a background worker");
        (await WarehouseIdAsync(code)).ShouldBeNull("the preview is a dry run: nothing is written yet");
        await planner.ScreenshotAsync(new PageScreenshotOptions { Path = Artifact("md-1-preview-desktop.png"), FullPage = true });
        await planner.Locator("[data-testid=csv-apply]").ClickAsync();
        await EventuallyAsync(async () => await WarehouseIdAsync(code) is not null, "Apply writes the hub");
        var hubId = (await WarehouseIdAsync(code))!.Value;
        await EventuallyAsync(async () => await CopiesAsync(hubId, archived: false) == 3,
            "Fleet's, Identity's and Procurement's copies receive the new hub (WarehouseCatalogChanged)");

        // 2. The administrator on a tablet: Klaipėda is still used, so archiving it is refused with the reasons.
        var admin = await SignInAsync(Administrator, "/inventory/warehouses", 820, 1180);
        var klp = await RowAsync(admin, "KLP");
        await klp.Locator("[data-testid=catalog-archive]").ClickAsync();
        await klp.Locator("[data-testid=catalog-archive-yes]").ClickAsync();
        var blocked = admin.Locator("[data-testid=catalog-archive-blocked]");
        await Assertions.Expect(blocked).ToContainTextAsync("with stock on hand or reserved", new() { Timeout = 15_000 });
        await admin.ScreenshotAsync(new PageScreenshotOptions { Path = Artifact("md-2-archive-refused-tablet.png"), FullPage = true });
        (await app.ScalarAsync<bool>("SELECT is_archived FROM inventory.warehouse WHERE code = 'KLP'")).ShouldBeFalse("the refusal wrote nothing");

        // The new hub is used by nothing: archiving it goes through, and the copies follow.
        var hub = await RowAsync(admin, code);
        await hub.Locator("[data-testid=catalog-archive]").ClickAsync();
        await hub.Locator("[data-testid=catalog-archive-yes]").ClickAsync();
        await EventuallyAsync(async () => await app.ScalarAsync<bool>("SELECT is_archived FROM inventory.warehouse WHERE id = @id", ("id", hubId)), "the hub is archived");
        await EventuallyAsync(async () => await CopiesAsync(hubId, archived: true) == 3, "every copy marks the hub archived");

        // 3. The planner on a phone: the archived hub is restored, and the copies follow.
        var phone = await SignInAsync(Planner, "/inventory/warehouses", 390, 844);
        await phone.Locator("[data-testid=catalog-show-archived] input, input[data-testid=catalog-show-archived]").First.CheckAsync();
        var archived = await RowAsync(phone, code);
        await archived.Locator("[data-testid=catalog-restore]").ClickAsync();
        await EventuallyAsync(async () => !await app.ScalarAsync<bool>("SELECT is_archived FROM inventory.warehouse WHERE id = @id", ("id", hubId)), "the hub is restored");
        await EventuallyAsync(async () => await CopiesAsync(hubId, archived: false) == 3, "every copy marks the hub active again");
        await phone.ScreenshotAsync(new PageScreenshotOptions { Path = Artifact("md-3-restored-phone.png"), FullPage = true });
    }

    /// <summary>The template's header and one new hub, in the template's column order.</summary>
    private static string Row(string template, string code)
    {
        var header = template.Split('\n')[0].Trim().TrimStart('﻿');
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["code"] = code,
            ["name"] = "E2E hub " + code,
            ["city"] = "Šiauliai",
            ["address"] = "Tilžės g. 1",
            ["is_central_hub"] = "no",
            ["latitude"] = "55.93349",
            ["longitude"] = "23.31413",
        };
        var row = header.Split(',').Select(c => values.GetValueOrDefault(c.Trim('"'), string.Empty));
        return header + "\n" + string.Join(',', row) + "\n";
    }

    private Task<short?> WarehouseIdAsync(string code) =>
        app.ScalarAsync<short?>("SELECT id FROM inventory.warehouse WHERE code = @code", ("code", code));

    /// <summary>How many of the three copies hold the hub in the given state.</summary>
    private async Task<long> CopiesAsync(short hubId, bool archived) =>
        await app.ScalarAsync<long>(
            """
            SELECT (SELECT count(*) FROM fleet.warehouse_snapshot WHERE warehouse_id = @id AND is_archived = @archived)
                 + (SELECT count(*) FROM iam.warehouse_snapshot WHERE warehouse_id = @id AND is_archived = @archived)
                 + (SELECT count(*) FROM procurement.warehouse_snapshot WHERE warehouse_id = @id AND is_archived = @archived)
            """,
            ("id", hubId), ("archived", archived));

    /// <summary>The catalogue row of a code, found through the page's search.</summary>
    private static async Task<ILocator> RowAsync(IPage page, string code)
    {
        var search = page.Locator("input[data-testid=catalog-search], [data-testid=catalog-search] input").First;
        await search.FillAsync(code);
        var rows = page.Locator("[data-testid=catalog-grid] tbody tr.mud-table-row");
        await Assertions.Expect(rows).ToHaveCountAsync(1, new() { Timeout = 15_000 });   // the debounced search has run
        await Assertions.Expect(rows.First).ToContainTextAsync(code);
        return rows.First;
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

    private string Artifact(string name) => Path.Combine(app.ArtifactsDirectory, name);

    [GeneratedRegex("/login")]
    private static partial Regex LoginUrl();
}
