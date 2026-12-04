using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Npgsql;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Inventory;
using SmartSpare.Host.IntegrationTests.Support;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.SharedKernel;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// #53, the fourth "API checked, database did not" (STAGE_7_PLAN 12.1): a brand-scoped action is refused alike by the API
/// (BrandScopedActionHandler) and by the database (util.require_brand_scope): 403 with the same sentence. The database
/// side runs as the API login with a brand manager's session, past the endpoint, and is rolled back.
/// </summary>
[Trait("Category", "Integration")]
[Collection(IdentityDatabaseGroup3.Name)]
public sealed class BrandScopeParityTests(IdentityDatabaseFixture database) : IAsyncLifetime
{
    private const string Sentence = "Every part of the transfer must belong to one of your brands.";

    private static readonly TestUser Planner = TestUser.Create("scope.planner", [AppRoles.InventoryPlanner]);

    private readonly string _tag = "BS" + Convert.ToHexString(RandomNumberGenerator.GetBytes(3));

    private HostFactory _host = null!;
    private short _klp;
    private short _pnv;
    private short _jd;
    private long _claasPart;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestUser JdManager => TestUser.Create("scope.jd.manager", [AppRoles.BrandManager], brands: [_jd]);

    public async ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };
        _klp = await database.ScalarAsync<short>("SELECT id FROM inventory.warehouse WHERE code = 'KLP'");
        _pnv = await database.ScalarAsync<short>("SELECT id FROM inventory.warehouse WHERE code = 'PNV'");
        _jd = (await database.BrandIdsAsync("JD")).Single();
        _claasPart = await database.ScalarAsync<long>(
            """
            INSERT INTO catalog.part (brand_id, oem_part_number, description, category_id, uom_id, unit_cost)
            SELECT b.id, @oem, 'Brand scope test part', c.id, u.id, 10
            FROM catalog.brand b, ref.part_category c, ref.unit_of_measure u WHERE b.code = 'CLAAS' AND c.code = 'OIL_FILTER' AND u.code = 'PCS'
            RETURNING id
            """,
            ("oem", $"{_tag}-CL"));
        await database.ExecuteAsync(
            """
            INSERT INTO inventory.warehouse_part (warehouse_id, part_id, safety_stock_qty)
            SELECT w.id, @part, 0 FROM inventory.warehouse w WHERE w.code IN ('KLP', 'PNV');
            INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity, unit_cost, note)
            SELECT now() - interval '1 minute', w.id, @part, 'OPENING_BALANCE', 10, 10, 'Test stock' FROM inventory.warehouse w WHERE w.code = 'KLP';
            """,
            ("part", _claasPart));
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task Approving_a_transfer_of_another_brand_is_refused_alike()
    {
        var transfer = await ProposeAsync();

        var api = await ApiAsync($"/api/v1/inventory/transfers/{transfer}/approve", null);
        var db = await AsJdManagerAsync("SELECT inventory.approve_transfer(@id)", ("id", transfer));

        Same(api, db);
    }

    [Fact]
    public async Task Cancelling_a_transfer_of_another_brand_is_refused_alike()
    {
        var transfer = await ProposeAsync();

        var api = await ApiAsync($"/api/v1/inventory/transfers/{transfer}/cancel", new CancelTransferRequest("Not my brand"));
        var db = await AsJdManagerAsync("SELECT inventory.cancel_transfer(@id, 'Not my brand')", ("id", transfer));

        Same(api, db);
    }

    private static void Same(Problem api, Error db)
    {
        api.Status.ShouldBe((int)HttpStatusCode.Forbidden);
        api.Detail.ShouldBe(Sentence);
        db.Type.ShouldBe(ErrorType.Forbidden, "SS301 answers 403 like the API");
        db.Description.ShouldBe(api.Detail, "the database refuses with the API's sentence (#53)");
    }

    private async Task<long> ProposeAsync()
    {
        using var browser = _host.NewBrowser();
        using var response = await browser.PostAsync("/api/v1/inventory/transfers",
            new CreateTransferRequest(_klp, _pnv, false, [new CreateTransferLine(_claasPart, 1)]), bearer: _host.Token(Planner.Principal()));
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<TransferDetails>(Ct))!.Order.Id;
    }

    private async Task<Problem> ApiAsync(string path, object? body)
    {
        using var browser = _host.NewBrowser();
        using var response = await browser.PostAsync(path, body, bearer: _host.Token(JdManager.Principal()));
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden, await response.Content.ReadAsStringAsync(Ct));
        return await Problem.ReadAsync(response);
    }

    /// <summary>The same step past the endpoint: the API login with the JD manager's permissions and brand scope.</summary>
    private async Task<Error> AsJdManagerAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(database.ApiConnectionString);
        await connection.OpenAsync(Ct);
        await using var transaction = await connection.BeginTransactionAsync(Ct);
        await using (var session = new NpgsqlCommand(
            "SELECT set_config('app.user_id', @u, true), set_config('app.user_permissions', @p, true), set_config('app.brand_ids', @b, true)",
            connection, transaction))
        {
            session.Parameters.AddWithValue("u", JdManager.Id.ToString());
            session.Parameters.AddWithValue("p", string.Join(',', DefaultRoles.Bundles[AppRoles.BrandManager]));
            session.Parameters.AddWithValue("b", _jd.ToString(System.Globalization.CultureInfo.InvariantCulture));
            await session.ExecuteNonQueryAsync(Ct);
        }

        await using var command = new NpgsqlCommand(sql, connection, transaction);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        var exception = await Should.ThrowAsync<PostgresException>(() => command.ExecuteNonQueryAsync(Ct));
        await transaction.RollbackAsync(Ct);
        exception.SqlState.ShouldBe("SS301");
        return DatabaseErrorMapper.ToError(exception).ShouldNotBeNull();
    }
}
