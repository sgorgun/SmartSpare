using System.Collections.Concurrent;
using System.Globalization;
using System.Reflection;
using Microsoft.AspNetCore.Components;
using Microsoft.Playwright;
using SmartSpare.Web.Client;

namespace SmartSpare.E2E;

/// <summary>
/// Every page opened by its address or refreshed with F5 (#662): a signed-in user stays on it. The pages come from the
/// route attributes, so a new page is covered by itself; a new page about one record needs a record below.
/// </summary>
[Trait("Category", "E2E")]
[Collection(E2EGroup.Name)]
public sealed class DirectAddressTest(E2EEnvironment app)
{
    /// <summary>The demo record a page about one record opens.</summary>
    private static readonly Dictionary<string, string> Records = new(StringComparer.Ordinal)
    {
        ["/fleet/machines/{Id:long}"] = "SELECT '/fleet/machines/' || min(id) FROM fleet.machine",
        ["/fleet/service-orders/{Id:long}"] = "SELECT '/fleet/service-orders/' || min(id) FROM fleet.service_order",
        ["/inventory/stock/{WarehouseId:int}/{PartId:long}"] =
            "SELECT '/inventory/stock/' || warehouse_id || '/' || part_id FROM inventory.stock_balance ORDER BY warehouse_id, part_id LIMIT 1",
        ["/inventory/transfers/{Id:long}"] = "SELECT '/inventory/transfers/' || min(id) FROM inventory.transfer_order",
        ["/procurement/orders/{Id:long}"] = "SELECT '/procurement/orders/' || min(id) FROM procurement.purchase_order",
        ["/procurement/receipts/{Id:long}"] = "SELECT '/procurement/receipts/' || min(id) FROM procurement.goods_receipt",
    };

    [Fact]
    public async Task Every_page_opened_by_its_address_keeps_a_signed_in_user_on_it()
    {
        var pages = LazyAreas.All.Select(a => Assembly.Load(a.AssemblyName)).Append(typeof(Routes).Assembly)
            .SelectMany(a => a.GetTypes())
            .SelectMany(t => t.GetCustomAttributes<RouteAttribute>())
            .Select(r => r.Template)
            .Where(t => t != "/login")   // a signed-in user is sent on from there
            .Order(StringComparer.Ordinal)
            .ToList();
        pages.Count.ShouldBeGreaterThan(35);

        // One session, four tabs: each page loads the whole client, and one after the other takes minutes.
        var signedIn = await app.SignInAsync("superadmin.smartspare", 1280, 800);
        var queue = new ConcurrentQueue<string>(pages);
        var failures = new ConcurrentQueue<string>();
        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => OpenAllAsync(signedIn.Context, queue, failures)));

        await signedIn.Context.CloseAsync();
        failures.ShouldBeEmpty();
    }

    private async Task OpenAllAsync(IBrowserContext context, ConcurrentQueue<string> pages, ConcurrentQueue<string> failures)
    {
        var page = await context.NewPageAsync();
        while (pages.TryDequeue(out var template))
        {
            if (template.Contains('{', StringComparison.Ordinal) && !Records.ContainsKey(template))
            {
                failures.Enqueue($"{template}: name a demo record for this page in {nameof(Records)}");
                continue;
            }

            var address = Records.TryGetValue(template, out var sql) ? (await app.ScalarAsync<string>(sql)).ShouldNotBeNull(template) : template;
            try
            {
                var response = await page.OpenAsync(address);
                await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Level = 1 }).First).ToBeVisibleAsync();
                await page.WaitForLoadStateAsync(LoadState.NetworkIdle);
                var shown = new Uri(page.Url).AbsolutePath;
                if (response.Status != 200 || shown != address)
                {
                    failures.Enqueue(string.Create(CultureInfo.InvariantCulture, $"{address}: status {response.Status}, the browser is at {shown}"));
                }
            }
            catch (PlaywrightException failure)
            {
                failures.Enqueue($"{address}: the browser is at {page.Url}: {failure.Message.Split('\n')[0]}");
            }
        }
    }

    [Theory]
    [InlineData(390, 844, false)]
    [InlineData(1280, 800, false)]
    [InlineData(390, 844, true)]
    [InlineData(1280, 800, true)]
    public async Task An_unknown_address_shows_the_not_found_page_also_to_a_visitor(int width, int height, bool signedIn)
    {
        var page = signedIn ? await app.SignInAsync("ignas.zukauskas", width, height) : await app.NewPageAsync(width, height);

        var response = await page.OpenAsync("/no/such/page");
        await page.WaitForLoadStateAsync(LoadState.NetworkIdle);

        response.Status.ShouldBe(404);
        new Uri(page.Url).AbsolutePath.ShouldBe("/no/such/page", "the address stays, and nobody is sent to sign in");
        await Assertions.Expect(page.GetByRole(AriaRole.Heading, new() { Level = 1 })).ToHaveTextAsync("This page doesn't exist.");
        await Assertions.Expect(page).ToHaveTitleAsync("Page not found");
        await page.Context.CloseAsync();
    }
}
