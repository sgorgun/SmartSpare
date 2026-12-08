using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Reporting;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// The KPI dashboard (STAGE_9_PLAN 1, PR 9b): every planning role reads the five KPIs in the BA's order from
/// <c>mart.kpi_dashboard()</c>, a warehouse keeper does not, KPI-01 is never measured, and a figure the database holds is
/// judged against its target.
/// </summary>
[Trait("Category", "Integration")]
[Collection(IdentityDatabaseGroup5.Name)]
public sealed class KpiDashboardApiTests(IdentityDatabaseFixture database) : IAsyncLifetime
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
    public async Task The_fill_rate_is_not_measured_and_the_newest_run_is_judged_against_fifteen_minutes()
    {
        using var response = await GetAsync(Planner);
        var kpis = (await response.Content.ReadFromJsonAsync<KpiDashboard>(Ct))!.Kpis.ToDictionary(k => k.Code);

        kpis["KPI-01"].Status.ShouldBe(KpiStatuses.NotMeasured);
        kpis["KPI-01"].Value.ShouldBeNull();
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

        // Every other status is one the API documents; on this database nothing else has data to judge.
        kpis.Values.ShouldAllBe(k => k.Status == KpiStatuses.Met || k.Status == KpiStatuses.NotMet
                                     || k.Status == KpiStatuses.NoData || k.Status == KpiStatuses.NotMeasured
                                     || k.Status == KpiStatuses.PerClass);
    }

    private async Task<HttpResponseMessage> GetAsync(TestUser user)
    {
        using var browser = _host.NewBrowser();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(Path, UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _host.Token(user.Principal()));
        var response = await browser.Client.SendAsync(request, Ct);
        await response.Content.LoadIntoBufferAsync(Ct);
        return response;
    }
}
