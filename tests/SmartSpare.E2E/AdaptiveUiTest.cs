using System.Globalization;
using System.Text.Json;
using Microsoft.Playwright;

namespace SmartSpare.E2E;

/// <summary>
/// The adaptive checks of the Adaptive UI criterion (#604, FRONTEND.md section 10) on the main screens, at the devices of
/// the screenshots (tools/ui_screenshots.py): a phone of 390 × 844 CSS px and a tablet of 820 × 1180, each in portrait and
/// landscape with touch, and a desktop of 1440 × 900, each in the light and the dark theme. <c>AdaptiveAudit.js</c> finds,
/// on every screen, a sideways scroll, overlapping elements, touch targets under 44 × 44 px and text under 4.5:1; each
/// test collects every violation before it fails, so one run lists them all. Browser zoom 200 % is the desktop at half its
/// CSS viewport and twice its scale factor, as Chrome zooms. The on-screen keyboard is the viewport shortened by the
/// keyboard's height, with the focused field scrolled into view as the browser does when the keyboard opens.
/// </summary>
[Trait("Category", "E2E")]
[Collection(E2EGroup.Name)]
public sealed class AdaptiveUiTest(E2EEnvironment app)
{
    private const string BrandManager = "tomas.radzevicius";
    private const string Planner = "ignas.zukauskas";
    private const string Sponsor = "vida.mockute";
    private const string Engineer = "mantas.petrauskas";

    private static readonly Device Phone = new("phone", 390, 844, 3, Touch: true);
    private static readonly Device Tablet = new("tablet", 820, 1180, 2, Touch: true);
    private static readonly Device Desktop = new("desktop", 1440, 900, 2, Touch: false);
    private static readonly Device DesktopAt200 = new("desktop at 200 % zoom", 720, 450, 4, Touch: false);

    /// <summary>
    /// Foldables (#604), as tools/ui_screenshots.py takes them: the Galaxy Z Fold5 folded (cover screen) and unfolded (main
    /// screen) at x2.625, the Surface Duo on one screen and with both screens spanned at x2.5. Spanned, the Duo's two 540 px
    /// screens lie either side of a 34 px hinge: the test emulates it as the browser reports it (two viewport segments,
    /// <see cref="NewPageAsync"/>), and the audit's seam rule requires that no control or text reaches into it.
    /// </summary>
    private static readonly Device[] Foldables =
    [
        new("Galaxy Z Fold5 folded", 344, 882, 2.625f, Touch: true),
        new("Galaxy Z Fold5 unfolded", 690, 829, 2.625f, Touch: true),
        new("Surface Duo", 540, 720, 2.5f, Touch: true),
        new("Surface Duo spanned", 1114, 720, 2.5f, Touch: true, HingeAt: 540, HingeWidth: 34),
    ];

    private static readonly Device[] Devices = [Phone, Phone.Turned(), Tablet, Tablet.Turned(), Desktop];

    /// <summary>The main screens of the screenshots, by the demo user who works there (as DEMO_SCRIPT.md).</summary>
    private static readonly Screen[] Screens =
    [
        new(null, "sign-in", _ => Task.FromResult("/login")),
        new(BrandManager, "home", _ => Task.FromResult("/")),
        new(BrandManager, "recommendations", _ => Task.FromResult("/forecasting/recommendations")),
        new(BrandManager, "stock", _ => Task.FromResult("/inventory/stock")),
        new(Planner, "purchase order", async e => "/procurement/orders/" + await IdAsync(e, "SELECT min(id) FROM procurement.purchase_order")),
        new(Sponsor, "KPI dashboard", _ => Task.FromResult("/reporting")),
        new(Sponsor, "audit ledger", _ => Task.FromResult("/reporting/audit")),
    ];

    private readonly Dictionary<string, string> _sessions = [];

