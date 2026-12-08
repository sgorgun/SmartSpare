using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Inventory;
using SmartSpare.Host.IntegrationTests.Support;
using SmartSpare.Infrastructure.Jobs;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// The counter sale end to end (STAGE_9_PLAN 4, #479): a keeper of KLP sells over the counter; the stock falls, and the sale
/// reaches Forecasting's weekly demand copy (<c>forecast.demand_week_copy</c>), which is what the next forecast run reads as
/// the series' demand. The API and the database refuse a role without Inventory.Sale.Record, another hub, a sale larger
/// than the stock and a sale without its receipt number. Single host and PostgreSQL 17.
/// </summary>
[Trait("Category", "Integration")]
[Collection(IdentityDatabaseGroup.Name)]
public sealed class CounterSaleApiTests(IdentityDatabaseFixture database) : IAsyncLifetime
{
    private static readonly TestUser Planner = TestUser.Create("sale.planner", [AppRoles.InventoryPlanner]);

    private readonly string _tag = "CS" + RandomNumberGenerator.GetHexString(6);

    private HostFactory _host = null!;
    private TestUser _keeper = null!;
    private TestUser _otherKeeper = null!;
    private long _part;
    private short _klp;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };
        _klp = await database.ScalarAsync<short>("SELECT id FROM inventory.warehouse WHERE code = 'KLP'");
        var pnv = await database.ScalarAsync<short>("SELECT id FROM inventory.warehouse WHERE code = 'PNV'");
        _keeper = TestUser.Create("sale.keeper", [AppRoles.WarehouseKeeper], warehouse: _klp);
        _otherKeeper = TestUser.Create("sale.other", [AppRoles.WarehouseKeeper], warehouse: pnv);
        _part = await database.ScalarAsync<long>(
            """
            INSERT INTO catalog.part (brand_id, oem_part_number, description, category_id, uom_id, unit_cost)
            SELECT b.id, @oem, 'Counter sale test part', c.id, u.id, 7
            FROM catalog.brand b, ref.part_category c, ref.unit_of_measure u
            WHERE b.code = 'JD' AND c.code = 'OIL_FILTER' AND u.code = 'PCS'
            RETURNING id
            """,
            ("oem", _tag));
        await database.ExecuteAsync(
            """
            INSERT INTO inventory.warehouse_part (warehouse_id, part_id, safety_stock_qty) VALUES (@warehouse, @part, 0);
            INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity, unit_cost, note)
            VALUES (now() - interval '1 day', @warehouse, @part, 'OPENING_BALANCE', 10, 7, 'Test stock');
            """,
            ("warehouse", _klp), ("part", _part));
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task A_recorded_sale_lowers_the_stock_and_reaches_the_demand_the_next_forecast_run_reads()
    {
        using var response = await PostAsync(new CounterSaleRequest(_klp, _part, 3, "POS-" + _tag), _keeper);

        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        var sale = (await response.Content.ReadFromJsonAsync<CounterSaleResponse>(Ct))!;
        sale.Stock.OnHand.ShouldBe(7m);
        (await database.ScalarAsync<string>("SELECT movement_type_code FROM inventory.stock_movement WHERE id = @id", ("id", sale.MovementId)))
            .ShouldBe("ISSUE_SALE");

        // Forecasting reads sale_qty + repair_qty of its copy (ForecastComputation's read phase); the sale is published to it.
        (await CopiedSaleAsync(until: q => q == 3m)).ShouldBe(3m, "the sale is demand of this week in Forecasting's copy");
    }

    [Fact]
    public async Task The_api_and_the_database_refuse_what_a_sale_may_not_do()
    {
        using (var planner = await PostAsync(new CounterSaleRequest(_klp, _part, 1, "POS-1"), Planner))
        {
            planner.StatusCode.ShouldBe(HttpStatusCode.Forbidden, "a planner holds no Inventory.Sale.Record");
        }

        using (var otherHub = await PostAsync(new CounterSaleRequest(_klp, _part, 1, "POS-2"), _otherKeeper))
        {
            otherHub.StatusCode.ShouldBe(HttpStatusCode.Forbidden, "a keeper sells at the own hub only");
        }

        using (var tooMany = await PostAsync(new CounterSaleRequest(_klp, _part, 11, "POS-3"), _keeper))
        {
            tooMany.StatusCode.ShouldBe(HttpStatusCode.Conflict, "the ledger refuses a sale larger than the stock (SS200)");
        }

        using (var noReceipt = await PostAsync(new CounterSaleRequest(_klp, _part, 1, " "), _keeper))
        {
            noReceipt.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        (await database.ScalarAsync<long>(
                "SELECT count(*) FROM inventory.stock_movement WHERE part_id = @part AND movement_type_code = 'ISSUE_SALE'", ("part", _part)))
            .ShouldBe(0, "no refused sale reached the ledger");
    }

    /// <summary>The part's sale quantity this week in Forecasting's copy, after publishing.</summary>
    private async Task<decimal> CopiedSaleAsync(Func<decimal, bool> until)
    {
        var sale = -1m;
        for (var attempt = 0; attempt < 60 && !until(sale); attempt++)
        {
            (await JobRunner.RunAsync(_host.Services, "inventory.demand-publish", Ct)).ShouldBe(JobRunner.Succeeded);
            await Task.Delay(TimeSpan.FromMilliseconds(500), Ct);
            sale = await database.ScalarAsync<decimal?>(
                    """
                    SELECT sale_qty FROM forecast.demand_week_copy
                    WHERE warehouse_id = @warehouse AND part_id = @part AND week_start = (date_trunc('week', now() AT TIME ZONE 'Europe/Vilnius'))::date
                    """,
                    ("warehouse", _klp), ("part", _part)) ?? 0m;
        }

        return sale;
    }

    private async Task<HttpResponseMessage> PostAsync(CounterSaleRequest request, TestUser user)
    {
        using var browser = _host.NewBrowser();
        var response = await browser.PostAsync("/api/v1/inventory/sales", request, bearer: _host.Token(user.Principal()));
        await response.Content.LoadIntoBufferAsync(Ct);
        return response;
    }
}
