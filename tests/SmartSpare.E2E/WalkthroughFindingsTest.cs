using Microsoft.Playwright;

namespace SmartSpare.E2E;

/// <summary>
/// Findings of the walk through the live application (#662) that only a real browser shows: a click right after typing a
/// filter, and the label of a long value on a phone.
/// </summary>
[Trait("Category", "E2E")]
[Collection(E2EGroup.Name)]
public sealed class WalkthroughFindingsTest(E2EEnvironment app)
{
    /// <summary>Two open purchases of different parts, never the demo story's CP-4821: each viewport accepts one.</summary>
    [Theory]
    [InlineData(390, 844, 0)]
    [InlineData(1280, 800, 1)]
    public async Task The_first_click_on_Accept_after_typing_a_filter_accepts_the_card_that_is_shown(int width, int height, int skip)
    {
        var part = (await app.ScalarAsync<string>(
            """
            SELECT p.oem_part_number FROM forecast.recommendation r JOIN catalog.part p ON p.id = r.part_id
            WHERE r.status = 'open' AND r.kind = 'purchase' AND NOT r.no_supplier AND p.oem_part_number <> 'CP-4821'
              AND 1 = (SELECT count(*) FROM forecast.recommendation o JOIN catalog.part q ON q.id = o.part_id
                       WHERE o.status = 'open' AND strpos(lower(q.oem_part_number || ' ' || q.description), lower(p.oem_part_number)) > 0)
            ORDER BY r.id OFFSET @skip LIMIT 1
            """, ("skip", skip))).ShouldNotBeNull();
        var page = await app.SignInAsync("ignas.zukauskas", width, height);
        await page.OpenAsync("/forecasting/recommendations");
        var accept = page.Locator("[data-testid^=accept-]");
        await Assertions.Expect(accept.Nth(1)).ToBeEnabledAsync(new() { Timeout = 30_000 });

        // Typing alone filters; the field keeps the focus until the click. Until the new cards are there, no button accepts.
        await page.Locator("input[data-testid=recommendation-search], [data-testid=recommendation-search] input").PressSequentiallyAsync(part);
        await Assertions.Expect(accept.First).ToBeDisabledAsync();
        await Assertions.Expect(accept).ToHaveCountAsync(1);
        await Assertions.Expect(page.Locator("[data-testid^=recommendation-]:has([data-testid^=accept-])").Last).ToContainTextAsync(part);
        await accept.ClickAsync();

        await Assertions.Expect(page.Locator("[data-testid=recommendations-notice]")).ToContainTextAsync(part);
        (await app.ScalarAsync<string>(
            "SELECT r.status::text FROM forecast.recommendation r JOIN catalog.part p ON p.id = r.part_id WHERE p.oem_part_number = @part ORDER BY r.id DESC LIMIT 1",
            ("part", part))).ShouldBe("accepted");
        await page.Context.CloseAsync();
    }

    [Fact]
    public async Task On_a_phone_the_label_of_an_audited_change_stays_on_one_line_and_the_value_wraps()
    {
        var page = await app.SignInAsync("vida.mockute", 390, 844);
        await page.OpenAsync("/reporting/audit");
        var cells = page.Locator("[data-testid=audit-change]");
        await Assertions.Expect(cells.First).ToBeVisibleAsync(new() { Timeout = 30_000 });

        // The label is generated content, which has no box of its own to measure: its computed width is compared with the
        // width its text needs on one line.
        var squeezed = await cells.EvaluateAllAsync<string[]>(
            """
            cells => cells.flatMap(cell => {
                const label = getComputedStyle(cell, '::before');
                const probe = document.createElement('span');
                probe.textContent = cell.dataset.label;
                probe.style.cssText = `position:absolute;white-space:nowrap;font:${label.font};letter-spacing:${label.letterSpacing}`;
                document.body.append(probe);
                const needed = probe.getBoundingClientRect().width;
                probe.remove();
                const got = parseFloat(label.width);
                return got + 1 < needed ? [`${got} px for a label of ${needed} px`] : [];
            })
            """);
        squeezed.ShouldBeEmpty();
        (await page.EvaluateAsync<int>("() => document.documentElement.scrollWidth - document.documentElement.clientWidth")).ShouldBeLessThanOrEqualTo(1);
        await page.Context.CloseAsync();
    }
}