    [Fact]
    public async Task Every_main_screen_has_no_overflow_overlap_small_target_or_low_contrast_on_every_device_and_theme()
    {
        var failures = new List<string>();
        foreach (var device in Devices)
        {
            foreach (var dark in new[] { false, true })
            {
                foreach (var screen in Screens)
                {
                    await using var context = await ContextAsync(device, dark, screen.User);
                    var page = await context.NewPageAsync();
                    var path = await screen.Path(app);
                    await OpenAsync(page, path);
                    failures.AddRange(await AuditAsync(page, device, $"{screen.Name} ({path}) on the {device.Name}, {(dark ? "dark" : "light")}"));
                }
            }
        }

        failures.ShouldBeEmpty();
    }

    /// <summary>
    /// The foldables (#604): every main screen on each of them, in both themes, has no sideways scroll, overlap, small
    /// target or low contrast, and the main navigation is reachable.
    /// </summary>
    [Fact]
    public async Task On_foldables_every_main_screen_holds_and_the_navigation_is_reachable()
    {
        var failures = new List<string>();
        foreach (var device in Foldables)
        {
            foreach (var dark in new[] { false, true })
            {
                foreach (var screen in Screens)
                {
                    await using var context = await ContextAsync(device, dark, screen.User);
                    var page = await NewPageAsync(context, device);
                    var path = await screen.Path(app);
                    await OpenAsync(page, path);
                    failures.AddRange(await AuditAsync(page, device, $"{screen.Name} ({path}) on the {device.Name}, {(dark ? "dark" : "light")}"));
                }
            }

            await using var navigation = await ContextAsync(device, dark: false, BrandManager);
            var home = await NewPageAsync(navigation, device);
            await OpenAsync(home, "/");
            if (await NavigationProblemAsync(home, device) is { } problem)
            {
                failures.Add($"the navigation on the {device.Name}: {problem}");
            }
        }

        failures.ShouldBeEmpty();
    }

    /// <summary>
    /// Device detection (#604): the layout's device profile (DeviceService, from matchMedia and devicePixelRatio) is on the
    /// page as data attributes, it is right for each device, and turning the phone updates it and hides the bottom
    /// navigation without a reload.
    /// </summary>
    [Fact]
    public async Task The_device_profile_is_detected_on_every_device_and_follows_a_turn()
    {
        var expected = new (Device Device, string Form, string Orientation, string Density, string Bar)[]
        {
            (Phone, "phone", "portrait", "high", "true"),
            (Phone.Turned(), "phone", "landscape", "high", "false"),
            (Tablet, "tablet", "portrait", "high", "false"),
            (Desktop, "desktop", "landscape", "high", "false"),
            (DesktopAt200, "tablet", "landscape", "high", "false"),
            (Foldables[0], "phone", "portrait", "high", "true"),
            (Foldables[1], "tablet", "portrait", "high", "false"),
            (Foldables[3], "tablet", "landscape", "high", "false"),
        };
        var failures = new List<string>();
        foreach (var (device, form, orientation, density, bar) in expected)
        {
            await using var context = await ContextAsync(device, dark: false, BrandManager);
            var page = await NewPageAsync(context, device);
            await OpenAsync(page, "/");
            var actual = await ProfileAsync(page);
            var wanted = $"{form} {orientation} {density} {bar}";
            if (actual != wanted)
            {
                failures.Add($"the {device.Name}: profile '{actual}', expected '{wanted}'");
            }
        }

        // A turn on the same page: the profile follows and the bottom navigation goes, without a reload.
        await using (var context = await ContextAsync(Phone, dark: false, BrandManager))
        {
            var page = await context.NewPageAsync();
            await OpenAsync(page, "/");
            await page.EvaluateAsync("() => { window.__notReloaded = true; }");
            await page.SetViewportSizeAsync(Phone.Height, Phone.Width);
            try
            {
                await Assertions.Expect(page.Locator("html[data-orientation=landscape][data-bottom-nav=false]")).ToHaveCountAsync(1, new() { Timeout = 5_000 });
                await Assertions.Expect(page.Locator("[data-testid=bottom-nav]")).ToHaveCountAsync(0);
            }
            catch (PlaywrightException)
            {
                failures.Add($"turning the phone: profile '{await ProfileAsync(page)}', the bar {(await page.Locator("[data-testid=bottom-nav]").CountAsync() > 0 ? "still shown" : "gone")}");
            }

            if (!await page.EvaluateAsync<bool>("() => window.__notReloaded === true"))
            {
                failures.Add("turning the phone reloaded the page");
            }
        }

        failures.ShouldBeEmpty();
    }

