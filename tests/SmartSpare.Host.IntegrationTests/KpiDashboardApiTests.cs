using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Reporting;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// The KPI dashboard (STAGE_9_PLAN 1, PR 9b): every planning role reads the five KPIs in the BA's order from
/// <c>mart.kpi_dashboard()</c>, a warehouse keeper does not, KPI-01 is always the simulated figure, and a figure the database holds is
/// judged against its target.
/// <para>
/// The figures cover the whole database, so the class has its own copy instead of sharing a collection's: in a shared one the
/// stock that the stock and transfer tests leave behind (the ledger is immutable) is KPI-05's non-moving stock, and the
/// result depended on the order of the classes.
/// </para>
/// </summary>
[Trait("Category", "Integration")]
public sealed class KpiDashboardApiTests(IdentityDatabaseFixture database) : IClassFixture<IdentityDatabaseFixture>, IAsyncLifetime
{
    private const string Path = "/api/v1/reporting/kpis";

    private static readonly TestUser Planner = TestUser.Create("kpi.planner", [AppRoles.InventoryPlanner]);
    private static readonly TestUser BrandManager = TestUser.Create("kpi.brand", [AppRoles.BrandManager]);
    private static readonly TestUser Sponsor = TestUser.Create("kpi.sponsor", [AppRoles.Sponsor]);
    private static readonly TestUser Keeper = TestUser.Create("kpi.keeper", [AppRoles.WarehouseKeeper]);

