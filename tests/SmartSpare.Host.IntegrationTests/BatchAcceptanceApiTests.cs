using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// Purchases accepted in batches through the single host (#657) on the demo data: every item is decided on its own by the rules
/// of a single decision, a refused one stops nothing, a repeated request orders nothing twice, and the preview and the list
/// say beforehand what a batch leaves out.
/// </summary>
[Trait("Category", "Integration")]
[Collection(DemoDatabaseGroup.Name)]
public sealed class BatchAcceptanceApiTests(DemoDatabaseFixture database) : IAsyncLifetime
{
    private const string Path = "/api/v1/forecasting/recommendations";

    private static readonly TestUser Planner = TestUser.Create("batch.planner", [AppRoles.InventoryPlanner]);

    private HostFactory _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task A_mixed_batch_accepts_the_good_purchases_and_answers_every_other_item_with_its_reason()
    {
        var good = await PurchasesAsync(2);
        var stale = (await PurchasesAsync(1))[0];
        var noPrice = await VariantAsync(good[0].Id, "'purchase', NULL, supplier_id, false, NULL");
        var noSupplier = await VariantAsync(good[0].Id, "'purchase', NULL, NULL, true, NULL");
        var transfer = await VariantAsync(good[0].Id, "'transfer', (SELECT min(w.id) FROM inventory.warehouse w WHERE w.id <> r.warehouse_id), NULL, false, 10");

        AcceptBatchItem[] items = [good[0], stale with { Version = "1" }, noPrice, noSupplier, transfer, new(long.MaxValue, "1"), stale with { Id = long.MaxValue - 1, Version = "x" }, good[1]];
        var result = await AcceptAsync(Planner, items);

        result.Results.Select(r => r.Id).ShouldBe(items.Select(i => i.Id), "every item, in the order of the request");
        result.Results.Select(r => r.Code).ShouldBe(
        [
            null, "Database.ConcurrencyConflict", "Forecasting.NoEurPrice", "Forecasting.NoSupplier", "Forecasting.NotAPurchase",
            "Forecasting.RecommendationNotFound", "Catalog.VersionRequired", null,
        ]);
        (result.Accepted, result.Refused).ShouldBe((2, 6));
        result.Results.Where(r => !r.Accepted).ShouldAllBe(r => r.Message!.Length > 10);

        var decided = await DecisionsAsync(items.Select(i => i.Id));
        decided[good[0].Id].ShouldBe(("accepted", true));
        decided[good[1].Id].ShouldBe(("accepted", true));
        foreach (var refused in new[] { stale, noPrice, noSupplier, transfer })
        {
            decided[refused.Id].ShouldBe(("open", false), "a refused item is unchanged");
        }

        await FulfilledAsync(good);
    }

    [Fact]
    public async Task The_same_request_again_orders_nothing_twice_and_a_single_decision_stays_individual()
    {
        var items = await PurchasesAsync(3);
        (await AcceptAsync(Planner, items)).Accepted.ShouldBe(3);

        var again = await AcceptAsync(Planner, items);
        again.Accepted.ShouldBe(0);
        again.Results.ShouldAllBe(r => r.Code == "Database.ConcurrencyConflict");
        await FulfilledAsync(items);

        // Also with the versions read afresh: only an open recommendation is decided.
        var fresh = await VersionsAsync(items.Select(i => i.Id));
        (await AcceptAsync(Planner, fresh)).Results.ShouldAllBe(r => r.Code == "SS300");
        (await database.ScalarAsync<long>($"SELECT count(*) FROM procurement.purchase_request WHERE recommendation_id IN ({Ids(items)})")).ShouldBe(3L);
        (await database.ScalarAsync<long>(
                $"SELECT count(*) FROM forecast.outbox_message WHERE type LIKE '%PurchaseRequested,%' AND (payload->>'recommendationId')::bigint IN ({Ids(items)})"))
            .ShouldBe(3L, "one message per accepted purchase");

        var single = (await PurchasesAsync(1))[0];
        using var response = await SendAsync(Planner, HttpMethod.Post, $"{Path}/{single.Id}/accept", null, single.Version);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        (await DecisionsAsync([single.Id]))[single.Id].ShouldBe(("accepted", false));
    }

