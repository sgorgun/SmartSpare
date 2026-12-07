using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Npgsql;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Fleet;
using SmartSpare.ApiContracts.Inventory;
using SmartSpare.Host.IntegrationTests.Support;
using SmartSpare.Infrastructure.Persistence;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// Documents refuse archived references (STAGE_7_PLAN 4.1, 14.9, PR 7n1): for each case the API and the database trigger
/// answer with the same SS500 code and the same sentence (product owner, 30 November 2026). The API is called as a user;
/// the same write is then sent straight to the database, past the endpoint, in a transaction that is rolled back, and
/// its error goes through <see cref="DatabaseErrorMapper"/> as the API would map it. Inventory's triggers check every
/// writer, so its writes run as the migrator; Fleet's order and line triggers exempt the table owner (the drafting
/// function), so its writes run as the API login with a service engineer's session. An archived customer cannot be
/// reached through the API (it has only decommissioned machines, 14.10): the unit tests and T03 cover that rule.
/// </summary>
[Trait("Category", "Integration")]
[Collection(IdentityDatabaseGroup6.Name)]
public sealed class ArchivedReferenceParityTests(IdentityDatabaseFixture database) : IAsyncLifetime
{
    private readonly string _tag = "AR" + Convert.ToHexString(RandomNumberGenerator.GetBytes(3));

