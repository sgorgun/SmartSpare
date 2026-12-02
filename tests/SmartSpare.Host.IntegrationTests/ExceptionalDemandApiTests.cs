using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Inventory;
using SmartSpare.Host.IntegrationTests.Support;
using SmartSpare.Infrastructure.Jobs;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// Exceptional demand end to end (US08, #104, PR 8d): a part with 20 ordinary counter sales and one of 100 at KLP; the planner
/// sees the outlier as a candidate, flags it with a reason, and Forecasting's demand copy leaves it out; unflagged, it counts
/// again. A service engineer may not flag. Single host and PostgreSQL 17.
/// </summary>
[Trait("Category", "Integration")]
[Collection(IdentityDatabaseGroup.Name)]
public sealed class ExceptionalDemandApiTests(IdentityDatabaseFixture database) : IAsyncLifetime
{
    private static readonly TestUser Planner = TestUser.Create("exceptional.planner", [AppRoles.InventoryPlanner]);
    private static readonly TestUser Engineer = TestUser.Create("exceptional.engineer", [AppRoles.ServiceEngineer]);

    private readonly string _tag = "EX" + RandomNumberGenerator.GetHexString(6);

    private HostFactory _host = null!;
    private long _part;
    private short _klp;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };
        _klp = await database.ScalarAsync<short>("SELECT id FROM inventory.warehouse WHERE code = 'KLP'");
        _part = await database.ScalarAsync<long>(
            """
            INSERT INTO catalog.part (brand_id, oem_part_number, description, category_id, uom_id, unit_cost)
            SELECT b.id, @oem, 'Exceptional demand test part', c.id, u.id, 5
            FROM catalog.brand b, ref.part_category c, ref.unit_of_measure u
            WHERE b.code = 'JD' AND c.code = 'OIL_FILTER' AND u.code = 'PCS'
            RETURNING id
            """,
            ("oem", _tag));
        await database.ExecuteAsync(
            """
            INSERT INTO inventory.warehouse_part (warehouse_id, part_id, safety_stock_qty) VALUES (@warehouse, @part, 0);
            INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity, unit_cost, note)
            VALUES (now() - interval '30 weeks', @warehouse, @part, 'OPENING_BALANCE', 200, 5, 'Test stock');
            INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity, unit_cost, external_doc_ref)
            SELECT now() - make_interval(weeks => g), @warehouse, @part, 'ISSUE_SALE', CASE WHEN g = 1 THEN 100 ELSE 1 END, 5, 'POS-' || @tag || '-' || g
            FROM generate_series(1, 21) g ORDER BY g;
            """,
            ("warehouse", _klp), ("part", _part), ("tag", _tag));
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task A_flagged_outlier_leaves_the_forecasting_series_and_returns_when_unflagged()
    {
        var candidate = (await GetAsync<List<ExceptionalDemandCandidate>>($"/api/v1/inventory/exceptional-demand/candidates?warehouseId={_klp}&limit=500", Planner))
            .Where(c => c.PartId == _part).ShouldHaveSingleItem();
        candidate.Quantity.ShouldBe(100m);
        candidate.ZScore.ShouldBeGreaterThan(3m);
        var line = new ExceptionalDemandChange(candidate.MovementId, candidate.OccurredAt, "One-off export order");

        using (var refused = await PostAsync("/api/v1/inventory/exceptional-demand/flag", line, Engineer))
        {
            refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        using (var flagged = await PostAsync("/api/v1/inventory/exceptional-demand/flag", line, Planner))
        {
            flagged.StatusCode.ShouldBe(HttpStatusCode.NoContent, await flagged.Content.ReadAsStringAsync(Ct));
        }

        using (var again = await PostAsync("/api/v1/inventory/exceptional-demand/flag", line, Planner))
        {
            again.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        }

        (await GetAsync<List<ExceptionalDemandFlag>>("/api/v1/inventory/exceptional-demand?limit=500", Planner))
            .ShouldContain(f => f.MovementId == candidate.MovementId && f.Reason == "One-off export order");
        (await GetAsync<List<ExceptionalDemandCandidate>>($"/api/v1/inventory/exceptional-demand/candidates?warehouseId={_klp}&limit=500", Planner))
            .ShouldNotContain(c => c.MovementId == candidate.MovementId);
        (await CopiedSaleAsync(candidate.OccurredAt, until: q => q == 0m)).ShouldBe(0m, "the flagged 100 is left out of Forecasting's series");

        using (var unflagged = await PostAsync("/api/v1/inventory/exceptional-demand/unflag", line with { Reason = "Regular customer order" }, Planner))
        {
            unflagged.StatusCode.ShouldBe(HttpStatusCode.NoContent, await unflagged.Content.ReadAsStringAsync(Ct));
        }

        using (var twice = await PostAsync("/api/v1/inventory/exceptional-demand/unflag", line with { Reason = "Regular customer order" }, Planner))
        {
            twice.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }

        (await CopiedSaleAsync(candidate.OccurredAt, until: q => q == 100m)).ShouldBe(100m, "unflagged, the line counts again");
    }

    /// <summary>The sale quantity of the part in Forecasting's copy for the week of <paramref name="at"/>, after publishing.</summary>
    private async Task<decimal> CopiedSaleAsync(DateTimeOffset at, Func<decimal, bool> until)
    {
        var sale = -1m;
        for (var attempt = 0; attempt < 60 && !until(sale); attempt++)
        {
            (await JobRunner.RunAsync(_host.Services, "inventory.demand-publish", Ct)).ShouldBe(JobRunner.Succeeded);
            await Task.Delay(TimeSpan.FromMilliseconds(500), Ct);
            sale = await database.ScalarAsync<decimal?>(
                    """
                    SELECT sale_qty FROM forecast.demand_week_copy
                    WHERE warehouse_id = @warehouse AND part_id = @part AND week_start = (date_trunc('week', @at AT TIME ZONE 'Europe/Vilnius'))::date
                    """,
                    ("warehouse", _klp), ("part", _part), ("at", at)) ?? 0m;
        }

        return sale;
    }

    private async Task<T> GetAsync<T>(string path, TestUser user)
    {
        using var browser = _host.NewBrowser();
        using var response = await browser.GetAsync(path, bearer: _host.Token(user.Principal()));
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private async Task<HttpResponseMessage> PostAsync(string path, object body, TestUser user)
    {
        using var browser = _host.NewBrowser();
        var response = await browser.PostAsync(path, body, bearer: _host.Token(user.Principal()));
        await response.Content.LoadIntoBufferAsync(Ct);
        return response;
    }
}