    [Fact]
    public async Task A_brand_manager_accepts_only_the_own_brand_and_a_keeper_nothing()
    {
        var items = await PurchasesAsync(1);
        var brand = await BrandAsync(items[0].Id);
        var other = await database.ScalarAsync<short>($"SELECT min(id) FROM catalog.brand WHERE id <> {brand}");
        var foreign = TestUser.Create("batch.foreign", [AppRoles.BrandManager], [other]);

        (await AcceptAsync(foreign, items)).Results.ShouldHaveSingleItem().Code.ShouldBe("Forecasting.OutOfBrandScope");
        (await DecisionsAsync([items[0].Id]))[items[0].Id].ShouldBe(("open", false));
        var search = await SearchAsync(items[0].Id);
        var preview = await PreviewAsync(foreign, search);
        preview.Items.ShouldNotContain(i => i.Id == items[0].Id);
        preview.LeftOut.ShouldContain(l => l.Id == items[0].Id && l.Reason == BatchRefusals.OutOfBrandScope);

        var keeper = TestUser.Create("batch.keeper", [AppRoles.WarehouseKeeper]);
        using (var forbidden = await SendAsync(keeper, HttpMethod.Post, $"{Path}/accept-batch", new AcceptBatchRequest(items)))
        {
            forbidden.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        using (var forbidden = await SendAsync(keeper, HttpMethod.Get, $"{Path}/accept-batch/preview"))
        {
            forbidden.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        (await AcceptAsync(TestUser.Create("batch.own", [AppRoles.BrandManager], [brand]), items)).Accepted.ShouldBe(1);
    }

    [Fact]
    public async Task A_batch_of_101_an_empty_one_and_a_doubled_item_are_refused_as_a_whole()
    {
        var item = (await PurchasesAsync(1))[0];
        AcceptBatchItem[] many = [item, .. Enumerable.Range(1, 100).Select(i => new AcceptBatchItem(long.MaxValue - i, "1"))];

        foreach (var (items, message) in new (AcceptBatchItem[], string)[] { (many, "at most 100"), ([], "at least one"), ([item, item], "only once") })
        {
            using var response = await SendAsync(Planner, HttpMethod.Post, $"{Path}/accept-batch", new AcceptBatchRequest(items));
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await response.Content.ReadAsStringAsync(Ct)).ShouldContain(message);
        }

        (await DecisionsAsync([item.Id]))[item.Id].ShouldBe(("open", false));
    }

    [Fact]
    public async Task A_hundred_purchases_are_accepted_in_one_request()
    {
        var items = await PurchasesAsync(100);
        (await AcceptAsync(Planner, await PurchasesAsync(1))).Accepted.ShouldBe(1, "a warm host: the first request compiles the queries");

        var watch = Stopwatch.StartNew();
        var result = await AcceptAsync(Planner, items);
        watch.Stop();

        result.Accepted.ShouldBe(100, string.Join("; ", result.Results.Where(r => !r.Accepted).Select(r => r.Code).Distinct()));
        TestContext.Current.TestOutputHelper?.WriteLine($"#657: 100 purchases accepted in {watch.Elapsed.TotalMilliseconds:0} ms");
        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(60), "well inside the gateway's 100 s");
        await FulfilledAsync(items);
    }

