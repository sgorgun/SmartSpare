using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// Recommendation decisions as events through the single host (UC01 steps 10-11, US13, #14, PR 8i) on the demo data:
/// accepting a transfer makes Inventory create and approve it (TransferRequested → TransferApproved) and the recommendation
/// names the order; a transfer the donor cannot give comes back as TransferRejected and the recommendation is open again;
/// accepting a purchase adds the line to the supplier's draft order (PurchaseRequested → PurchaseRequestAnswered). The
/// decision needs If-Match and the part's brand in the user's scope; a purchase without a supplier cannot be accepted.
/// </summary>
[Trait("Category", "Integration")]
[Collection(DemoDatabaseGroup.Name)]
public sealed class RecommendationDecisionTests(DemoDatabaseFixture database) : IAsyncLifetime
{
    private static readonly TestUser Planner = TestUser.Create("decide.planner", [AppRoles.InventoryPlanner]);

    private HostFactory _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task An_accepted_transfer_is_created_and_approved_by_inventory_and_a_refused_one_is_open_again()
    {
        var accepted = await TransferRecommendationAsync(1);
        var explanation = await ExplainAsync(accepted);
        explanation.Status.ShouldBe("Open");

        var decided = await DecideAsync(accepted, "accept", null, explanation.Version);
        decided.Status.ShouldBe("Accepted");
        await EventuallyAsync(() => database.ScalarAsync<long>($"SELECT coalesce(transfer_order_id, 0) FROM forecast.recommendation WHERE id = {accepted}"), id => id > 0);
        (await database.ScalarAsync<string>(
                $"SELECT o.status::text || ' ' || l.quantity::text FROM inventory.transfer_order o JOIN inventory.transfer_order_line l ON l.transfer_order_id = o.id WHERE o.recommendation_id = {accepted}"))
            .ShouldBe("approved 1.000", "Inventory created and approved the transfer of the recommendation");
        var fulfilled = await ExplainAsync(accepted);
        (fulfilled.AwaitingFulfilment, fulfilled.TransferOrderId).ShouldBe((false, (long?)await database.ScalarAsync<long>($"SELECT id FROM inventory.transfer_order WHERE recommendation_id = {accepted}")));

        // The donor cannot give 100,000: Inventory refuses (SS200/SS201) and the recommendation is open again.
        var refused = await TransferRecommendationAsync(100_000);
        var tooMuch = await ExplainAsync(refused);
        (await DecideAsync(refused, "accept", null, tooMuch.Version)).Status.ShouldBe("Accepted");
        await EventuallyAsync(() => database.ScalarAsync<string>($"SELECT status::text FROM forecast.recommendation WHERE id = {refused}"), s => s == "open");
        (await database.ScalarAsync<long>($"SELECT count(*) FROM inventory.transfer_order WHERE recommendation_id = {refused}")).ShouldBe(0L);
        (await database.ScalarAsync<long>(
                $"SELECT count(*) FROM audit.audit_log WHERE table_name = 'forecast.recommendation' AND record_id = '{refused}' AND reason LIKE 'Transfer refused by Inventory%'"))
            .ShouldBeGreaterThan(0L, "the refusal is kept in the recommendation's history");
    }

    [Fact]
    public async Task An_accepted_purchase_goes_into_the_supplier_s_draft_order()
    {
        var id = await database.ScalarAsync<long>(
            """
            WITH sp AS (
                SELECT sp.supplier_id, sp.part_id, ceil(sp.moq / sp.pack_size) * sp.pack_size AS qty
                FROM procurement.supplier_part sp
                JOIN procurement.supplier s ON s.id = sp.supplier_id AND NOT s.is_archived
                JOIN procurement.part_snapshot p ON p.part_id = sp.part_id AND p.is_active
                JOIN forecast.part_snapshot fp ON fp.part_id = sp.part_id
                CROSS JOIN LATERAL procurement.price_at(sp.id, current_date) pr
                WHERE NOT sp.is_archived AND pr.currency_code = 'EUR'
                ORDER BY sp.part_id, sp.supplier_id LIMIT 1),
            hub AS (SELECT warehouse_id FROM procurement.warehouse_snapshot WHERE NOT is_archived ORDER BY warehouse_id LIMIT 1)
            INSERT INTO forecast.recommendation (forecast_run_id, kind, warehouse_id, part_id, supplier_id, base_demand_qty, maintenance_demand_qty,
                lead_time_buffer_qty, safety_stock_qty, available_qty, in_transit_qty, net_position_qty, recommended_qty, estimated_cost_eur)
            SELECT (SELECT max(id) FROM forecast.forecast_run), 'purchase', hub.warehouse_id, sp.part_id, sp.supplier_id, sp.qty, 0, 0, 0, 0, 0, -sp.qty, sp.qty, 1
            FROM sp, hub RETURNING id
            """);
        var explanation = await ExplainAsync(id);

        (await DecideAsync(id, "accept", null, explanation.Version)).AwaitingFulfilment.ShouldBeTrue("Procurement has not answered yet");
        await EventuallyAsync(() => database.ScalarAsync<long>($"SELECT coalesce(purchase_order_id, 0) FROM forecast.recommendation WHERE id = {id}"), order => order > 0);
        (await database.ScalarAsync<string>(
                $"SELECT o.status::text FROM procurement.purchase_order o JOIN forecast.recommendation r ON r.purchase_order_id = o.id WHERE r.id = {id}"))
            .ShouldBe("draft");
        (await database.ScalarAsync<long>($"SELECT count(*) FROM procurement.purchase_request WHERE recommendation_id = {id}")).ShouldBe(1L);
    }

