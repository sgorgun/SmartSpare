using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// One part's series at one hub (#662): the weeks without demand are zeros, the unfinished week is no history (the week
/// boundary of the forecasting input, Europe/Vilnius), and a part without any history stays 404.
/// </summary>
[Trait("Category", "Integration")]
[Collection(IdentityDatabaseGroup2.Name)]
public sealed class SeriesApiTests(IdentityDatabaseFixture database) : IAsyncLifetime
{
    private const short Hub = 77;
    private const long Part = -7701;

    private static readonly TestUser Planner = TestUser.Create("series.planner", [AppRoles.InventoryPlanner]);

    private HostFactory _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task Every_week_from_the_first_demand_to_the_last_finished_week_is_in_the_history()
    {
        var local = TimeZoneInfo.ConvertTime(_host.Time.GetUtcNow(), TimeZoneInfo.FindSystemTimeZoneById("Europe/Vilnius"));
        var today = DateOnly.FromDateTime(local.DateTime);
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        await database.ExecuteAsync(
            """
            DELETE FROM forecast.demand_week_copy WHERE warehouse_id = @hub;
            INSERT INTO forecast.demand_week_copy (warehouse_id, week_start, part_id, sale_qty, repair_qty, planned_kit_qty)
            VALUES (@hub, @monday - 42, @part, 2, 1, 0), (@hub, @monday - 21, @part, 0, 4, 2), (@hub, @monday, @part, 9, 0, 0);
            """, ("hub", Hub), ("part", Part), ("monday", monday));

        using var response = await GetAsync(Part);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var history = (await response.Content.ReadFromJsonAsync<SeriesView>(Ct)).ShouldNotBeNull().History;

        history.Select(w => w.WeekStart).ShouldBe(Enumerable.Range(1, 6).Reverse().Select(n => monday.AddDays(-7 * n)));
        history.Select(w => w.Demand).ShouldBe([3m, 0m, 0m, 4m, 0m, 0m]);
        history.Select(w => w.PlannedKits).ShouldBe([0m, 0m, 0m, 2m, 0m, 0m]);
        (await database.ScalarAsync<long>("SELECT count(*) FROM forecast.demand_week_copy WHERE warehouse_id = @hub", ("hub", Hub)))
            .ShouldBe(3L, "the zeros are shown, never stored");
    }

    [Fact]
    public async Task A_part_without_any_history_is_404()
    {
        using var response = await GetAsync(-7799);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await Problem.ReadAsync(response)).Code.ShouldBe("Forecasting.SeriesNotFound");
    }

    private async Task<HttpResponseMessage> GetAsync(long part)
    {
        using var browser = _host.NewBrowser();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri($"/api/v1/forecasting/series?warehouseId={Hub}&partId={part}", UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _host.Token(Planner.Principal()));
        var response = await browser.Client.SendAsync(request, Ct);
        await response.Content.LoadIntoBufferAsync(Ct);
        return response;
    }
}