    private HostFactory _host = null!;
    private short _klp;
    private short _pnv;
    private short _archivedHub;
    private string _archivedHubCode = null!;
    private long _activePart;
    private long _archivedPart;
    private string _archivedPartNumber = null!;
    private short _found;
    private short _archivedReason;
    private FleetSeed _seed = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };
        _klp = await database.ScalarAsync<short>("SELECT id FROM inventory.warehouse WHERE code = 'KLP'");
        _pnv = await database.ScalarAsync<short>("SELECT id FROM inventory.warehouse WHERE code = 'PNV'");
        _found = await database.ScalarAsync<short>("SELECT id FROM inventory.adjustment_reason WHERE code = 'FOUND'");

        // Warehouse codes are 3 to 10 capital letters: the hex tag becomes letters.
        _archivedHubCode = "AR" + new string([.. _tag[2..].Select(c => char.IsDigit(c) ? (char)('G' + (c - '0')) : c)]);
        _activePart = await PartAsync("ACTIVE");
        _archivedPart = await PartAsync("ARCHIVED");
        _archivedPartNumber = $"{_tag}-ARCHIVED";

        // Prepared while everything is active, then archived: a route to the hub and stock positions for adjustments.
        _archivedHub = await database.ScalarAsync<short>(
            "INSERT INTO inventory.warehouse (code, name, city) VALUES (@code, 'Parity hub', 'Test') RETURNING id", ("code", _archivedHubCode));
        await database.ExecuteAsync(
            """
            INSERT INTO inventory.warehouse_route (from_warehouse_id, to_warehouse_id, distance_km, transit_hours, transport_cost_eur)
            VALUES (@klp, @hub, 10, 1, 10);
            INSERT INTO inventory.warehouse_part (warehouse_id, part_id, safety_stock_qty)
            VALUES (@hub, @active, 0), (@klp, @active, 0), (@klp, @archived, 0);
            UPDATE inventory.warehouse SET is_archived = true, archived_at = now() WHERE id = @hub;
            UPDATE catalog.part SET is_archived = true, archived_at = now() WHERE id = @archived;
            """,
            ("klp", _klp), ("hub", _archivedHub), ("active", _activePart), ("archived", _archivedPart));
        _archivedReason = await database.ScalarAsync<short>(
            """
            INSERT INTO inventory.adjustment_reason (code, name, direction, requires_note, is_archived, archived_at)
            VALUES (@code, 'Parity reason', 'BOTH', false, true, now()) RETURNING id
            """,
            ("code", $"{_tag}_REASON"));
        _seed = new FleetSeed(database, _tag);
    }

    /// <summary>The inactive parts written straight into Fleet's copy: they exist nowhere else, so the copy rows go (12.1 F6).</summary>
    private readonly List<long> _copiedParts = [];

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        await database.ExecuteAsync("DELETE FROM fleet.part_snapshot WHERE part_id = ANY (@p)", ("p", _copiedParts.ToArray()));
    }

    private static TestUser Planner => TestUser.Create("parity.planner", [AppRoles.InventoryPlanner]);

    private TestUser KlpKeeper => TestUser.Create("parity.klp.keeper", [AppRoles.WarehouseKeeper], warehouse: _klp);

    private TestUser HubKeeper => TestUser.Create("parity.hub.keeper", [AppRoles.WarehouseKeeper], warehouse: _archivedHub);

    private static TestUser Engineer => TestUser.Create("parity.engineer", [AppRoles.ServiceEngineer]);

    [Fact]
    public async Task A_transfer_to_an_archived_hub_is_refused_alike()
    {
        var api = await ApiAsync(Planner, "/api/v1/inventory/transfers",
            new CreateTransferRequest(_klp, _archivedHub, false, [new CreateTransferLine(_activePart, 1)]));
        var db = await DatabaseAsync(
            "INSERT INTO inventory.transfer_order (number, from_warehouse_id, to_warehouse_id) VALUES ('TR-2099-' || @n, @klp, @hub)",
            ("n", NumberSuffix()), ("klp", _klp), ("hub", _archivedHub));

        Same(api, db, $"The warehouse {_archivedHubCode} is archived and cannot be chosen.");
    }

    [Fact]
    public async Task A_transfer_line_with_an_archived_part_is_refused_alike()
    {
        var api = await ApiAsync(Planner, "/api/v1/inventory/transfers",
            new CreateTransferRequest(_klp, _pnv, false, [new CreateTransferLine(_activePart, 1), new CreateTransferLine(_archivedPart, 1)]));
        var db = await DatabaseAsync(
            """
            WITH o AS (INSERT INTO inventory.transfer_order (number, from_warehouse_id, to_warehouse_id) VALUES ('TR-2099-' || @n, @klp, @pnv) RETURNING id)
            INSERT INTO inventory.transfer_order_line (transfer_order_id, part_id, quantity) SELECT o.id, @part, 1 FROM o
            """,
            ("n", NumberSuffix()), ("klp", _klp), ("pnv", _pnv), ("part", _archivedPart));

        Same(api, db, $"The part {_archivedPartNumber} is archived and cannot be chosen.");
    }

    [Fact]
    public async Task An_adjustment_at_an_archived_hub_is_refused_alike()
    {
        var api = await ApiAsync(HubKeeper, "/api/v1/inventory/stock-adjustments",
            new StockAdjustmentRequest(_archivedHub, _activePart, 1, _found, "Parity"));
        var db = await AdjustmentInDatabaseAsync(_archivedHub, _activePart, _found);

        Same(api, db, $"The warehouse {_archivedHubCode} is archived and cannot be chosen.");
    }

    [Fact]
    public async Task An_adjustment_of_an_archived_part_is_refused_alike()
    {
        var api = await ApiAsync(KlpKeeper, "/api/v1/inventory/stock-adjustments",
            new StockAdjustmentRequest(_klp, _archivedPart, 1, _found, "Parity"));
        var db = await AdjustmentInDatabaseAsync(_klp, _archivedPart, _found);

        Same(api, db, $"The part {_archivedPartNumber} is archived and cannot be chosen.");
    }

    [Fact]
    public async Task The_transfer_pickers_offer_no_route_to_an_archived_hub()
    {
        // Owner, 30 November 2026 (PR 7n2a): the route KLP → the archived hub is active, but POST /transfers refuses it.
        var routes = await GetAsync<List<TransferRouteOption>>(Planner, "/api/v1/inventory/warehouse-routes/lookup");

        routes.ShouldNotBeEmpty();
        routes.ShouldNotContain(r => r.FromWarehouseId == _archivedHub || r.ToWarehouseId == _archivedHub);
        routes.ShouldContain(r => r.FromWarehouseId == _klp && r.ToWarehouseId == _pnv, "an active route between active hubs is offered");
        var usable = await database.ScalarAsync<long>(
            """
            SELECT count(*) FROM inventory.warehouse_route r JOIN inventory.warehouse f ON f.id = r.from_warehouse_id JOIN inventory.warehouse t ON t.id = r.to_warehouse_id
            WHERE NOT (r.is_archived OR f.is_archived OR t.is_archived)
            """);
        routes.Count.ShouldBe((int)usable, "exactly the usable routes are offered");
    }

    [Fact]
    public async Task A_position_that_cannot_be_adjusted_says_why_in_the_servers_words()
    {
        var blocked = await GetAsync<StockPositionDetails>(KlpKeeper, $"/api/v1/inventory/stock/{_klp}/{_archivedPart}");
        var open = await GetAsync<StockPositionDetails>(KlpKeeper, $"/api/v1/inventory/stock/{_klp}/{_activePart}");
        var api = await ApiAsync(KlpKeeper, "/api/v1/inventory/stock-adjustments", new StockAdjustmentRequest(_klp, _archivedPart, 1, _found, "Parity"));

        blocked.AdjustBlockedBy.ShouldBe(api.Detail, "the screen hides the form for exactly what the server refuses");
        open.AdjustBlockedBy.ShouldBeNull();
    }

    [Fact]
    public async Task An_adjustment_with_an_archived_reason_is_refused_alike()
    {
        var api = await ApiAsync(KlpKeeper, "/api/v1/inventory/stock-adjustments",
            new StockAdjustmentRequest(_klp, _activePart, 1, _archivedReason, "Parity"));
        var db = await AdjustmentInDatabaseAsync(_klp, _activePart, _archivedReason);

        Same(api, db, $"The adjustment reason {_tag}_REASON is archived and cannot be chosen.");
    }

    [Fact]
    public async Task A_repair_with_an_inactive_part_is_refused_alike()
    {
        var (machine, inactive, number) = await MachineAndInactivePartAsync("R");
        var api = await ApiAsync(Engineer, "/api/v1/fleet/service-orders", new CreateServiceOrderRequest(machine, Lines: [new(inactive, 1)]));
        var order = await DraftRepairAsync(machine);
        var db = await AsEngineerAsync(
            "INSERT INTO fleet.service_order_line (service_order_id, part_id, qty_required) VALUES (@o, @p, 1)", ("o", order), ("p", inactive));

        Same(api, db, $"The part {number} is archived and cannot be chosen.");
    }

    [Fact]
    public async Task An_inactive_part_added_to_a_kit_is_refused_alike()
    {
        var (machine, inactive, number) = await MachineAndInactivePartAsync("K");
        var order = await DraftRepairAsync(machine);
        var api = await ApiAsync(Engineer, $"/api/v1/fleet/service-orders/{order}/lines",
            new ChangeServiceOrderLinesRequest([new(_seed.KitPartId, 1), new(inactive, 1)]), put: true);
        var db = await AsEngineerAsync(
            "INSERT INTO fleet.service_order_line (service_order_id, part_id, qty_required) VALUES (@o, @p, 1)", ("o", order), ("p", inactive));

        Same(api, db, $"The part {number} is archived and cannot be chosen.");
    }

    [Fact]
    public async Task A_repair_with_an_archived_service_work_is_refused_alike()
    {
        var (machine, _, _) = await MachineAndInactivePartAsync("W");
        var code = $"{_tag}-ARCHIVED";
        var work = await database.ScalarAsync<int>(
            "INSERT INTO fleet.service_work (code, name, norm_hours, is_archived, archived_at) VALUES (@code, 'Parity work', 1.00, true, now()) RETURNING id",
            ("code", code));
        var api = await ApiAsync(Engineer, "/api/v1/fleet/service-orders", new CreateServiceOrderRequest(machine, ServiceWorkIds: [work]));
        var order = await DraftRepairAsync(machine);
        var db = await AsEngineerAsync(
            "INSERT INTO fleet.service_order_work (service_order_id, service_work_id, norm_hours) VALUES (@o, @w, 1)", ("o", order), ("w", work));

        Same(api, db, $"The service work {code} is archived and cannot be chosen.");
    }

    [Fact]
    public async Task An_order_for_a_decommissioned_machine_is_refused_alike()
    {
        var (machine, _, _) = await MachineAndInactivePartAsync("D");
        await database.ExecuteAsync("UPDATE fleet.machine SET is_archived = true, archived_at = now() WHERE id = @m", ("m", machine));
        var api = await ApiAsync(Engineer, "/api/v1/fleet/service-orders", new CreateServiceOrderRequest(machine, Lines: [new(_seed.KitPartId, 1)]));
        var db = await AsEngineerAsync(
            "INSERT INTO fleet.service_order (machine_id, warehouse_id) SELECT id, home_warehouse_id FROM fleet.machine WHERE id = @m", ("m", machine));

        Same(api, db, "The machine is decommissioned: it takes no readings or service orders. Restore it first.", code: "SS102");
    }

    [Fact]
    public async Task The_works_picker_offers_only_works_a_repair_of_the_machine_accepts()
    {
        // Owner, 30 November 2026 (14.11, PR 7n2b): no archived work and none for another model or brand.
        var (machine, _, _) = await MachineAndInactivePartAsync("P");
        var model = await database.ScalarAsync<int>("SELECT model_id FROM fleet.machine WHERE id = @m", ("m", machine));
        await database.ExecuteAsync(
            """
            INSERT INTO fleet.service_work (code, name, norm_hours, model_id, brand_id, is_archived, archived_at) VALUES
                (@tag || '-ANY', 'Any machine', 1, NULL, NULL, false, NULL),
                (@tag || '-MODEL', 'This model', 1, @model, NULL, false, NULL),
                (@tag || '-JD', 'This brand', 1, NULL, (SELECT id FROM catalog.brand WHERE code = 'JD'), false, NULL),
                (@tag || '-CLAAS', 'Another brand', 1, NULL, (SELECT id FROM catalog.brand WHERE code = 'CLAAS'), false, NULL),
                (@tag || '-OLD', 'Archived', 1, NULL, NULL, true, now())
            """,
            ("tag", _tag), ("model", model));

        var offered = await GetAsync<List<SmartSpare.ApiContracts.MasterData.CatalogLookupItem>>(
            Engineer, $"/api/v1/fleet/machines/{machine}/service-works/lookup?search={_tag}&limit=50");

        // The seed's plan works (PLAN-<id>, named after the tag) apply to this model too and may appear.
        offered.Select(w => w.Code).Where(c => c.StartsWith(_tag, StringComparison.Ordinal)).ShouldBe([$"{_tag}-ANY", $"{_tag}-JD", $"{_tag}-MODEL"]);
        using var browser = _host.NewBrowser();
        using var repair = await browser.PostAsync("/api/v1/fleet/service-orders",
            new CreateServiceOrderRequest(machine, ServiceWorkIds: [.. offered.Select(w => (int)w.Id)], Lines: [new(_seed.KitPartId, 1)]),
            bearer: _host.Token(Engineer.Principal()));
        repair.StatusCode.ShouldBe(HttpStatusCode.Created, "every offered work is accepted: " + await repair.Content.ReadAsStringAsync(Ct));
    }

    /// <summary>A machine of this tag's model, and a part that Fleet's copy marks inactive, with its OEM number.</summary>
    private async Task<(long Machine, long Part, string Number)> MachineAndInactivePartAsync(string suffix)
    {
        var machine = await _seed.MachineAsync(await _seed.ModelAsync(), suffix, (-10, 440));
        long part = 9_200_000 + RandomNumberGenerator.GetInt32(0, 90_000);
        _copiedParts.Add(part);
        var number = $"{_tag}-{suffix}-OFF";
        await database.ExecuteAsync(
            """
            INSERT INTO fleet.part_snapshot (part_id, brand_code, oem_part_number, description, unit_of_measure, is_active, source_occurred_at)
            VALUES (@p, 'JD', @o, 'Inactive part', 'PCS', false, now())
            """,
            ("p", part), ("o", number));
        return (machine, part, number);
    }

    /// <summary>A repair draft with one line of the tag's active kit part, created through the API.</summary>
    private async Task<long> DraftRepairAsync(long machine)
    {
        using var browser = _host.NewBrowser();
        using var response = await browser.PostAsync("/api/v1/fleet/service-orders",
            new CreateServiceOrderRequest(machine, Lines: [new(_seed.KitPartId, 1)]), bearer: _host.Token(Engineer.Principal()));
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<ServiceOrderDetails>(Ct))!.Order.Id;
    }

    private static void Same(Problem api, SharedKernel.Error db, string sentence, string code = "SS500")
    {
        api.Status.ShouldBe((int)HttpStatusCode.UnprocessableEntity);
        api.Code.ShouldBe(code);
        api.Detail.ShouldBe(sentence);
        db.Code.ShouldBe(api.Code, "the trigger raises the API's code");
        db.Description.ShouldBe(api.Detail, "the trigger raises the API's sentence");
    }

    private async Task<T> GetAsync<T>(TestUser user, string path)
    {
        using var browser = _host.NewBrowser();
        using var response = await browser.GetAsync(path, bearer: _host.Token(user.Principal()));
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private async Task<Problem> ApiAsync(TestUser user, string path, object body, bool put = false)
    {
        using var browser = _host.NewBrowser();
        using var response = put
            ? await browser.PutAsync(path, body, bearer: _host.Token(user.Principal()))
            : await browser.PostAsync(path, body, bearer: _host.Token(user.Principal()));
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, await response.Content.ReadAsStringAsync(Ct));
        return await Problem.ReadAsync(response);
    }

    private Task<SharedKernel.Error> AdjustmentInDatabaseAsync(short warehouse, long part, short reason) =>
        DatabaseAsync(
            """
            INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity, adjustment_reason_id, note)
            VALUES (now(), @warehouse, @part, 'ADJUSTMENT_IN', 1, @reason, 'Parity')
            """,
            ("warehouse", warehouse), ("part", part), ("reason", reason));

    /// <summary>Runs the write past the endpoint and returns its error as the API maps it; nothing is kept.</summary>
    private Task<SharedKernel.Error> DatabaseAsync(string sql, params (string Name, object Value)[] parameters) =>
        WriteAsync(database.MigratorConnectionString, asEngineer: false, sql, parameters);

    /// <summary>The same as the API login with a service engineer's session, for the triggers that exempt the table owner.</summary>
    private Task<SharedKernel.Error> AsEngineerAsync(string sql, params (string Name, object Value)[] parameters) =>
        WriteAsync(database.ApiConnectionString, asEngineer: true, sql, parameters);

    private static async Task<SharedKernel.Error> WriteAsync(string connectionString, bool asEngineer, string sql, (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(Ct);
        await using var transaction = await connection.BeginTransactionAsync(Ct);
        if (asEngineer)
        {
            await using var context = new NpgsqlCommand(
                "SELECT set_config('app.user_id', @u, true), set_config('app.user_roles', 'SERVICE_ENGINEER', true), set_config('app.user_permissions', @p, true)",
                connection, transaction);
            context.Parameters.AddWithValue("u", Engineer.Id.ToString());
            context.Parameters.AddWithValue("p", string.Join(',', DefaultRoles.Bundles["SERVICE_ENGINEER"]));
            await context.ExecuteNonQueryAsync(Ct);
        }

        await using var command = new NpgsqlCommand(sql, connection, transaction);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        var exception = await Should.ThrowAsync<PostgresException>(() => command.ExecuteNonQueryAsync(Ct));
        await transaction.RollbackAsync(Ct);
        return DatabaseErrorMapper.ToError(exception).ShouldNotBeNull();
    }

    private static string NumberSuffix() => RandomNumberGenerator.GetInt32(100_000, 999_999).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private Task<long> PartAsync(string suffix) =>
        database.ScalarAsync<long>(
            """
            INSERT INTO catalog.part (brand_id, oem_part_number, description, category_id, uom_id, unit_cost)
            SELECT b.id, @oem, 'Parity test part', c.id, u.id, 1
            FROM catalog.brand b, ref.part_category c, ref.unit_of_measure u
            WHERE b.code = 'JD' AND c.code = 'OIL_FILTER' AND u.code = 'PCS'
            RETURNING id
            """,
            ("oem", $"{_tag}-{suffix}"));
}
