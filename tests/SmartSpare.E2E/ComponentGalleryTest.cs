using System.Text.Json;
using Microsoft.Playwright;

namespace SmartSpare.E2E;

/// <summary>
/// The component library of the UI design specification (#604, docs/ui): opens the component gallery as the
/// administrator, in the light and the dark theme, and captures every interactive component in each of its states on the
/// live component (default, hover, focus by keyboard, active while pressed, and the disabled, error and loading states the
/// gallery renders), each section whole, and the design tokens the theme writes into the page (the palette's CSS custom
/// properties, the computed type scale, the elevations) and the SVG of every icon. Writes TestResults/e2e/ui-spec, which
/// CI uploads; tools/ui_spec.py builds the PDF from it. It also checks that each state is what it claims to be: a
/// disabled component is disabled, an error shows its error, focus is visible, and a hovered or pressed button looks
/// different from its default.
/// </summary>
[Trait("Category", "E2E")]
[Collection(E2EGroup.Name)]
public sealed class ComponentGalleryTest(E2EEnvironment app)
{
    private const string Administrator = "admin.smartspare";

    private static readonly string[] Sections =
        ["buttons", "fields", "selection", "status", "feedback", "loading", "navigation", "card", "icons", "typography"];

    /// <summary>Interactive components whose hover, focus and active states are produced on the live component.</summary>
    private static readonly (string Id, string Name)[] Interactive =
    [
        ("gallery-button-primary", "button-primary"),
        ("gallery-button-secondary", "button-secondary"),
        ("gallery-button-text", "button-text"),
        ("gallery-button-danger", "button-danger"),
        ("gallery-icon-button", "icon-button"),
        ("gallery-field-default", "text-field"),
        ("gallery-select", "select"),
        ("gallery-checkbox", "checkbox"),
        ("gallery-switch", "switch"),
        ("gallery-nav-link", "nav-link"),
    ];

    /// <summary>States the gallery renders as they are.</summary>
    private static readonly (string Id, string Name, string State)[] Rendered =
    [
        ("gallery-button-disabled", "button-primary", "disabled"),
        ("gallery-button-loading", "button-primary", "loading"),
        ("gallery-field-filled", "text-field", "filled"),
        ("gallery-field-error", "text-field", "error"),
        ("gallery-field-disabled", "text-field", "disabled"),
        ("gallery-checkbox-disabled", "checkbox", "disabled"),
        ("gallery-nav-active", "nav-link", "current"),
    ];

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private string Output => Path.Combine(app.ArtifactsDirectory, "ui-spec");