    private static Task<string> ProfileAsync(IPage page) => page.EvaluateAsync<string>(
        "() => { const d = document.documentElement.dataset; return `${d.formFactor} ${d.orientation} ${d.density} ${d.bottomNav}`; }");

    [Fact]
    public async Task The_main_navigation_is_reachable_and_leads_to_an_area_on_every_device()
    {
        var failures = new List<string>();
        foreach (var device in Devices.Append(DesktopAt200))
        {
            await using var context = await ContextAsync(device, dark: false, BrandManager);
            var page = await context.NewPageAsync();
            await OpenAsync(page, "/");
            var where = $"the navigation on the {device.Name}";
            var reachable = await NavigationProblemAsync(page, device);
            if (reachable is not null)
            {
                failures.Add($"{where}: {reachable}");
                continue;
            }

            var area = page.Locator(".mud-drawer .mud-nav-link").Filter(new() { HasText = "Inventory" });
            if (!await InViewportAsync(area))
            {
                // A drawer over the content: opened from the menu button, as a user does.
                await page.GetByRole(AriaRole.Button, new() { Name = "Menu" }).ClickAsync();
                await page.WaitForTimeoutAsync(600);
            }

            await area.ClickAsync();
            try
            {
                await Assertions.Expect(page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/inventory$"), new() { Timeout = 15_000 });
            }
            catch (PlaywrightException)
            {
                failures.Add($"{where}: tapping Inventory did not open the inventory area");
            }
        }

        failures.ShouldBeEmpty();
    }

    /// <summary>
    /// The phone's bottom navigation (#604): on a phone in portrait it holds home and the main areas at the bottom of the
    /// screen, each at least 44 x 44 px, a tap opens the area and marks it current, and the page's last line stays above
    /// it; in landscape, on the tablet and on the desktop it is not shown (the drawer serves).
    /// </summary>
    [Fact]
    public async Task On_a_phone_in_portrait_the_bottom_navigation_holds_the_main_areas_within_thumb_reach()
    {
        var failures = new List<string>();
        foreach (var device in new[] { Phone, Phone.Turned(), Tablet, Tablet.Turned(), Desktop })
        {
            foreach (var dark in new[] { false, true })
            {
                await using var context = await ContextAsync(device, dark, BrandManager);
                var page = await context.NewPageAsync();
                await OpenAsync(page, "/");
                var where = $"the bottom navigation on the {device.Name}, {(dark ? "dark" : "light")}";
                var bar = page.Locator("[data-testid=bottom-nav]");
                var shown = await bar.IsVisibleAsync();
                if (device != Phone)
                {
                    if (shown)
                    {
                        failures.Add($"{where}: shown, but only a phone in portrait has it");
                    }

                    continue;
                }

                if (!shown)
                {
                    failures.Add($"{where}: not shown");
                    continue;
                }

                var items = bar.Locator(".bottom-nav-item");
                var count = await items.CountAsync();
                if (count is < 2 or > 5)
                {
                    failures.Add($"{where}: {count} places, expected home and up to four areas");
                }

                for (var i = 0; i < count; i++)
                {
                    var box = await items.Nth(i).BoundingBoxAsync();
                    var label = await items.Nth(i).InnerTextAsync();
                    if (box is not { } b)
                    {
                        failures.Add($"{where}: '{label}' has no box");
                    }
                    else if (b.Width < 44 || b.Height < 44)
                    {
                        failures.Add(string.Create(CultureInfo.InvariantCulture, $"{where}: '{label}' is {b.Width:0} x {b.Height:0} px"));
                    }
                    else if (b.Y + b.Height > device.Height + 0.5 || b.Y < device.Height * 0.85)
                    {
                        failures.Add(string.Create(CultureInfo.InvariantCulture, $"{where}: '{label}' is not at the bottom of the screen (top {b.Y:0} of {device.Height})"));
                    }
                }

                failures.AddRange(await AuditAsync(page, device, where));

                // The page's last line (the version) is above the bar once the page is scrolled to its end.
                await page.EvaluateAsync("() => window.scrollTo(0, document.documentElement.scrollHeight)");
                await page.WaitForTimeoutAsync(300);
                var covered = await page.EvaluateAsync<bool>(
                    "() => { const v = document.querySelector('[data-testid=app-version]'); const bar = document.querySelector('[data-testid=bottom-nav]'); return !!v && v.getBoundingClientRect().bottom > bar.getBoundingClientRect().top + 0.5; }");
                if (covered)
                {
                    failures.Add($"{where}: the bar covers the page's last line");
                }

                await bar.Locator("[data-testid=bottom-nav-inventory]").ClickAsync();
                try
                {
                    await Assertions.Expect(page).ToHaveURLAsync(new System.Text.RegularExpressions.Regex("/inventory$"), new() { Timeout = 15_000 });
                    await Assertions.Expect(bar.Locator("[data-testid=bottom-nav-inventory]")).ToHaveClassAsync(new System.Text.RegularExpressions.Regex(@"\bactive\b"));
                }
                catch (PlaywrightException)
                {
                    failures.Add($"{where}: tapping Inventory did not open the inventory area and mark it current");
                }
            }
        }

        failures.ShouldBeEmpty();
    }

    /// <summary>
    /// The in-app text scale (#604): chosen in the app bar, it sets the root font size and is kept after a reload; at the
    /// largest scale every main screen on the phone in portrait still has no sideways scroll, overlap, small target or low
    /// contrast, in both themes.
    /// </summary>
    [Fact]
    public async Task At_the_largest_text_scale_every_main_screen_holds_on_the_phone()
    {
        const string RootSize = "() => getComputedStyle(document.documentElement).fontSize";
        var failures = new List<string>();
        await using (var context = await ContextAsync(Phone, dark: false, BrandManager))
        {
            var page = await context.NewPageAsync();
            await OpenAsync(page, "/");
            await page.GetByRole(AriaRole.Button, new() { Name = "Text size" }).ClickAsync();
            await page.GetByText("Large text").ClickAsync();
            await Assertions.Expect(page.Locator("html[data-text-scale=large]")).ToHaveCountAsync(1);
            (await page.EvaluateAsync<string>(RootSize)).ShouldBe("20px", "the large scale is 125 % of the browser's 16 px");
            await page.ReloadAsync();
            await OpenAsync(page, "/");
            await Assertions.Expect(page.Locator("html[data-text-scale=large]")).ToHaveCountAsync(1);
            (await page.EvaluateAsync<string>(RootSize)).ShouldBe("20px", "the scale is kept after a reload");
        }

        foreach (var dark in new[] { false, true })
        {
            foreach (var screen in Screens)
            {
                await using var context = await ContextAsync(Phone, dark, screen.User);
                await context.AddInitScriptAsync("localStorage.setItem('smartspare.textScale', 'large')");
                var page = await context.NewPageAsync();
                var path = await screen.Path(app);
                await OpenAsync(page, path);
                var where = $"{screen.Name} ({path}) on the phone at the large text scale, {(dark ? "dark" : "light")}";
                if (screen.User is not null && await page.EvaluateAsync<string>(RootSize) != "20px")
                {
                    failures.Add($"{where}: the scale is not applied");
                }

                failures.AddRange(await AuditAsync(page, Phone, where));
            }
        }

        failures.ShouldBeEmpty();
    }

    [Fact]
    public async Task At_200_percent_browser_zoom_every_main_screen_holds_and_the_navigation_is_reachable()
    {
        var failures = new List<string>();
        foreach (var screen in Screens)
        {
            await using var context = await ContextAsync(DesktopAt200, dark: false, screen.User);
            var page = await context.NewPageAsync();
            var path = await screen.Path(app);
            await OpenAsync(page, path);
            var where = $"{screen.Name} ({path}) at 200 % zoom";
            failures.AddRange(await AuditAsync(page, DesktopAt200, where));
            if (screen.User is not null && await NavigationProblemAsync(page, DesktopAt200) is { } problem)
            {
                failures.Add($"{where}: {problem}");
            }
        }

        failures.ShouldBeEmpty();
    }

    [Fact]
    public async Task After_an_orientation_change_every_main_screen_holds_and_the_navigation_is_reachable()
    {
        var failures = new List<string>();
        foreach (var device in new[] { Phone, Tablet })
        {
            foreach (var screen in Screens)
            {
                await using var context = await ContextAsync(device, dark: false, screen.User);
                var page = await context.NewPageAsync();
                var path = await screen.Path(app);
                await OpenAsync(page, path);
                foreach (var turned in new[] { device.Turned(), device })
                {
                    // The same page, turned: no reload, as a device rotates.
                    await page.SetViewportSizeAsync(turned.Width, turned.Height);
                    await page.WaitForTimeoutAsync(500);
                    var where = $"{screen.Name} ({path}) turned to the {turned.Name}";
                    failures.AddRange(await AuditAsync(page, turned, where));
                    if (screen.User is not null && await NavigationProblemAsync(page, turned) is { } problem)
                    {
                        failures.Add($"{where}: {problem}");
                    }
                }
            }
        }

        failures.ShouldBeEmpty();
    }

    [Fact]
    public async Task On_the_phone_the_on_screen_keyboard_does_not_cover_the_focused_field()
    {
        var failures = new List<string>();

        // The sign-in fields, in portrait and landscape (a phone's keyboard takes about 40 % and 55 % of the height).
        foreach (var device in new[] { Phone, Phone.Turned() })
        {
            foreach (var field in new[] { "input[autocomplete=username]", "input[autocomplete=current-password]" })
            {
                await using var context = await ContextAsync(device, dark: false, user: null);
                var page = await context.NewPageAsync();
                await OpenAsync(page, "/login");
                var problem = await KeyboardProblemAsync(page, device, page.Locator(field), $"sign-in-{(field.Contains("password", StringComparison.Ordinal) ? "password" : "user")}-{device.Width}");
                if (problem is not null)
                {
                    failures.Add($"sign-in {field} on the {device.Name}: {problem}");
                }
            }
        }

        // The engineer's engine-hours entry on the machine card, a dialog with the decimal keypad (UC02).
        foreach (var device in new[] { Phone, Phone.Turned() })
        {
            await using var context = await ContextAsync(device, dark: false, Engineer);
            var page = await context.NewPageAsync();
            await OpenAsync(page, "/fleet/machines/" + await IdAsync(app, "SELECT id FROM fleet.machine WHERE vin = 'FT724KLP2024DEMO3'"));
            await page.Locator("[data-testid=log-hours]").ClickAsync();
            var hours = page.GetByLabel("Engine hours", new() { Exact = true });
            await Assertions.Expect(hours).ToBeVisibleAsync(new() { Timeout = 15_000 });
            var problem = await KeyboardProblemAsync(page, device, hours, $"engine-hours-{device.Width}");
            if (problem is not null)
            {
                failures.Add($"the engine-hours field on the {device.Name}: {problem}");
            }
        }

        failures.ShouldBeEmpty();
    }

    private async Task<IBrowserContext> ContextAsync(Device device, bool dark, string? user)
    {
        var options = new BrowserNewContextOptions
        {
            IgnoreHTTPSErrors = true,
            BaseURL = app.BaseAddress.ToString(),
            ViewportSize = new ViewportSize { Width = device.Width, Height = device.Height },
            DeviceScaleFactor = device.Scale,
            IsMobile = device.Touch,
            HasTouch = device.Touch,
            ColorScheme = dark ? ColorScheme.Dark : ColorScheme.Light,
        };
        if (user is not null)
        {
            options.StorageState = await SessionAsync(user);
        }

        return await app.Browser.NewContextAsync(options);
    }

    /// <summary>One sign-in per user through the sign-in page; every context then starts with its session cookie.</summary>
    private async Task<string> SessionAsync(string user)
    {
        if (_sessions.TryGetValue(user, out var state))
        {
            return state;
        }

        await using var context = await app.Browser.NewContextAsync(new BrowserNewContextOptions
        {
            IgnoreHTTPSErrors = true,
            BaseURL = app.BaseAddress.ToString(),
        });
        var page = await context.NewPageAsync();
        await page.GotoAsync("/login");
        await Assertions.Expect(page.Locator("[data-interactive=true]")).ToBeVisibleAsync(new() { Timeout = 60_000 });
        await page.Locator("input[autocomplete=username]").FillAsync(user);
        await page.Locator("input[autocomplete=current-password]").FillAsync(app.DemoPassword);
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign in" }).ClickAsync();
        await Assertions.Expect(page.Locator("input[autocomplete=username]")).ToHaveCountAsync(0, new() { Timeout = 30_000 });
        state = await context.StorageStateAsync();
        _sessions[user] = state;
        return state;
    }

    /// <summary>Opens a screen and waits until it is interactive and has its data: no skeleton or progress bar is left.</summary>
    private static async Task OpenAsync(IPage page, string path)
    {
        await page.GotoAsync(path);
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle, new() { Timeout = 60_000 });
        await page.WaitForFunctionAsync(
            """
            () => {
                const layout = document.querySelector('[data-interactive]');
                if (layout && layout.getAttribute('data-interactive') !== 'true') return false;
                if (!layout) return false;
                return ![...document.querySelectorAll('.mud-skeleton, .mud-progress-linear, .mud-progress-circular')]
                    .some(e => e.offsetParent !== null);
            }
            """,
            null, new() { Timeout = 60_000, PollingInterval = 250 });
        await page.WaitForTimeoutAsync(400);
    }

