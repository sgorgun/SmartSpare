using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using SmartSpare.ApiContracts.Forecasting;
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

    /// <summary>The inventory planner of the demo: reads the models and may try a series.</summary>
    private const string Planner = "ignas.zukauskas";

    /// <summary>
    /// UC01 on the demo data: Panevėžys is short of CP-4821 and the run proposes a transfer to it. At the size production
    /// loads (2,000 SKUs) the donor is Klaipėda, on every date. Below it the test accepts any donor, a hub the engine found
    /// with a surplus (owner's decision of 12 December 2026, #558): with fewer SKUs a nearer hub can hold the unit or two
    /// Panevėžys lacks, and the engine rightly takes it from the nearer donor (3 January 2027 at 200 SKUs: one unit from
    /// Šiauliai).
    /// </summary>
    [Fact]
    public async Task CP_4821_yields_a_transfer_to_Panevezys_from_Klaipeda_at_the_production_size()
    {
        var donors = await database.RowsAsync(
            $"""
            SELECT d.code FROM forecast.recommendation r
            JOIN forecast.part_snapshot s ON s.part_id = r.part_id AND s.oem_part_number = 'CP-4821'
            JOIN inventory.warehouse d ON d.id = r.donor_warehouse_id
            JOIN inventory.warehouse h ON h.id = r.warehouse_id AND h.code = 'PNV'
            WHERE r.kind = 'transfer' AND r.forecast_run_id = {LatestRun}
            ORDER BY r.id
            """,
            r => r.GetString(0));
        donors.ShouldNotBeEmpty("UC01: Panevėžys is short of CP-4821 and another hub has the surplus");
        if (database.Parts >= DemoDatabaseFixture.ProductionParts)
        {
            donors.Count(d => d == "KLP").ShouldBe(1, $"UC01 at {database.Parts} SKUs: Klaipėda has the surplus (donors: {string.Join(", ", donors)})");
        }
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

    /// <summary>
    /// The gate's verdict as the Models screen reports it (owner's decision of 11 December 2026, #558): every stored verdict
    /// is the pre-registered rule applied to its own figures (the served policy at least 10 % below the best benchmark,
    /// ADR 0034 amendment 6), the API reports it unchanged, and only a promoted class serves the model or the combination.
    /// It holds whatever the verdict is, on any date and at any size.
    /// </summary>
    [Fact]
    public async Task The_gate_verdict_is_reported_as_its_rule_decides_and_only_a_promoted_class_serves_the_model()
    {
        var gates = await database.RowsAsync(
            """
            SELECT g.model_version_id, v.demand_class_code, g.passed, g.policy_rmsse, g.benchmark_rmsse
            FROM forecast.policy_gate g JOIN forecast.ml_model_version v ON v.id = g.model_version_id ORDER BY g.model_version_id
            """,
            r => (Version: r.GetInt32(0), Class: r.IsDBNull(1) ? "*" : r.GetString(1), Passed: r.GetBoolean(2), Policy: r.GetDecimal(3),
                Benchmark: r.IsDBNull(4) ? (decimal?)null : r.GetDecimal(4)));
        gates.ShouldNotBeEmpty("the demo pipeline trains and gates every demand class");

        await using var host = await HostAtTheDatabaseDateAsync();
        using var browser = await SignedInAsync(host);
        foreach (var gate in gates)
        {
            gate.Benchmark.ShouldNotBeNull($"class {gate.Class}: the gate compares with the best benchmark");
            gate.Passed.ShouldBe(gate.Policy <= gate.Benchmark.Value * 0.9m, $"class {gate.Class}: policy {gate.Policy} against benchmark {gate.Benchmark}");
            using var response = await browser.GetAsync($"/api/v1/forecasting/models/{gate.Version}");
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            var details = await response.Content.ReadFromJsonAsync<ModelVersionDetails>(TestContext.Current.CancellationToken);
            details.ShouldNotBeNull().GatePassed.ShouldBe(gate.Passed, $"the Models screen reports class {gate.Class}'s verdict as stored");
        }

        (await database.ScalarAsync<long>(
            $"""
            SELECT count(*) FROM forecast.series_plan p
            WHERE p.forecast_run_id = {LatestRun} AND p.method IN ('fasttree', 'tsb_fasttree')
              AND NOT EXISTS (SELECT 1 FROM forecast.policy_gate g JOIN forecast.ml_model_version v ON v.id = g.model_version_id
                              WHERE v.demand_class_code = p.demand_class_code AND g.passed)
            """)).ShouldBe(0L, "a class the gate did not promote serves its series' best baselines, never the model");
    }

    /// <summary>
    /// The seasonal showcase where the demo shows it (owner's decisions of 11 and 12 December 2026, #558, which withdrew the
    /// claim that model-served series rise into their season): "Try a series" on a showcase part's own weekly history, with
    /// its hub and category, returns the model's forecast beside the served one, labelled by the gate. <b>The rule:</b> for
    /// at least two thirds of the showcase series tried (6 of 9), the model's comparison forecast averages higher over the
    /// horizon's weeks inside the part's season than over its weeks outside it. The rule was chosen after observing the
    /// comparison forecast (17 of 18 series higher in season at 2,000 SKUs on 3 January and 16 February 2027) and describes
    /// it; it is not a hypothesis test, and it names no multiplier. It replaces the first wording, "at least 1.5 times higher
    /// in season for at least one series", which failed on those dates (best 1.42 and 1.26) and is withdrawn. The showcase
    /// series are the parts of the seasonal categories with <c>part_id % 8 = 0</c> (T001) whose 12 weeks reach into and out
    /// of their season, most demand inside their season first; nine, within the endpoint's 10 calls a minute.
    /// </summary>
    [Fact]
    public async Task Try_a_series_shows_the_model_higher_in_season_for_most_showcase_series_labelled_by_the_gate()
    {
        var series = await database.RowsAsync(
            """
            WITH profile (category, first_week, last_week) AS (VALUES
                ('BELTS', 1, 9), ('BEARINGS', 1, 9), ('SEALS', 1, 9), ('TINES', 10, 19), ('COULTERS', 10, 19), ('METERING', 10, 19),
                ('CHOPPER_BLADES', 26, 35), ('KNIVES', 26, 35), ('RASP_BARS', 26, 35), ('SHARES', 36, 44), ('DISCS', 36, 44)),
            horizon AS (SELECT extract(week FROM date_trunc('week', current_date)::date + 7 * k)::int AS wk FROM generate_series(0, 11) k),
            candidate AS (
                SELECT s.part_id, s.category_code, pr.first_week, pr.last_week
                FROM forecast.part_snapshot s JOIN profile pr ON pr.category = s.category_code
                WHERE s.part_id % 8 = 0
                  AND EXISTS (SELECT 1 FROM horizon h WHERE h.wk BETWEEN pr.first_week AND pr.last_week)
                  AND EXISTS (SELECT 1 FROM horizon h WHERE NOT h.wk BETWEEN pr.first_week AND pr.last_week)),
            week AS (SELECT date_trunc('week', current_date)::date - 7 * k AS wk FROM generate_series(1, 104) k),
            series AS (
                SELECT c.part_id, w.warehouse_id, w.code AS hub, c.category_code, c.first_week, c.last_week,
                       array_agg(coalesce(d.sale_qty + d.repair_qty, 0) ORDER BY wk.wk) AS weeks,
                       coalesce(sum(d.sale_qty + d.repair_qty) FILTER (WHERE extract(week FROM wk.wk) BETWEEN c.first_week AND c.last_week), 0) AS in_season
                FROM candidate c CROSS JOIN forecast.warehouse_copy w CROSS JOIN week wk
                LEFT JOIN forecast.demand_week_copy d ON d.part_id = c.part_id AND d.warehouse_id = w.warehouse_id AND d.week_start = wk.wk
                WHERE NOT w.is_archived
                GROUP BY c.part_id, w.warehouse_id, w.code, c.category_code, c.first_week, c.last_week)
            SELECT hub, category_code, first_week, last_week, weeks FROM series WHERE in_season > 0
            ORDER BY in_season DESC, part_id, warehouse_id LIMIT 9
            """,
            r => (Hub: r.GetString(0), Category: r.GetString(1), First: r.GetInt32(2), Last: r.GetInt32(3), Weeks: r.GetFieldValue<decimal[]>(4)));
        series.ShouldNotBeEmpty("showcase parts with demand inside their season exist on every date (T001)");

        await using var host = await HostAtTheDatabaseDateAsync();
        using var browser = await SignedInAsync(host);
        var token = await browser.AntiforgeryTokenAsync();
        var seen = new List<string>();
        var higher = 0;
        foreach (var s in series)
        {
            using var response = await browser.PostAsync("/api/v1/forecasting/predictions", new PredictionRequest(s.Weeks, s.Hub, s.Category), token);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, $"{s.Category} at {s.Hub}");
            var result = (await response.Content.ReadFromJsonAsync<PredictionResult>(TestContext.Current.CancellationToken)).ShouldNotBeNull();
            var comparison = result.Comparison.ShouldNotBeNull("the model scores the series for comparison");
            comparison.Label.ShouldBe(comparison.Promoted ? "promoted by the gate" : "not promoted by the gate — for comparison");

            var inSeason = new List<decimal>();
            var offSeason = new List<decimal>();
            foreach (var (week, model) in result.Weeks.Zip(comparison.Model))
            {
                var iso = ISOWeek.GetWeekOfYear(week.WeekStart.ToDateTime(TimeOnly.MinValue));
                (iso >= s.First && iso <= s.Last ? inSeason : offSeason).Add(model);
            }

            var (inside, outside) = (inSeason.Count > 0 ? inSeason.Average() : 0m, offSeason.Count > 0 ? offSeason.Average() : 0m);
            seen.Add(string.Create(CultureInfo.InvariantCulture, $"{s.Category}@{s.Hub}: {inside:0.###} in season, {outside:0.###} out"));
            inSeason.ShouldNotBeEmpty($"{s.Category}@{s.Hub}: the horizon reaches into the season");
            offSeason.ShouldNotBeEmpty($"{s.Category}@{s.Hub}: the horizon reaches out of the season");
            if (inside > outside)
            {
                higher++;
            }
        }

        (3 * higher).ShouldBeGreaterThanOrEqualTo(
            2 * series.Count,
            $"the comparison forecast is higher in season for {higher} of {series.Count} showcase series, at least two thirds required: " + string.Join("; ", seen));
    }

    /// <summary>
    /// The host with its clock at the database's: on a key date the database runs under libfaketime (tools/demo_dates.sh),
    /// and "Try a series" dates its forecast weeks from the host's clock, so both must agree.
    /// </summary>
    private async Task<HostFactory> HostAtTheDatabaseDateAsync()
    {
        var host = new HostFactory { ConnectionString = database.ApiConnectionString };
        host.Time.SetUtcNow(new DateTimeOffset(DateTime.SpecifyKind(await database.ScalarAsync<DateTime>("SELECT now() AT TIME ZONE 'UTC'"), DateTimeKind.Utc)));
        return host;
    }

    private static async Task<Browser> SignedInAsync(HostFactory host)
    {
        var browser = host.NewBrowser();
        using var login = await browser.LoginAsync(Planner, DemoDatabaseFixture.Password);
        login.StatusCode.ShouldBe(HttpStatusCode.NoContent, $"{Planner} signs in with the demo password");
        return browser;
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