    [Fact]
    public async Task A_decision_needs_if_match_the_brand_scope_and_a_supplier_and_a_rejection_needs_a_reason()
    {
        var id = await TransferRecommendationAsync(1);
        var explanation = await ExplainAsync(id);
        var brand = await database.ScalarAsync<short>($"SELECT s.brand_id FROM forecast.part_snapshot s JOIN forecast.recommendation r ON r.part_id = s.part_id WHERE r.id = {id}");
        var other = await database.ScalarAsync<short>($"SELECT min(id) FROM catalog.brand WHERE id <> {brand}");
        var foreignManager = TestUser.Create("decide.brand", [AppRoles.BrandManager], [other]);

        using (var missing = await SendAsync(Planner, $"/api/v1/forecasting/recommendations/{id}/accept", null, null))
        {
            (await Problem.ReadAsync(missing)).Code.ShouldBe("Catalog.VersionRequired");
        }

        using (var stale = await SendAsync(Planner, $"/api/v1/forecasting/recommendations/{id}/accept", null, "1"))
        {
            stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        }

        using (var foreign = await SendAsync(foreignManager, $"/api/v1/forecasting/recommendations/{id}/accept", null, explanation.Version))
        {
            foreign.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await Problem.ReadAsync(foreign)).Code.ShouldBe("Forecasting.OutOfBrandScope");
        }