    private static async Task<IEnumerable<string>> AuditAsync(IPage page, Device device, string where)
    {
        var script = await File.ReadAllTextAsync(Path.Combine(E2EEnvironment.RepositoryRoot(), "tests", "SmartSpare.E2E", "AdaptiveAudit.js"));
        var result = await page.EvaluateAsync<JsonElement>(script, new { touch = device.Touch });
        var failures = new List<string>();
        var segments = result.GetProperty("segments").GetInt32();
        if (segments != (device.HingeWidth > 0 ? 2 : 1))
        {
            failures.Add($"{where}: the page sees {segments} viewport segment(s)");
        }

        if (result.GetProperty("overflow").ValueKind == JsonValueKind.String)
        {
            failures.Add($"{where}: sideways scroll, {result.GetProperty("overflow").GetString()}");
        }

        foreach (var (kind, label) in new[] { ("overlaps", "overlap"), ("small", "touch target under 44 px"), ("contrast", "contrast under 4.5:1"), ("seam", "on the hinge") })
        {
            failures.AddRange(result.GetProperty(kind).EnumerateArray().Select(v => $"{where}: {label}: {v.GetString()}"));
        }

        return failures;
    }

    /// <summary>
    /// Null when the main navigation is reachable: the menu button is on the screen (and at least 44 px on touch), and the
    /// drawer's links are on the screen after it opens, if it was closed.
    /// </summary>
    private static async Task<string?> NavigationProblemAsync(IPage page, Device device)
    {
        var menu = page.GetByRole(AriaRole.Button, new() { Name = "Menu" });
        if (!await menu.IsVisibleAsync() || !await InViewportAsync(menu))
        {
            return "the menu button is not on the screen";
        }

        var box = await menu.BoundingBoxAsync();
        if (device.Touch && box is { } b && (b.Width < 44 || b.Height < 44))
        {
            return string.Create(CultureInfo.InvariantCulture, $"the menu button is {b.Width:0} x {b.Height:0} px");
        }

        var links = page.Locator(".mud-drawer .mud-nav-link");
        if (await InViewportAsync(links.First))
        {
            return await links.CountAsync() > 1 ? null : "the menu does not show its links";
        }

        await menu.ClickAsync();
        await page.WaitForTimeoutAsync(600);
        var shown = await InViewportAsync(links.First) && await links.CountAsync() > 1;

        // Closed again, as a user does, so the drawer over the content does not stay for the next check.
        await menu.ClickAsync(new() { Force = true });
        await page.WaitForTimeoutAsync(600);
        return shown ? null : "the menu does not show its links";
    }

