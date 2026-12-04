using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Npgsql;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Inventory;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// Warehouses on the shared catalogue mechanism (STAGE_7_PLAN 3.1 and 12.2, PR 7j2): create, change and archive with the
/// new permissions; the code is fixed for everyone, administrators included; every write reaches Fleet's and Identity's
/// copies; archiving is refused with the reasons of <c>inventory.warehouse_archive_reasons</c>, in the API and the
/// database. Single host and PostgreSQL 17. The test hub and its traces are removed afterwards, because other tests count
/// the seven demo hubs.
/// </summary>
[Trait("Category", "Integration")]
[Collection(IdentityDatabaseGroup3.Name)]
public sealed class WarehouseCatalogTests(IdentityDatabaseFixture database) : IAsyncLifetime
{
    private static readonly TestUser Admin = TestUser.Create("whcat.admin", [AppRoles.Administrator]);
    private static readonly TestUser Planner = TestUser.Create("whcat.planner", [AppRoles.InventoryPlanner]);
    private static readonly TestUser Keeper = TestUser.Create("whcat.keeper", [AppRoles.WarehouseKeeper]);

    private readonly string _code = "Q" + new string([.. RandomNumberGenerator.GetBytes(6).Select(b => (char)('A' + (b % 26)))]);

    private HostFactory _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        var hubs = await database.ScalarAsync<short[]>("SELECT coalesce(array_agg(id), '{}') FROM inventory.warehouse WHERE code = @c", ("c", _code));
        await database.ExecuteAsync(
            """
            DELETE FROM inventory.fleet_hub_reference WHERE warehouse_id IN (SELECT id FROM inventory.warehouse WHERE code = @code);
            DELETE FROM inventory.warehouse_responsible WHERE warehouse_id IN (SELECT id FROM inventory.warehouse WHERE code = @code);
            -- Events of the test hub still in the outbox would recreate the copies through the next test's host.
            DELETE FROM inventory.outbox_message WHERE processed_at IS NULL AND type LIKE '%WarehouseCatalogChanged,%'
                AND payload::text LIKE '%"' || @code || '"%';
            DELETE FROM fleet.warehouse_snapshot WHERE code = @code;
            DELETE FROM iam.warehouse_snapshot WHERE code = @code;
            DELETE FROM inventory.warehouse WHERE code = @code;
            """,
            ("code", _code));
        await CopyLeakGuard.RemoveCopiesAsync(database.MigratorConnectionString, "warehouse_id", [.. hubs.Select(h => (long)h)], Ct);
        await _host.DisposeAsync();
    }

    [Fact]
    public async Task A_planner_creates_changes_archives_and_restores_a_warehouse_and_the_copies_follow()
    {
        var created = await CreateAsync();
        created.IsArchived.ShouldBeFalse();
        await EventuallyAsync(async () => await CopyAsync("fleet") == ($"Hub {_code}", false));

        var renamed = await PutAsync(created, created with { Name = $"Renamed {_code}" }, Planner);
        renamed.StatusCode.ShouldBe(HttpStatusCode.OK, await renamed.Content.ReadAsStringAsync(Ct));
        var current = (await renamed.Content.ReadFromJsonAsync<WarehouseDto>(Ct))!;
        await EventuallyAsync(async () => await CopyAsync("iam") == ($"Renamed {_code}", false));

        using (var archive = await SendAsync(HttpMethod.Post, $"/api/v1/inventory/warehouses/{current.Id}/archive", null, Planner, current.Version))
        {
            archive.StatusCode.ShouldBe(HttpStatusCode.OK, await archive.Content.ReadAsStringAsync(Ct));
            current = (await archive.Content.ReadFromJsonAsync<WarehouseDto>(Ct))!;
        }

        current.IsArchived.ShouldBeTrue();
        await EventuallyAsync(async () => await CopyAsync("fleet") == ($"Renamed {_code}", true));

        using var restore = await SendAsync(HttpMethod.Post, $"/api/v1/inventory/warehouses/{current.Id}/restore", null, Planner, current.Version);
        restore.StatusCode.ShouldBe(HttpStatusCode.OK, await restore.Content.ReadAsStringAsync(Ct));
        await EventuallyAsync(async () => await CopyAsync("iam") == ($"Renamed {_code}", false));
    }

    [Fact]
    public async Task The_code_is_fixed_for_everyone_in_the_API_and_the_database()
    {
        var created = await CreateAsync();

        using var changed = await PutAsync(created, created with { Code = "ZZZZZ" }, Admin);

        changed.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, await changed.Content.ReadAsStringAsync(Ct));
        (await Problem.ReadAsync(changed)).Code.ShouldBe("Catalog.CodeImmutable");
        await using var connection = new NpgsqlConnection(database.ApiConnectionString);
        await connection.OpenAsync(Ct);
        await using var update = new NpgsqlCommand("UPDATE inventory.warehouse SET code = 'ZZZZZ' WHERE id = @id", connection);
        update.Parameters.AddWithValue("id", created.Id);
        (await Should.ThrowAsync<PostgresException>(() => update.ExecuteNonQueryAsync(Ct))).SqlState.ShouldBe("42501");
    }

    [Fact]
    public async Task Archiving_lists_every_reason_in_the_API_and_the_database_refuses_the_same()
    {
        var created = await CreateAsync();
        var keeper = await database.CreateUserAsync($"whcat.k.{_code.ToLowerInvariant()}", [AppRoles.WarehouseKeeper], []);
        await database.ExecuteAsync(
            """
            INSERT INTO inventory.warehouse_responsible (warehouse_id, employee_id, record_kind, assignment_role) VALUES (@id, @keeper, 'warehouse', 'KEEPER');
            INSERT INTO inventory.fleet_hub_reference (record_kind, record_id, warehouse_id, is_open, source_occurred_at) VALUES
                ('service_order', -101, @id, true, now()), ('machine', -102, @id, true, now()), ('machine', -103, @id, false, now());
            """,
            ("id", created.Id), ("keeper", keeper));

        using (var archive = await SendAsync(HttpMethod.Post, $"/api/v1/inventory/warehouses/{created.Id}/archive", null, Planner, created.Version))
        {
            archive.StatusCode.ShouldBe(HttpStatusCode.Conflict, await archive.Content.ReadAsStringAsync(Ct));
            var problem = JsonDocument.Parse(await archive.Content.ReadAsStringAsync(Ct)).RootElement;
            problem.GetProperty("code").GetString().ShouldBe("SS501");
            problem.GetProperty("reasons").EnumerateArray().Select(r => r.GetString()).ShouldBe(
                ["1 open service order(s)", "1 active machine(s) based here", "1 responsible employee(s); remove them first"]);
        }

        await using var connection = new NpgsqlConnection(database.ApiConnectionString);
        await connection.OpenAsync(Ct);
        // Even a session holding the archive permission is refused, for the same reasons (#232: no permission, no write).
        await using (var session = new NpgsqlCommand(
            "SELECT set_config('app.user_id', '00000000-0000-4000-8000-000000000002', false), set_config('app.user_permissions', 'Inventory.Warehouse.Archive', false)", connection))
        {
            await session.ExecuteNonQueryAsync(Ct);
        }

        await using var direct = new NpgsqlCommand("UPDATE inventory.warehouse SET is_archived = true, archived_at = now() WHERE id = @id", connection);
        direct.Parameters.AddWithValue("id", created.Id);
        var refused = await Should.ThrowAsync<PostgresException>(() => direct.ExecuteNonQueryAsync(Ct));
        refused.SqlState.ShouldBe("SS501");
        refused.MessageText.ShouldContain("1 open service order(s); 1 active machine(s) based here; 1 responsible employee(s)");
    }

    [Fact]
    public async Task A_keeper_without_the_new_permissions_cannot_create_a_warehouse()
    {
        using var refused = await SendAsync(HttpMethod.Post, "/api/v1/inventory/warehouses", Write(), Keeper);

        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private WarehouseWrite Write() => new(_code, $"Hub {_code}", "Testville", null, false, 55.1m, 23.9m);

    private async Task<WarehouseDto> CreateAsync()
    {
        using var created = await SendAsync(HttpMethod.Post, "/api/v1/inventory/warehouses", Write(), Planner);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        return (await created.Content.ReadFromJsonAsync<WarehouseDto>(Ct))!;
    }

    private Task<HttpResponseMessage> PutAsync(WarehouseDto current, WarehouseDto next, TestUser user) =>
        SendAsync(HttpMethod.Put, $"/api/v1/inventory/warehouses/{current.Id}",
            new WarehouseWrite(next.Code, next.Name, next.City, next.Address, next.IsCentralHub, next.Latitude, next.Longitude), user, current.Version);

    private async Task<(string? Name, bool Archived)> CopyAsync(string schema)
    {
        await using var connection = new NpgsqlConnection(database.ApiConnectionString);
        await connection.OpenAsync(Ct);
        await using var read = new NpgsqlCommand($"SELECT name, is_archived FROM {schema}.warehouse_snapshot WHERE code = @code", connection);
        read.Parameters.AddWithValue("code", _code);
        await using var reader = await read.ExecuteReaderAsync(Ct);
        return await reader.ReadAsync(Ct) ? (reader.GetString(0), reader.GetBoolean(1)) : (null, false);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body, TestUser user, string? version = null)
    {
        using var browser = _host.NewBrowser();
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative)) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _host.Token(user.Principal()));
        if (version is not null)
        {
            request.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{version}\""));
        }

        var response = await browser.Client.SendAsync(request, Ct);
        await response.Content.LoadIntoBufferAsync(Ct);
        return response;
    }

    /// <summary>The single host delivers through the outbox dispatcher's polling interval; waits up to 30 s.</summary>
    private static async Task EventuallyAsync(Func<Task<bool>> condition)
    {
        for (var attempt = 0; attempt < 60; attempt++)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(500, Ct);
        }

        (await condition()).ShouldBeTrue("the event reached the copies within 30 s");
    }
}
