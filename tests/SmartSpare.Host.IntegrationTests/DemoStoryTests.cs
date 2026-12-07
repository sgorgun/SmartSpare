using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// The forecasting demo story (STAGE_8_PLAN section 8, 15.37) told by the real pipeline: the demo fixture loads T001, runs
/// <see cref="DemoPipeline"/> (demand publish, training, forecast run) and the demo decisions of T002, as "Load demo data"
/// does, and these tests read what the latest run proposed. Nothing here is written by the test.
/// </summary>
[Trait("Category", "Integration")]
[Collection(DemoDatabaseGroup.Name)]
public sealed class DemoStoryTests(DemoDatabaseFixture database)
{
    private const string LatestRun = "(SELECT max(id) FROM forecast.forecast_run WHERE status = 'succeeded')";

    [Fact]
    public async Task CP_4821_yields_the_transfer_from_Klaipeda_to_Panevezys()
    {
        (await database.ScalarAsync<long>(
            $"""
            SELECT count(*) FROM forecast.recommendation r
            JOIN forecast.part_snapshot s ON s.part_id = r.part_id AND s.oem_part_number = 'CP-4821'
            JOIN inventory.warehouse d ON d.id = r.donor_warehouse_id AND d.code = 'KLP'
            JOIN inventory.warehouse h ON h.id = r.warehouse_id AND h.code = 'PNV'
            WHERE r.kind = 'transfer' AND r.forecast_run_id = {LatestRun}
            """)).ShouldBe(1L, "UC01: Panevėžys is short of CP-4821 and Klaipėda has the surplus");
    }

    [Fact]
    public async Task Panevezys_oil_and_fuel_filters_carry_the_maintenance_reserve_of_the_Lexion_cluster()
    {
        (await database.ScalarAsync<long>(
            $"""
            SELECT count(*) FROM forecast.series_plan p
            JOIN forecast.part_snapshot s ON s.part_id = p.part_id AND s.oem_part_number IN ('0011534571', '0011534580')
            JOIN inventory.warehouse h ON h.id = p.warehouse_id AND h.code = 'PNV'
            WHERE p.forecast_run_id = {LatestRun} AND p.maintenance_over_cover >= 12
            """)).ShouldBe(2L, "the 12 combines due for their 500 h service within the horizon each need one oil and one fuel filter");
    }

    [Fact]
    public async Task The_new_number_of_the_superseded_filter_is_forecast_from_the_pooled_history()
    {
        (await database.ScalarAsync<long>(
            $"""
            SELECT count(*) FROM forecast.series_plan p
            JOIN catalog.part_analogue a ON a.part_id = p.part_id AND a.link_type = 'supersedes' AND a.note LIKE '%demo story (8k)'
            WHERE p.forecast_run_id = {LatestRun} AND p.pooled AND p.mean_weekly_demand > 0
            """)).ShouldBeGreaterThan(0L, "10 weeks of its own history are pooled with the 94 weeks of the number it replaces");
    }

    [Fact]
    public async Task Showcase_series_served_by_the_model_rise_into_their_season()
    {
        // Per model-served showcase series with weeks both in and out of its profile inside the horizon: the mean forecast
        // in the profile against the mean outside it.
        var risen = await database.ScalarAsync<long>(
            $"""
            WITH profile (category, first_week, last_week) AS (VALUES
                ('BELTS', 1, 9), ('BEARINGS', 1, 9), ('SEALS', 1, 9), ('TINES', 10, 19), ('COULTERS', 10, 19), ('METERING', 10, 19),
                ('CHOPPER_BLADES', 26, 35), ('KNIVES', 26, 35), ('RASP_BARS', 26, 35), ('SHARES', 36, 44), ('DISCS', 36, 44)),
            series AS (
                SELECT p.warehouse_id, p.part_id,
                       avg(f.forecast_qty) FILTER (WHERE extract(week FROM f.week_start) BETWEEN pr.first_week AND pr.last_week) AS in_season,
                       avg(f.forecast_qty) FILTER (WHERE NOT extract(week FROM f.week_start) BETWEEN pr.first_week AND pr.last_week) AS off_season
                FROM forecast.series_plan p
                JOIN forecast.part_snapshot s ON s.part_id = p.part_id
                JOIN profile pr ON pr.category = s.category_code
                JOIN forecast.demand_forecast f ON f.forecast_run_id = p.forecast_run_id AND f.warehouse_id = p.warehouse_id AND f.part_id = p.part_id
                WHERE p.forecast_run_id = {LatestRun} AND p.method IN ('fasttree', 'tsb_fasttree') AND p.part_id % 8 = 0
                GROUP BY p.warehouse_id, p.part_id)
            SELECT count(*) FROM series WHERE off_season > 0 AND in_season >= 1.5 * off_season
            """);
        risen.ShouldBeGreaterThan(0L, "calendar and category features let the model learn the profile peaks the baselines cannot");
    }

    [Fact]
    public async Task The_demo_users_decided_most_proposals_and_the_attach_rate_is_measured_from_the_service_history()
    {
        var decided = await database.ScalarAsync<decimal>(
            $"SELECT round(avg(CASE WHEN status IN ('accepted', 'overridden') THEN 1.0 ELSE 0 END), 3) FROM forecast.recommendation WHERE forecast_run_id = {LatestRun}");
        decided.ShouldBeInRange(0.65m, 0.95m, "KPI-04: about 80 % accepted or overridden, some rejected, some left open");

        var (low, high) = (await database.ScalarAsync<decimal>("SELECT min(attach_rate) FROM forecast.snapshot_maintenance_input WHERE source = 'projected'"),
            await database.ScalarAsync<decimal>("SELECT max(attach_rate) FROM forecast.snapshot_maintenance_input WHERE source = 'projected'"));
        (low, high).ShouldSatisfyAllConditions(
            () => low.ShouldBeGreaterThan(0.6m, "not every due service becomes an order at the dealer, but most do"),
            () => high.ShouldBeLessThan(1m, "the imported service history leaves some due events without an order"));
    }
}
