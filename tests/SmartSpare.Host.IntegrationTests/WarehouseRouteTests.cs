using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Npgsql;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Inventory;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.Host.IntegrationTests.Support;
using SmartSpare.Infrastructure.Jobs;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// Transport routes as maintained data (STAGE_7_PLAN 3.1 and 12.2, PR 7j2b) on a fresh database: create, change, archive
/// and restore with Inventory.Warehouse.Edit; the pair is fixed; routes need active warehouses; an archived route gets
/// no new transfers; the CSV by code pair. The two test hubs and their routes are removed afterwards.
/// </summary>
[Trait("Category", "Integration")]
[Collection(IdentityDatabaseGroup6.Name)]
public sealed class WarehouseRouteTests(IdentityDatabaseFixture database) : IAsyncLifetime
{
    private static readonly TestUser Planner = TestUser.Create("route.planner", [AppRoles.InventoryPlanner]);
    private static readonly TestUser Keeper = TestUser.Create("route.keeper", [AppRoles.WarehouseKeeper]);

    private readonly string _a = Code();
    private readonly string _b = Code();

    private HostFactory _host = null!;
    private short _from;
    private short _to;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };
        _from = await database.ScalarAsync<short>("INSERT INTO inventory.warehouse (code, name, city) VALUES (@c, @c, 'Test') RETURNING id", ("c", _a));
        _to = await database.ScalarAsync<short>("INSERT INTO inventory.warehouse (code, name, city) VALUES (@c, @c, 'Test') RETURNING id", ("c", _b));
    }

    public async ValueTask DisposeAsync()
    {
        // The route publication sends the origin hub with its routes (8c2b), so every module's copy holds it: remove it from all
        // of them, and its events still in the outbox, or the next test sees an extra active hub (STAGE_8_PLAN 12.1 F6).
        await database.ExecuteAsync(
            """
            DELETE FROM inventory.outbox_message WHERE processed_at IS NULL AND type LIKE '%WarehouseCatalogChanged,%'
                AND (payload::text LIKE '%"' || @ca || '"%' OR payload::text LIKE '%"' || @cb || '"%');
            DELETE FROM forecast.route_copy WHERE from_warehouse_id IN (@a, @b) OR to_warehouse_id IN (@a, @b);
            DELETE FROM forecast.warehouse_copy WHERE warehouse_id IN (@a, @b);
            DELETE FROM fleet.warehouse_snapshot WHERE warehouse_id IN (@a, @b);
            DELETE FROM iam.warehouse_snapshot WHERE warehouse_id IN (@a, @b);
            DELETE FROM procurement.warehouse_snapshot WHERE warehouse_id IN (@a, @b);
            DELETE FROM inventory.route_publication WHERE warehouse_id IN (@a, @b);
            DELETE FROM inventory.warehouse WHERE id IN (@a, @b);
            """,
            ("a", _from), ("b", _to), ("ca", _a), ("cb", _b));
        await _host.DisposeAsync();
    }

    [Fact]
    public async Task A_planner_creates_changes_archives_and_restores_a_route_and_an_archived_route_gets_no_transfer()
    {
        var route = await CreateAsync(_from, _to);
        (route.FromCode, route.ToCode, route.DistanceKm, route.OpenTransfers).ShouldBe((_a, _b, 120.5m, 0));

        // The route reaches Forecasting with its origin warehouse (PR 8c2b): marked by the trigger, sent by inventory.demand-publish.
        (await JobRunner.RunAsync(_host.Services, "inventory.demand-publish", Ct)).ShouldBe(JobRunner.Succeeded);
        var copied = 0L;
        for (var attempt = 0; attempt < 60 && copied == 0; attempt++)
        {
            if (attempt > 0)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500), Ct);
            }

            copied = await database.ScalarAsync<long>(
                "SELECT count(*) FROM forecast.route_copy r JOIN forecast.warehouse_copy w ON w.warehouse_id = r.from_warehouse_id WHERE r.from_warehouse_id = @a AND r.to_warehouse_id = @b AND r.distance_km = 120.5 AND w.code = @code",
                ("a", _from), ("b", _to), ("code", _a));
        }

        copied.ShouldBe(1L, "the route and its origin warehouse are in Forecasting's copies");

        using (var listed = await SendAsync(HttpMethod.Get, $"/api/v1/inventory/warehouses/{_from}/routes", null, Keeper))
        {
            (await listed.Content.ReadFromJsonAsync<List<WarehouseRouteDto>>(Ct))!.ShouldHaveSingleItem().ToCode.ShouldBe(_b);
        }

        route = await OkAsync(await SendAsync(HttpMethod.Put, $"/api/v1/inventory/warehouse-routes/{_from}/{_to}", new WarehouseRouteChange(121m, 3m, 80m), Planner, route.Version));
        route.TransitHours.ShouldBe(3m);

        route = await OkAsync(await SendAsync(HttpMethod.Post, $"/api/v1/inventory/warehouse-routes/{_from}/{_to}/archive", null, Planner, route.Version));
        route.IsArchived.ShouldBeTrue();

        using (var transfer = await SendAsync(HttpMethod.Post, "/api/v1/inventory/transfers",
                   new CreateTransferRequest(_from, _to, false, [new CreateTransferLine(1, 1)]), Planner))
        {
            transfer.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, await transfer.Content.ReadAsStringAsync(Ct));
            (await Problem.ReadAsync(transfer)).Code.ShouldBe("SS500");
        }

        route = await OkAsync(await SendAsync(HttpMethod.Post, $"/api/v1/inventory/warehouse-routes/{_from}/{_to}/restore", null, Planner, route.Version));
        route.IsArchived.ShouldBeFalse();
    }

    [Fact]
    public async Task A_second_route_an_archived_warehouse_and_a_changed_pair_are_refused()
    {
        await CreateAsync(_from, _to);

        using (var again = await SendAsync(HttpMethod.Post, "/api/v1/inventory/warehouse-routes", new WarehouseRouteCreate(_from, _to, 1m, 1m, 1m), Planner))
        {
            again.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await Problem.ReadAsync(again)).Code.ShouldBe("Inventory.RouteExists");
        }

        await database.ExecuteAsync("UPDATE inventory.warehouse SET is_archived = true, archived_at = now() WHERE id = @id", ("id", _to));
        using (var archived = await SendAsync(HttpMethod.Post, "/api/v1/inventory/warehouse-routes", new WarehouseRouteCreate(_to, _from, 1m, 1m, 1m), Planner))
        {
            archived.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            (await Problem.ReadAsync(archived)).Code.ShouldBe("SS500");
        }

        using (var keeper = await SendAsync(HttpMethod.Post, "/api/v1/inventory/warehouse-routes", new WarehouseRouteCreate(_to, _from, 1m, 1m, 1m), Keeper))
        {
            keeper.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        await using var connection = new NpgsqlConnection(database.ApiConnectionString);
        await connection.OpenAsync(Ct);
        await using var pair = new NpgsqlCommand("UPDATE inventory.warehouse_route SET to_warehouse_id = @a WHERE from_warehouse_id = @a", connection);
        pair.Parameters.AddWithValue("a", _from);
        (await Should.ThrowAsync<PostgresException>(() => pair.ExecuteNonQueryAsync(Ct))).SqlState.ShouldBe("42501");
    }

    [Fact]
    public async Task The_CSV_by_code_pair_previews_with_a_rolled_back_dry_run_and_then_imports()
    {
        var csv = $"from_code,to_code,distance_km,transit_hours,transport_cost_eur\n{_a},{_b},50,2,30\n{_b},{_a},50,2.5,30\n";

        var preview = await ImportAsync(csv, dryRun: true);
        (preview.Applied, preview.Created, preview.Errors.Count).ShouldBe((false, 2, 0));
        (await database.ScalarAsync<long>("SELECT count(*) FROM inventory.warehouse_route WHERE from_warehouse_id IN (@a, @b)", ("a", _from), ("b", _to))).ShouldBe(0);

        var imported = await ImportAsync(csv, dryRun: false);
        (imported.Applied, imported.Created).ShouldBe((true, 2));
        var again = await ImportAsync(csv, dryRun: false);
        (again.Created, again.Unchanged).ShouldBe((0, 2));
    }

    private static string Code() => "R" + new string([.. RandomNumberGenerator.GetBytes(6).Select(b => (char)('A' + (b % 26)))]);

    private async Task<WarehouseRouteDto> CreateAsync(short from, short to)
    {
        using var created = await SendAsync(HttpMethod.Post, "/api/v1/inventory/warehouse-routes", new WarehouseRouteCreate(from, to, 120.5m, 2.5m, 75m), Planner);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        return (await created.Content.ReadFromJsonAsync<WarehouseRouteDto>(Ct))!;
    }

    private async Task<CatalogImportResult> ImportAsync(string csv, bool dryRun)
    {
        using var content = new MultipartFormDataContent();
        content.Add(new ByteArrayContent(System.Text.Encoding.UTF8.GetBytes(csv)), "file", "routes.csv");
        using var response = await SendAsync(HttpMethod.Post, $"/api/v1/inventory/warehouse-routes/csv?dryRun={(dryRun ? "true" : "false")}", content, Planner);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<CatalogImportResult>(Ct))!;
    }

    private static async Task<WarehouseRouteDto> OkAsync(HttpResponseMessage response)
    {
        using (response)
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
            return (await response.Content.ReadFromJsonAsync<WarehouseRouteDto>(Ct))!;
        }
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body, TestUser user, string? version = null)
    {
        using var browser = _host.NewBrowser();
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative))
        {
            Content = body switch { null => null, HttpContent content => content, _ => JsonContent.Create(body) },
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _host.Token(user.Principal()));
        if (version is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        }

        var response = await browser.Client.SendAsync(request, Ct);
        await response.Content.LoadIntoBufferAsync(Ct);
        return response;
    }
}

