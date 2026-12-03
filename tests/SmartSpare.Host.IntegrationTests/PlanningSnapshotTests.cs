using System.Security.Cryptography;
using SmartSpare.Infrastructure.Jobs;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// The planning snapshot across the modules (STAGE_8_PLAN 2.2, PR 8g1a2): Forecasting asks with <c>PlanningSnapshotRequested</c>,
/// Inventory answers every active hub with <c>StockPositionsCaptured</c>, and the snapshot completes with the positions and
/// the planner's levels as of the request (14.2). The job <c>forecasting.planning-snapshot</c> drives it end to end.
/// </summary>
[Trait("Category", "Integration")]
[Collection(IdentityDatabaseGroup.Name)]
public sealed class PlanningSnapshotTests(IdentityDatabaseFixture database) : IAsyncLifetime
{
    private readonly string _tag = "PS" + Convert.ToHexString(RandomNumberGenerator.GetBytes(3));

    private HostFactory _host = null!;

    private FleetSeed _seed = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };
        _seed = new FleetSeed(database, _tag);
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task Every_active_hub_answers_and_the_snapshot_keeps_the_positions_and_the_planners_levels()
    {
        var (_, oil, _) = await _seed.MachineWithStockedKitAsync("S", oilOnHand: 50, filterOnHand: 5);
        // Forecasting's warehouse copy as WarehouseCatalogChanged keeps it; a planner set the oil's levels at KLP.
        await database.ExecuteAsync(
            """
            INSERT INTO forecast.warehouse_copy (warehouse_id, code, name, is_central_hub, is_archived, source_occurred_at)
            SELECT id, code, name, is_central_hub, is_archived, now() FROM inventory.warehouse
            ON CONFLICT (warehouse_id) DO UPDATE SET is_archived = EXCLUDED.is_archived
            """);
        await database.ExecuteAsync(
            """
            UPDATE inventory.warehouse_part SET safety_stock_qty = 7, levels_set_by = @planner, levels_set_at = now()
            WHERE part_id = @oil AND warehouse_id = (SELECT id FROM inventory.warehouse WHERE code = 'KLP')
            """,
            ("planner", Guid.NewGuid()), ("oil", oil));

        (await JobRunner.RunAsync(_host.Services, "forecasting.planning-snapshot", Ct)).ShouldBe(JobRunner.Succeeded);

        var snapshot = await database.ScalarAsync<long>("SELECT max(id) FROM forecast.planning_snapshot WHERE NOT is_backtest");
        (await database.ScalarAsync<string>("SELECT status FROM forecast.planning_snapshot WHERE id = @s", ("s", snapshot))).ShouldBe("complete");
        (await database.ScalarAsync<bool>(
                """
                SELECT (SELECT count(*) FROM forecast.snapshot_answer WHERE snapshot_id = @s AND source = 'stock')
                       = (SELECT cardinality(expected_hubs) FROM forecast.planning_snapshot WHERE id = @s)
                   AND cardinality((SELECT expected_hubs FROM forecast.planning_snapshot WHERE id = @s))
                       = (SELECT count(*) FROM inventory.warehouse WHERE NOT is_archived)
                """,
                ("s", snapshot)))
            .ShouldBeTrue("every active hub answered once");
        (await database.ScalarAsync<bool>(
                """
                SELECT i.available_qty = 50 AND i.safety_stock_qty = 7 AND i.levels_set_by_planner AND i.levels_set_by = 'Unknown employee'
                       AND i.levels_set_at IS NOT NULL
                FROM forecast.snapshot_stock_input i JOIN inventory.warehouse w ON w.id = i.warehouse_id
                WHERE i.snapshot_id = @s AND w.code = 'KLP' AND i.part_id = @oil
                """,
                ("s", snapshot), ("oil", oil)))
            .ShouldBeTrue("the snapshot keeps the position and the planner's mark as of the request");
    }
}