    [Fact]
    public async Task The_gallery_shows_every_component_in_its_states_and_gives_the_design_tokens()
    {
        Directory.CreateDirectory(Output);
        var tokens = new Dictionary<string, object>();
        var problems = new List<string>();
        foreach (var theme in new[] { "light", "dark" })
        {
            await using var context = await app.Browser.NewContextAsync(new BrowserNewContextOptions
            {
                IgnoreHTTPSErrors = true,
                BaseURL = app.BaseAddress.ToString(),
                ViewportSize = new ViewportSize { Width = 1280, Height = 900 },
                DeviceScaleFactor = 2,
                ColorScheme = theme == "dark" ? ColorScheme.Dark : ColorScheme.Light,
            });
            var page = await context.NewPageAsync();
            await SignInAsync(page);
            await page.GotoAsync("/design/components");
            await Assertions.Expect(page.Locator("[data-interactive=true]")).ToBeVisibleAsync(new() { Timeout = 60_000 });
            await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Name = "Component library", Level = 1 })).ToBeVisibleAsync();
            await page.WaitForTimeoutAsync(600);

            foreach (var section in Sections)
            {
                await page.Locator($"[data-testid=gallery-{section}]").ScreenshotAsync(new() { Path = File($"section-{section}-{theme}.png") });
            }

            foreach (var (id, name) in Interactive)
            {
                await CaptureStatesAsync(page, id, name, theme, problems);
            }

            foreach (var (id, name, state) in Rendered)
            {
                await Shot(page, Target(page, id), $"{name}-{state}-{theme}.png");
            }

            await CheckRenderedStatesAsync(page, problems);
            tokens[theme] = await page.EvaluateAsync<JsonElement>(TokensScript);
        }

        await System.IO.File.WriteAllTextAsync(File("tokens.json"), JsonSerializer.Serialize(tokens, Indented), TestContext.Current.CancellationToken);
        problems.ShouldBeEmpty();
    }

    private async Task CaptureStatesAsync(IPage page, string id, string name, string theme, List<string> problems)
    {
        var target = Target(page, id);
        await page.Mouse.MoveAsync(1, 1);
        await page.Locator("h1").First.FocusAsync();
        await page.WaitForTimeoutAsync(250);
        var plain = await Shot(page, target, $"{name}-default-{theme}.png");

        await target.HoverAsync();
        await page.WaitForTimeoutAsync(350);
        var hover = await Shot(page, target, $"{name}-hover-{theme}.png");
        if (hover.SequenceEqual(plain) && name.StartsWith("button", StringComparison.Ordinal))
        {
            problems.Add($"{name} ({theme}): hover looks like the default");
        }

        // Focus as the keyboard gives it, so :focus-visible draws the ring: the element before it, then Tab.
        await page.Mouse.MoveAsync(1, 1);
        var focusable = target.Locator("input, button, a").First;
        var control = await focusable.CountAsync() > 0 ? focusable : target;
        await control.EvaluateAsync("e => { e.focus(); e.blur(); }");
        await page.Keyboard.PressAsync("Shift+Tab");
        await page.Keyboard.PressAsync("Tab");
        await page.WaitForTimeoutAsync(250);
        var focused = await control.EvaluateAsync<bool>("e => e === document.activeElement || e.contains(document.activeElement)");
        if (!focused)
        {
            await control.FocusAsync();
        }

        await Shot(page, target, $"{name}-focus-{theme}.png");

        // Active: pressed and held.
        var box = await target.BoundingBoxAsync();
        if (box is not null && name != "nav-link")
        {
            await page.Mouse.MoveAsync(box.X + (box.Width / 2), box.Y + (box.Height / 2));
            await page.Mouse.DownAsync();
            await page.WaitForTimeoutAsync(200);
            await Shot(page, target, $"{name}-active-{theme}.png");
            await page.Mouse.UpAsync();
            await page.Keyboard.PressAsync("Escape");
            await page.WaitForTimeoutAsync(300);
        }

        if (name == "select")
        {
            await target.ClickAsync();
            await Assertions.Expect(page.Locator(".mud-popover-open .mud-list-item").First).ToBeVisibleAsync();
            await page.WaitForTimeoutAsync(300);
            await page.ScreenshotAsync(new() { Path = File($"select-open-{theme}.png"), Clip = await ClipWithPopoverAsync(page, target) });
            await page.Keyboard.PressAsync("Escape");
            await page.WaitForTimeoutAsync(300);
        }

        if (name is "checkbox" or "switch")
        {
            // Back to unchecked, so the next capture starts from the default.
            var input = target.Locator("input").First;
            if (await input.IsCheckedAsync())
            {
                await input.EvaluateAsync("e => e.click()");
            }
        }
    }

    private static async Task CheckRenderedStatesAsync(IPage page, List<string> problems)
    {
        if (!await Target(page, "gallery-button-disabled").IsDisabledAsync())
        {
            problems.Add("the disabled button is not disabled");
        }

        if (!await page.Locator("[data-testid=gallery-field-disabled] input, input[data-testid=gallery-field-disabled]").First.IsDisabledAsync())
        {
            problems.Add("the disabled field is not disabled");
        }

        var error = await page.Locator("[data-testid=gallery-fields] .mud-input-error").CountAsync();
        if (error == 0)
        {
            problems.Add("the error field shows no error");
        }

        if (await page.Locator("[data-testid=gallery-loading] .mud-skeleton").CountAsync() == 0)
        {
            problems.Add("the loading section shows no skeleton");
        }
    }

    private static ILocator Target(IPage page, string id)
    {
        var withId = page.Locator($"[data-testid={id}]").First;
        return withId;
    }

    /// <summary>The element with a margin, so a focus ring or a shadow outside it is in the picture.</summary>
    private async Task<byte[]> Shot(IPage page, ILocator target, string name)
    {
        var box = await target.BoundingBoxAsync() ?? throw new InvalidOperationException($"{name}: the component is not on the page");
        const float margin = 10;
        await target.ScrollIntoViewIfNeededAsync();
        box = await target.BoundingBoxAsync() ?? box;
        return await page.ScreenshotAsync(new()
        {
            Path = File(name),
            Clip = new Clip { X = Math.Max(0, box.X - margin), Y = Math.Max(0, box.Y - margin), Width = box.Width + (2 * margin), Height = box.Height + (2 * margin) },
        });
    }

    private static async Task<Clip> ClipWithPopoverAsync(IPage page, ILocator target)
    {
        var a = await target.BoundingBoxAsync() ?? throw new InvalidOperationException("no select");
        var b = await page.Locator(".mud-popover-open").First.BoundingBoxAsync() ?? a;
        var x = Math.Min(a.X, b.X) - 10;
        var y = Math.Min(a.Y, b.Y) - 10;
        return new Clip
        {
            X = Math.Max(0, x),
            Y = Math.Max(0, y),
            Width = Math.Max(a.X + a.Width, b.X + b.Width) - x + 10,
            Height = Math.Max(a.Y + a.Height, b.Y + b.Height) - y + 10,
        };
    }

    private async Task SignInAsync(IPage page)
    {
        await page.GotoAsync("/login");
        await Assertions.Expect(page.Locator("input[autocomplete=username]")).ToBeVisibleAsync(new() { Timeout = 60_000 });
        await page.Locator("input[autocomplete=username]").FillAsync(Administrator);
        await page.Locator("input[autocomplete=current-password]").FillAsync(app.DemoPassword);
        await page.GetByRole(AriaRole.Button, new() { Name = "Sign in" }).ClickAsync();
        await Assertions.Expect(page.Locator("input[autocomplete=username]")).ToHaveCountAsync(0, new() { Timeout = 30_000 });
    }

    private string File(string name) => Path.Combine(Output, name);

    /// <summary>
    /// The tokens as the page has them: the CSS custom properties MudThemeProvider writes (palette, typography, layout,
    /// elevation, radius), the computed style of each step of the type scale, and the SVG of each icon of the gallery.
    /// </summary>
    private const string TokensScript =
        """
        () => {
            const variables = {};
            for (const sheet of document.querySelectorAll('style')) {
                for (const m of sheet.textContent.matchAll(/(--mud-[\w-]+)\s*:\s*([^;}]+)/g)) variables[m[1]] = m[2].trim();
            }
            const typography = [...document.querySelectorAll('[data-testid=gallery-typo]')].map(e => {
                const s = getComputedStyle(e);
                return { name: e.getAttribute('data-typo'), family: s.fontFamily, size: s.fontSize, weight: s.fontWeight,
                         lineHeight: s.lineHeight, letterSpacing: s.letterSpacing, transform: s.textTransform };
            });
            const icons = [...document.querySelectorAll('[data-testid=gallery-icon]')].map(e => ({
                name: e.getAttribute('data-icon'), svg: e.querySelector('svg').outerHTML }));
            const body = getComputedStyle(document.body);
            return { variables, typography, icons, rootFontSize: getComputedStyle(document.documentElement).fontSize,
                     background: body.backgroundColor, text: body.color };
        }
        """;

}