    [Fact]
    public async Task The_list_filters_by_supplier_and_counts_every_match_and_the_preview_adds_up()
    {
        var purchase = (await PurchasesAsync(1))[0];
        var noPrice = await VariantAsync(purchase.Id, "'purchase', NULL, supplier_id, false, NULL");
        var transfer = await VariantAsync(purchase.Id, "'transfer', (SELECT min(w.id) FROM inventory.warehouse w WHERE w.id <> r.warehouse_id), NULL, false, 10");
        var supplier = await database.ScalarAsync<int>($"SELECT supplier_id FROM forecast.recommendation WHERE id = {purchase.Id}");
        var all = await database.ScalarAsync<long>($"SELECT count(*) FROM forecast.recommendation WHERE status = 'open' AND supplier_id = {supplier}");

        using (var response = await SendAsync(Planner, HttpMethod.Get, $"{Path}?status=open&supplierId={supplier}&take=1"))
        {
            response.Headers.GetValues("X-Total-Count").ShouldHaveSingleItem().ShouldBe(all.ToString(CultureInfo.InvariantCulture));
            (await response.Content.ReadFromJsonAsync<List<RecommendationSummary>>(Ct))!.ShouldHaveSingleItem().SupplierId.ShouldBe(supplier);
        }

        using (var none = await SendAsync(Planner, HttpMethod.Get, $"{Path}?supplierId=2147483647"))
        {
            none.Headers.GetValues("X-Total-Count").ShouldHaveSingleItem().ShouldBe("0");
        }

        var search = await SearchAsync(purchase.Id);
        using (var response = await SendAsync(Planner, HttpMethod.Get, $"{Path}?{search}&take=500"))
        {
            var refusals = (await response.Content.ReadFromJsonAsync<List<RecommendationSummary>>(Ct))!.ToDictionary(r => r.Id, r => r.BatchRefusal);
            (refusals[purchase.Id], refusals[noPrice.Id], refusals[transfer.Id]).ShouldBe((null, BatchRefusals.NoEurPrice, BatchRefusals.Transfer));
        }

        var preview = await PreviewAsync(Planner, search);
        preview.Items.ShouldContain(i => i.Id == purchase.Id && i.Version == purchase.Version);
        preview.LeftOut.ShouldContain(l => l.Id == noPrice.Id && l.Reason == BatchRefusals.NoEurPrice);
        preview.LeftOut.ShouldContain(l => l.Id == transfer.Id && l.Reason == BatchRefusals.Transfer);
        preview.Lines.ShouldBe(preview.Items.Count);
        var expected = await database.RowsAsync(
            $"SELECT count(DISTINCT supplier_id), sum(estimated_cost_eur) FROM forecast.recommendation WHERE id IN ({string.Join(',', preview.Items.Select(i => i.Id))})",
            r => (Suppliers: (int)r.GetInt64(0), Total: r.GetDecimal(1)));
        (preview.Suppliers, preview.TotalEur).ShouldBe(expected[0]);

        // Exactly what the preview counted can be sent.
        (await AcceptAsync(Planner, [.. preview.Items.Take(100).Select(i => new AcceptBatchItem(i.Id, i.Version))])).Refused.ShouldBe(0);
    }

    /// <summary>Open purchases of parts the supplier sells in EUR, in its order quantity.</summary>
    private async Task<AcceptBatchItem[]> PurchasesAsync(int count)
    {
        var ids = await database.RowsAsync(
            $"""
            WITH sp AS (
                SELECT sp.supplier_id, sp.part_id, ceil(sp.moq / sp.pack_size) * sp.pack_size AS qty, row_number() OVER (ORDER BY sp.part_id, sp.supplier_id) AS n
                FROM procurement.supplier_part sp
                JOIN procurement.supplier s ON s.id = sp.supplier_id AND NOT s.is_archived
                JOIN procurement.part_snapshot p ON p.part_id = sp.part_id AND p.is_active
                JOIN forecast.part_snapshot fp ON fp.part_id = sp.part_id AND fp.brand_id IS NOT NULL
                CROSS JOIN LATERAL procurement.price_at(sp.id, current_date) pr
                WHERE NOT sp.is_archived AND pr.currency_code = 'EUR'),
            hub AS (SELECT warehouse_id FROM procurement.warehouse_snapshot WHERE NOT is_archived ORDER BY warehouse_id LIMIT 1)
            INSERT INTO forecast.recommendation (forecast_run_id, kind, warehouse_id, part_id, supplier_id, base_demand_qty, maintenance_demand_qty,
                lead_time_buffer_qty, safety_stock_qty, available_qty, in_transit_qty, net_position_qty, recommended_qty, estimated_cost_eur)
            SELECT (SELECT max(id) FROM forecast.forecast_run), 'purchase', hub.warehouse_id, sp.part_id, sp.supplier_id, sp.qty, 0, 0, 0, 0, 0, -sp.qty, sp.qty, 12.50
            FROM generate_series(1, {count}) g JOIN sp ON sp.n = 1 + (g - 1) % (SELECT count(*) FROM sp) CROSS JOIN hub ORDER BY g
            RETURNING id
            """,
            r => r.GetInt64(0));
        ids.Count.ShouldBe(count);
        return await VersionsAsync(ids);
    }