    private HostFactory _host = null!;
    private long _runId;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };

        // The newest succeeded forecast run took three minutes: KPI-03 (at most 15 minutes) is met.
        _runId = await database.ScalarAsync<long>(
            "INSERT INTO forecast.forecast_run (horizon_weeks, first_week, triggered_by, status, started_at, finished_at, series_count) "
            + "VALUES (12, date_trunc('week', now())::date, 'scheduler', 'succeeded', now() - interval '3 minutes', now(), 140) RETURNING id");
    }

    public async ValueTask DisposeAsync()
    {
        await database.ExecuteAsync($"DELETE FROM forecast.forecast_run WHERE id = {_runId}");
        await _host.DisposeAsync();
    }

    [Fact]
    public async Task Every_planning_role_reads_the_five_kpis_in_order_and_a_keeper_does_not()
    {
        foreach (var user in new[] { Planner, BrandManager, Sponsor })
        {
            using var response = await GetAsync(user);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, user.UserName);
            var dashboard = (await response.Content.ReadFromJsonAsync<KpiDashboard>(Ct))!;
            dashboard.Kpis.Select(k => k.Code).ShouldBe(["KPI-01", "KPI-02", "KPI-03", "KPI-04", "KPI-05"], user.UserName);
            dashboard.Kpis.Select(k => k.Target).ShouldBe([92.0m, 10.0m, 15.0m, 80.0m, 10.0m]);
        }

        using var keeper = await GetAsync(Keeper);
        keeper.StatusCode.ShouldBe(HttpStatusCode.Forbidden, "a warehouse keeper has no Reporting.Kpi.View");
    }

    [Fact]
    public async Task The_fill_rate_is_simulated_and_the_newest_run_is_judged_against_fifteen_minutes()
    {
        using var response = await GetAsync(Planner);
        var kpis = (await response.Content.ReadFromJsonAsync<KpiDashboard>(Ct))!.Kpis.ToDictionary(k => k.Code);

        kpis["KPI-01"].Status.ShouldBe(KpiStatuses.NotMet);
        kpis["KPI-01"].Qualifier.ShouldBe(KpiQualifiers.Simulated);
        kpis["KPI-01"].Value.ShouldBe(82.38m);
        kpis["KPI-01"].Simulation!.Results[0].StockValueMillionEur.ShouldBe(5.41m, "a fill rate never stands without its stock value");
        kpis["KPI-01"].Basis.ShouldContain("simulation");

        var leadTime = kpis["KPI-03"];
        leadTime.Status.ShouldBe(KpiStatuses.Met);
        leadTime.Value!.Value.ShouldBeInRange(2.9m, 3.1m, "the run took three minutes");
        leadTime.SampleSize.ShouldBe(140, "the run's series");
        leadTime.Unit.ShouldBe("minutes");
        leadTime.Comparison.ShouldBe("AtMost");
        leadTime.SourceId.ShouldBe(_runId, "P3: the card names the run it comes from");

        // P2: forecast accuracy has no overall verdict; with no training on this database it has no data.
        kpis["KPI-02"].Status.ShouldBeOneOf(KpiStatuses.PerClass, KpiStatuses.NoData);
        kpis["KPI-02"].Value.ShouldBeNull();

        // #645: KPI-05 has no live figure here, and its simulated results stand apart from it, both with their own verdict.
        kpis["KPI-05"].Value.ShouldBeNull();
        kpis["KPI-05"].Simulation!.Results.Select(r => r.Status).ShouldBe([KpiStatuses.Met, KpiStatuses.NotMet]);
        kpis["KPI-05"].Simulation!.Note!.ShouldContain("only when the parts still sell at another hub");
        kpis["KPI-03"].Simulation.ShouldBeNull();
        kpis["KPI-04"].Simulation.ShouldBeNull();

        // Every other status is one the API documents; on this database nothing else has data to judge.
        kpis.Values.ShouldAllBe(k => k.Status == KpiStatuses.Met || k.Status == KpiStatuses.NotMet
                                     || k.Status == KpiStatuses.NoData
                                     || k.Status == KpiStatuses.PerClass);
    }

    /// <summary>#657: a purchase accepted in a batch counts in KPI-04 as before, and the individual decisions stand apart.</summary>
    [Fact]
    public async Task The_acceptance_kpi_counts_every_decision_and_shows_the_individual_ones_apart()
    {
        const string Decided =
            """
            INSERT INTO forecast.recommendation (forecast_run_id, kind, warehouse_id, part_id, supplier_id, base_demand_qty, maintenance_demand_qty, lead_time_buffer_qty,
                safety_stock_qty, available_qty, in_transit_qty, net_position_qty, recommended_qty, final_qty, estimated_cost_eur, status, decided_by, decided_at,
                decision_reason, decided_in_batch)
            SELECT @run, 'purchase', (SELECT min(id) FROM inventory.warehouse), 1, 1, 1, 0, 0, 0, 0, 0, -1, 1, d.qty, 1, d.status::forecast.recommendation_status,
                   gen_random_uuid(), now(), d.reason, d.batch
            FROM (VALUES ('accepted', 1, NULL, false), ('rejected', NULL, 'Not needed', false), ('accepted', 1, NULL, true), ('accepted', 1, NULL, true)) d (status, qty, reason, batch)
            """;
        await database.ExecuteAsync(Decided.Replace("@run", _runId.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal));
        try
        {
            await using var host = new HostFactory { ConnectionString = database.ApiConnectionString };
            using var response = await GetAsync(Planner, host);
            var kpis = (await response.Content.ReadFromJsonAsync<KpiDashboard>(Ct))!.Kpis.ToDictionary(k => k.Code);

            var acceptance = kpis["KPI-04"];
            (acceptance.Value, acceptance.SampleSize, acceptance.Target).ShouldBe((75.0m, 4, 80.0m), "the definition and the target are unchanged");
            acceptance.DecisionModes.ShouldBe(new KpiDecisionModes(2, 50.0m, 2));
            kpis["KPI-03"].DecisionModes.ShouldBeNull();
        }
        finally
        {
            await database.ExecuteAsync($"DELETE FROM forecast.recommendation WHERE forecast_run_id = {_runId}");
        }
    }

    /// <summary>
    /// #649: "DemoData" follows the demo dataset's own import batch, not a setting. Without it (a real installation) KPI-05
    /// is judged with no label; with it the same figure and verdict carry the label. KPI-03 is always computing time only.
    /// </summary>
    [Fact]
    public async Task Demo_data_is_said_only_while_the_demo_dataset_is_loaded_and_changes_no_figure()
    {
        var part = await database.ScalarAsync<long>(
            """
            INSERT INTO catalog.part (brand_id, oem_part_number, description, category_id, uom_id, unit_cost)
            SELECT (SELECT min(id) FROM catalog.brand), 'KPI-DEMO-649', 'Part of the KPI label test',
                   (SELECT min(id) FROM ref.part_category), (SELECT min(id) FROM ref.unit_of_measure), 1000000
            RETURNING id
            """);
        try
        {
            await database.ExecuteAsync(
                $"""
                INSERT INTO inventory.warehouse_part (warehouse_id, part_id, safety_stock_qty) SELECT min(id), {part}, 0 FROM inventory.warehouse;
                INSERT INTO inventory.stock_balance (warehouse_id, part_id, on_hand_qty) SELECT min(id), {part}, 1000 FROM inventory.warehouse;
                """);
            var real = await KpisAsync();
            real["KPI-05"].Status.ShouldBe(KpiStatuses.NotMet, "nearly all of the stock value had no demand in twelve months");
            real["KPI-05"].Qualifier.ShouldBeNull("no demo dataset is loaded");
            real["KPI-03"].Qualifier.ShouldBe(KpiQualifiers.ComputingTimeOnly);
            real["KPI-03"].Basis.ShouldContain("The planner's own work");
            real["KPI-01"].Qualifier.ShouldBe(KpiQualifiers.Simulated, "not a figure of the installation's data");

            await database.ExecuteAsync(
                "INSERT INTO raw.import_batch (source, file_name, file_sha256) "
                + "VALUES ('demand_history', 'kpi-label-649.csv', encode(sha256('demo-history-v1'::bytea), 'hex'))");
            var demo = await KpisAsync();
            demo["KPI-05"].Qualifier.ShouldBe(KpiQualifiers.DemoData);
            demo["KPI-05"].Status.ShouldBe(real["KPI-05"].Status);
            demo["KPI-05"].Value.ShouldBe(real["KPI-05"].Value);
            demo["KPI-05"].Target.ShouldBe(real["KPI-05"].Target);
            demo["KPI-03"].Qualifier.ShouldBe(KpiQualifiers.ComputingTimeOnly);
        }
        finally
        {
            await database.ExecuteAsync("DELETE FROM raw.import_batch WHERE file_name = 'kpi-label-649.csv'");
            await database.ExecuteAsync($"DELETE FROM inventory.stock_balance WHERE part_id = {part}");
            await database.ExecuteAsync($"DELETE FROM inventory.warehouse_part WHERE part_id = {part}");
            await database.ExecuteAsync($"DELETE FROM catalog.part WHERE id = {part}");
        }

        // A new host per read: the figures are cached for 30 seconds.
        async Task<Dictionary<string, KpiCard>> KpisAsync()
        {
            await using var host = new HostFactory { ConnectionString = database.ApiConnectionString };
            using var response = await GetAsync(Planner, host);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            return (await response.Content.ReadFromJsonAsync<KpiDashboard>(Ct))!.Kpis.ToDictionary(k => k.Code);
        }
    }

    private async Task<HttpResponseMessage> GetAsync(TestUser user, HostFactory? factory = null)
    {
        var host = factory ?? _host;
        using var browser = host.NewBrowser();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(Path, UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", host.Token(user.Principal()));
        var response = await browser.Client.SendAsync(request, Ct);
        await response.Content.LoadIntoBufferAsync(Ct);
        return response;
    }
}