    private static async Task<bool> InViewportAsync(ILocator locator) =>
        await locator.CountAsync() > 0 && await locator.First.EvaluateAsync<bool>(
            "e => { const r = e.getBoundingClientRect(); return r.width > 0 && r.height > 0 && r.left >= 0 && r.right <= innerWidth && r.top >= 0 && r.bottom <= innerHeight; }");

    /// <summary>
    /// Focuses the field, shortens the viewport by the keyboard's height and scrolls the field into view as the browser
    /// does when the keyboard opens; null when the whole field is then on the screen and nothing covers it.
    /// </summary>
    private async Task<string?> KeyboardProblemAsync(IPage page, Device device, ILocator field, string name)
    {
        await field.FocusAsync();
        var keyboard = device.Width < device.Height ? 0.40 : 0.55;
        var visible = (int)Math.Round(device.Height * (1 - keyboard));
        await page.SetViewportSizeAsync(device.Width, visible);
        await page.WaitForTimeoutAsync(400);
        var problem = await field.EvaluateAsync<string?>(
            """
            e => {
                if (document.activeElement !== e) return 'the field lost focus';
                e.scrollIntoView({ block: 'nearest', inline: 'nearest' });
                const r = e.getBoundingClientRect();
                if (r.top < 0 || r.bottom > innerHeight) return `the field is at ${Math.round(r.top)}-${Math.round(r.bottom)} px of a ${innerHeight} px view`;
                const covering = [[0.5, 0.15], [0.5, 0.85], [0.1, 0.5], [0.9, 0.5]]
                    .map(([x, y]) => document.elementFromPoint(r.left + r.width * x, r.top + r.height * y))
                    .find(hit => hit && !e.contains(hit) && !hit.contains(e) && !(e.closest('.mud-input-control') || e).contains(hit));
                return covering ? `covered by <${covering.tagName.toLowerCase()} class="${covering.className}">` : null;
            }
            """);
        await page.ScreenshotAsync(new() { Path = Path.Combine(app.ArtifactsDirectory, $"keyboard-{name}.png") });
        return problem;
    }