        using (var reasonless = await SendAsync(Planner, $"/api/v1/forecasting/recommendations/{id}/reject", new RecommendationRejection(""), explanation.Version))
        {
            reasonless.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await reasonless.Content.ReadAsStringAsync(Ct)).ShouldContain("Say why the recommendation is rejected.");
        }

        (await DecideAsync(id, "reject", "Covered by a customer return.", explanation.Version)).Status.ShouldBe("Rejected");
        using (var again = await SendAsync(Planner, $"/api/v1/forecasting/recommendations/{id}/accept", null, (await ExplainAsync(id)).Version))
        {
            again.StatusCode.ShouldBe(HttpStatusCode.Conflict, "only an open recommendation can be decided");
        }

        var noSupplier = await database.ScalarAsync<long>(
            $"""
            INSERT INTO forecast.recommendation (forecast_run_id, kind, warehouse_id, part_id, no_supplier, base_demand_qty, maintenance_demand_qty,
                lead_time_buffer_qty, safety_stock_qty, available_qty, in_transit_qty, net_position_qty, recommended_qty)
            SELECT forecast_run_id, 'purchase', warehouse_id, part_id, true, 1, 0, 0, 0, 0, 0, -1, 1 FROM forecast.recommendation WHERE id = {id} RETURNING id
            """);
        using var flagged = await SendAsync(Planner, $"/api/v1/forecasting/recommendations/{noSupplier}/accept", null, (await ExplainAsync(noSupplier)).Version);
        flagged.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Problem.ReadAsync(flagged)).Code.ShouldBe("Forecasting.NoSupplier");
    }

    [Fact]
    public async Task The_list_finds_a_card_by_hub_code_and_part_fragment_and_nothing_else()
    {
        var id = await TransferRecommendationAsync(1);
        var hub = await database.ScalarAsync<string>($"SELECT warehouse_code FROM forecast.v_recommendation_explained WHERE id = {id}");
        var oem = await database.ScalarAsync<string>($"SELECT oem_part_number FROM forecast.v_recommendation_explained WHERE id = {id}");
        var fragment = oem[1..^1].ToLowerInvariant();

        using var response = await SendAsync(Planner, $"/api/v1/forecasting/recommendations?hub={hub.ToLowerInvariant()}&search={Uri.EscapeDataString(fragment)}&take=500", null, null, HttpMethod.Get);

        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        var found = (await response.Content.ReadFromJsonAsync<List<RecommendationSummary>>(Ct))!;
        found.ShouldContain(r => r.Id == id, "#545: the card is found by its hub's code and a fragment of its part number, in any case");
        found.ShouldAllBe(r => r.Hub == hub && (r.OemPartNumber!.Contains(fragment, StringComparison.OrdinalIgnoreCase)
                                               || r.Description!.Contains(fragment, StringComparison.OrdinalIgnoreCase)));

        using var none = await SendAsync(Planner, "/api/v1/forecasting/recommendations?search=no-such-part-xyz", null, null, HttpMethod.Get);
        (await none.Content.ReadFromJsonAsync<List<RecommendationSummary>>(Ct))!.ShouldBeEmpty();
    }

    /// <summary>An open transfer recommendation of one unit or more between two demo hubs whose donor has stock above its safety buffer.</summary>
    private Task<long> TransferRecommendationAsync(decimal quantity) =>
        database.ScalarAsync<long>(
            $"""
            WITH donor AS (
                SELECT wp.warehouse_id AS from_id, r.to_warehouse_id AS to_id, wp.part_id
                FROM inventory.warehouse_part wp
                JOIN inventory.stock_balance b ON b.warehouse_id = wp.warehouse_id AND b.part_id = wp.part_id
                JOIN inventory.warehouse_route r ON r.from_warehouse_id = wp.warehouse_id AND NOT r.is_archived
                JOIN inventory.warehouse_part tp ON tp.warehouse_id = r.to_warehouse_id AND tp.part_id = wp.part_id
                JOIN catalog.part p ON p.id = wp.part_id AND NOT p.is_archived
                JOIN forecast.part_snapshot s ON s.part_id = wp.part_id AND s.brand_id IS NOT NULL
                WHERE b.available_qty - wp.safety_stock_qty >= 3
                ORDER BY wp.part_id DESC, wp.warehouse_id, r.to_warehouse_id LIMIT 1)
            INSERT INTO forecast.recommendation (forecast_run_id, kind, warehouse_id, part_id, donor_warehouse_id, base_demand_qty, maintenance_demand_qty,
                lead_time_buffer_qty, safety_stock_qty, available_qty, in_transit_qty, net_position_qty, recommended_qty, estimated_cost_eur)
            SELECT (SELECT max(id) FROM forecast.forecast_run), 'transfer', to_id, part_id, from_id, {quantity.ToString(CultureInfo.InvariantCulture)}, 0, 0, 0, 0, 0,
                   -{quantity.ToString(CultureInfo.InvariantCulture)}, {quantity.ToString(CultureInfo.InvariantCulture)}, 10
            FROM donor RETURNING id
            """);

    private async Task<RecommendationExplanation> ExplainAsync(long id)
    {
        using var response = await SendAsync(Planner, $"/api/v1/forecasting/recommendations/{id}/explanation", null, null, HttpMethod.Get);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<RecommendationExplanation>(Ct))!;
    }

    private async Task<RecommendationExplanation> DecideAsync(long id, string decision, string? reason, string? version)
    {
        object? body = decision == "reject" ? new RecommendationRejection(reason!) : null;
        using var response = await SendAsync(Planner, $"/api/v1/forecasting/recommendations/{id}/{decision}", body, version);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<RecommendationExplanation>(Ct))!;
    }

    private async Task<HttpResponseMessage> SendAsync(TestUser user, string path, object? body, string? ifMatch, HttpMethod? method = null)
    {
        using var browser = _host.NewBrowser();
        using var request = new HttpRequestMessage(method ?? HttpMethod.Post, new Uri(path, UriKind.Relative));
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

    private static async Task EventuallyAsync<T>(Func<Task<T>> read, Func<T, bool> condition)
    {
        var value = await read();
        for (var attempt = 0; attempt < 60 && !condition(value); attempt++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500), Ct);
            value = await read();
        }

        condition(value).ShouldBeTrue($"the event flow did not reach the expected state within 30 s (last value {value})");
    }
}
