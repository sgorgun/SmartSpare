using System.Net;
using System.Security.Cryptography;
using Npgsql;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Inventory;
using SmartSpare.Host.IntegrationTests.Support;
using SmartSpare.Infrastructure.Persistence;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// Documents refuse archived references (STAGE_7_PLAN 4.1, 14.9, PR 7n1): for each case the API and the database trigger
/// answer with the same SS500 code and the same sentence (product owner, 30 November 2026). The API is called as a user;
/// the same write is then sent straight to the database, past the endpoint, in a transaction that is rolled back, and
/// its error goes through <see cref="DatabaseErrorMapper"/> as the API would map it.
/// </summary>
[Trait("Category", "Integration")]
[Collection(IdentityDatabaseGroup.Name)]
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
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    private static TestUser Planner => TestUser.Create("parity.planner", [AppRoles.InventoryPlanner]);

    private TestUser KlpKeeper => TestUser.Create("parity.klp.keeper", [AppRoles.WarehouseKeeper], warehouse: _klp);

    private TestUser HubKeeper => TestUser.Create("parity.hub.keeper", [AppRoles.WarehouseKeeper], warehouse: _archivedHub);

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
    public async Task An_adjustment_with_an_archived_reason_is_refused_alike()
    {
        var api = await ApiAsync(KlpKeeper, "/api/v1/inventory/stock-adjustments",
            new StockAdjustmentRequest(_klp, _activePart, 1, _archivedReason, "Parity"));
        var db = await AdjustmentInDatabaseAsync(_klp, _activePart, _archivedReason);

        Same(api, db, $"The adjustment reason {_tag}_REASON is archived and cannot be chosen.");
    }

    private static void Same(Problem api, SharedKernel.Error db, string sentence)
    {
        api.Status.ShouldBe((int)HttpStatusCode.UnprocessableEntity);
        api.Code.ShouldBe("SS500");
        api.Detail.ShouldBe(sentence);
        db.Code.ShouldBe(api.Code, "the trigger raises the API's code");
        db.Description.ShouldBe(api.Detail, "the trigger raises the API's sentence");
    }

    private async Task<Problem> ApiAsync(TestUser user, string path, object body)
    {
        using var browser = _host.NewBrowser();
        using var response = await browser.PostAsync(path, body, bearer: _host.Token(user.Principal()));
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
    private async Task<SharedKernel.Error> DatabaseAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(database.MigratorConnectionString);
        await connection.OpenAsync(Ct);
        await using var transaction = await connection.BeginTransactionAsync(Ct);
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