    private static async Task<string> IdAsync(E2EEnvironment app, string sql)
    {
        var id = await app.ScalarAsync<long?>(sql);
        id.ShouldNotBeNull($"the demo data has the record the adaptive check opens: {sql}");
        return id.Value.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// A new page; on a dual-screen device spanned, with its hinge emulated as the browser reports one (two viewport
    /// segments, CSS <c>horizontal-viewport-segments: 2</c> and the <c>viewport-segment-*</c> variables) through the
    /// DevTools protocol's display feature, on the same metrics as the context.
    /// </summary>
    private static async Task<IPage> NewPageAsync(IBrowserContext context, Device device)
    {
        var page = await context.NewPageAsync();
        if (device.HingeWidth > 0)
        {
            var session = await context.NewCDPSessionAsync(page);
            await session.SendAsync("Emulation.setDeviceMetricsOverride", new Dictionary<string, object>
            {
                ["width"] = device.Width,
                ["height"] = device.Height,
                ["deviceScaleFactor"] = device.Scale,
                ["mobile"] = device.Touch,
                ["displayFeature"] = new Dictionary<string, object>
                {
                    ["orientation"] = "vertical",
                    ["offset"] = device.HingeAt,
                    ["maskLength"] = device.HingeWidth,
                },
            });
        }

        return page;
    }

    /// <summary>A device as the screenshots take it; a dual-screen device spanned has its hinge at <c>HingeAt</c> CSS px.</summary>
    private sealed record Device(string Name, int Width, int Height, float Scale, bool Touch, int HingeAt = 0, int HingeWidth = 0)
    {
        public Device Turned() => this with
        {
            Name = Name.Contains("landscape", StringComparison.Ordinal) ? Name.Replace(" landscape", "", StringComparison.Ordinal) : Name + " landscape",
            Width = Height,
            Height = Width,
        };
    }

    private sealed record Screen(string? User, string Name, Func<E2EEnvironment, Task<string>> Path);
}