/// <summary>A route with an open transfer in its direction is refused in the API and the database (demo data, nothing changes).</summary>
[Trait("Category", "Integration")]
[Collection(DemoDatabaseGroup.Name)]
public sealed class WarehouseRouteInUseTests(DemoDatabaseFixture database) : IAsyncLifetime
{
    private static readonly TestUser Planner = TestUser.Create("route.inuse.planner", [AppRoles.InventoryPlanner]);

    private HostFactory _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task A_route_with_an_open_transfer_can_be_neither_changed_nor_archived()
    {
        var from = await database.ScalarAsync<short>("SELECT from_warehouse_id FROM inventory.transfer_order WHERE status IN ('proposed', 'approved', 'dispatched') ORDER BY id LIMIT 1");
        var to = await database.ScalarAsync<short>("SELECT to_warehouse_id FROM inventory.transfer_order WHERE status IN ('proposed', 'approved', 'dispatched') ORDER BY id LIMIT 1");
        using var browser = _host.NewBrowser();
        var routes = (await browser.Client.SendAsync(Request(HttpMethod.Get, $"/api/v1/inventory/warehouses/{from}/routes", null, null), Ct)).Content;
        var route = (await routes.ReadFromJsonAsync<List<WarehouseRouteDto>>(Ct))!.Single(r => r.FromWarehouseId == from && r.ToWarehouseId == to);
        route.OpenTransfers.ShouldBeGreaterThan(0);

        using (var change = await browser.Client.SendAsync(Request(HttpMethod.Put, $"/api/v1/inventory/warehouse-routes/{from}/{to}",
                   new WarehouseRouteChange(route.DistanceKm, route.TransitHours + 1, route.TransportCostEur), route.Version), Ct))
        {
            change.StatusCode.ShouldBe(HttpStatusCode.Conflict, await change.Content.ReadAsStringAsync(Ct));
            (await Problem.ReadAsync(change)).Code.ShouldBe("SS501");
        }

        using (var archive = await browser.Client.SendAsync(Request(HttpMethod.Post, $"/api/v1/inventory/warehouse-routes/{from}/{to}/archive", null, route.Version), Ct))
        {
            archive.StatusCode.ShouldBe(HttpStatusCode.Conflict, await archive.Content.ReadAsStringAsync(Ct));
            (await Problem.ReadAsync(archive)).Code.ShouldBe("SS501");
        }
    }

    private HttpRequestMessage Request(HttpMethod method, string path, object? body, string? version)
    {
        var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative)) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _host.Token(Planner.Principal()));
        if (version is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        }

        return request;
    }
}