    /// <summary>A copy of a recommendation with another kind, donor, supplier, no-supplier flag and cost.</summary>
    private async Task<AcceptBatchItem> VariantAsync(long id, string kindDonorSupplierFlagCost)
    {
        var variant = await database.ScalarAsync<long>(
            $"""
            INSERT INTO forecast.recommendation (forecast_run_id, warehouse_id, part_id, base_demand_qty, maintenance_demand_qty, lead_time_buffer_qty,
                safety_stock_qty, available_qty, in_transit_qty, net_position_qty, recommended_qty, kind, donor_warehouse_id, supplier_id, no_supplier, estimated_cost_eur)
            SELECT forecast_run_id, warehouse_id, part_id, 1, 0, 0, 0, 0, 0, -1, 1, {kindDonorSupplierFlagCost} FROM forecast.recommendation r WHERE id = {id}
            RETURNING id
            """);
        return (await VersionsAsync([variant]))[0];
    }

    private async Task<AcceptBatchItem[]> VersionsAsync(IEnumerable<long> ids) =>
        [.. await database.RowsAsync(
            $"SELECT id, version FROM forecast.v_recommendation_explained WHERE id IN ({string.Join(',', ids)}) ORDER BY id",
            r => new AcceptBatchItem(r.GetInt64(0), r.GetString(1)))];

    private async Task<Dictionary<long, (string Status, bool InBatch)>> DecisionsAsync(IEnumerable<long> ids) =>
        (await database.RowsAsync(
            $"SELECT id, status::text, decided_in_batch FROM forecast.recommendation WHERE id IN ({string.Join(',', ids)})",
            r => (Id: r.GetInt64(0), Status: r.GetString(1), InBatch: r.GetBoolean(2)))).ToDictionary(r => r.Id, r => (r.Status, r.InBatch));

    private Task<short> BrandAsync(long id) =>
        database.ScalarAsync<short>($"SELECT s.brand_id FROM forecast.part_snapshot s JOIN forecast.recommendation r ON r.part_id = s.part_id WHERE r.id = {id}");

    private async Task<string> SearchAsync(long id) =>
        "search=" + Uri.EscapeDataString(await database.ScalarAsync<string>($"SELECT oem_part_number FROM forecast.v_recommendation_explained WHERE id = {id}"));

    /// <summary>Procurement put every purchase on a draft order, each once.</summary>
    private async Task FulfilledAsync(AcceptBatchItem[] items)
    {
        var sql = $"SELECT count(*) FROM forecast.recommendation r JOIN procurement.purchase_order o ON o.id = r.purchase_order_id WHERE o.status = 'draft' AND r.id IN ({Ids(items)})";
        for (var attempt = 0; attempt < 120 && await database.ScalarAsync<long>(sql) < items.Length; attempt++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500), Ct);
        }

        (await database.ScalarAsync<long>(sql)).ShouldBe(items.Length, "every accepted purchase is on a draft order within 60 s");
    }

    private static string Ids(IEnumerable<AcceptBatchItem> items) => string.Join(',', items.Select(i => i.Id));

    private async Task<AcceptBatchResult> AcceptAsync(TestUser user, AcceptBatchItem[] items)
    {
        using var response = await SendAsync(user, HttpMethod.Post, $"{Path}/accept-batch", new AcceptBatchRequest(items));
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<AcceptBatchResult>(Ct))!;
    }

    private async Task<AcceptBatchPreview> PreviewAsync(TestUser user, string filter)
    {
        using var response = await SendAsync(user, HttpMethod.Get, $"{Path}/accept-batch/preview?{filter}");
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<AcceptBatchPreview>(Ct))!;
    }

    private async Task<HttpResponseMessage> SendAsync(TestUser user, HttpMethod method, string path, object? body = null, string? ifMatch = null)
    {
        using var browser = _host.NewBrowser();
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _host.Token(user.Principal()));
        if (ifMatch is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{ifMatch}\"");
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType());
        }

        var response = await browser.Client.SendAsync(request, Ct);
        await response.Content.LoadIntoBufferAsync(Ct);
        return response;
    }
}
