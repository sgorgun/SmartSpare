using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Npgsql;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// Forecast runs as asynchronous request-reply (ADR 0035) through the single host: POST answers 202 with the run's address,
/// a request while a run is active returns that run, the module's trigger resumes a run whose lease expired and executes it
/// as a job (the jobs login, F10), and the run ends with a plain-language error (here: no training yet). Starting needs
/// Forecasting.Run.Start in the API and in the database.
/// </summary>
[Trait("Category", "Integration")]
[Collection(IdentityDatabaseGroup2.Name)]
public sealed class ForecastRunApiTests(IdentityDatabaseFixture database) : IAsyncLifetime
{
    private static readonly TestUser Planner = TestUser.Create("run.planner", [AppRoles.InventoryPlanner]);
    private static readonly TestUser BrandManager = TestUser.Create("run.brand", [AppRoles.BrandManager]);

    private HostFactory _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await database.ExecuteAsync("DELETE FROM forecast.forecast_run");
        _host = new HostFactory { ConnectionString = database.ApiConnectionString, JobsConnectionString = database.JobsConnectionString };
    }

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        await database.ExecuteAsync("DELETE FROM forecast.forecast_run; DELETE FROM forecast.planning_snapshot;");
    }

    [Fact]
    public async Task A_request_answers_with_the_active_run_and_the_run_ends_with_a_plain_error_once_its_lease_expired()
    {
        // A worker elsewhere holds the run: its lease is valid, so nothing here may execute it.
        var held = await database.ScalarAsync<long>(
            """
            INSERT INTO forecast.forecast_run (status, horizon_weeks, first_week, triggered_by, started_at, scope, lease_owner, lease_expires_at, attempts)
            VALUES ('running', 12, date_trunc('week', now())::date, 'scheduler', now(), 'all', 'worker-elsewhere', now() + interval '10 minutes', 1)
            RETURNING id
            """);

        using (var first = await SendAsync(HttpMethod.Post, "/api/v1/forecasting/runs", Planner))
        using (var second = await SendAsync(HttpMethod.Post, "/api/v1/forecasting/runs", Planner))
        {
            foreach (var response in new[] { first, second })
            {
                response.StatusCode.ShouldBe(HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync(Ct));
                response.Headers.Location!.ToString().ShouldBe($"/api/v1/forecasting/runs/{held}", "a request while a run is active returns that run");
                (await response.Content.ReadFromJsonAsync<ForecastRunDto>(Ct))!.Status.ShouldBe("Running");
            }
        }

        // The worker stopped: its lease expires, and the next request lets this host's trigger resume the run.
        await database.ExecuteAsync("UPDATE forecast.forecast_run SET lease_expires_at = now() - interval '1 second' WHERE id = @id", ("id", held));
        using (var resume = await SendAsync(HttpMethod.Post, "/api/v1/forecasting/runs", Planner))
        {
            resume.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        }

        var run = await WaitForEndAsync(held);
        run.Status.ShouldBe("Failed");
        run.Error.ShouldNotBeNull().ShouldContain("No training", Case.Insensitive);
        run.Attempts.ShouldBe(2, "claimed once elsewhere and once here");
        (await database.ScalarAsync<bool>("SELECT lease_owner IS NULL FROM forecast.forecast_run WHERE id = @id", ("id", held))).ShouldBeTrue("a finished run holds no lease");
    }

    [Fact]
    public async Task Starting_needs_the_run_permission_in_the_api_and_in_the_database_and_a_missing_run_is_404()
    {
        using (var refused = await SendAsync(HttpMethod.Post, "/api/v1/forecasting/runs", BrandManager))
        {
            refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden, "a brand manager reads forecasts but does not run them");
        }

        using (var missing = await SendAsync(HttpMethod.Get, "/api/v1/forecasting/runs/999999999", BrandManager))
        {
            missing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
            (await Problem.ReadAsync(missing)).Code.ShouldBe("Forecasting.RunNotFound");
        }

        (await database.ScalarAsync<long>("SELECT count(*) FROM forecast.planning_policy")).ShouldBe(1, "a run could be stored");
        await using var connection = new NpgsqlConnection(database.ApiConnectionString);
        await connection.OpenAsync(Ct);
        await using var transaction = await connection.BeginTransactionAsync(Ct);
        await using (var session = new NpgsqlCommand(
            "SELECT set_config('app.user_id', @u, true), set_config('app.user_permissions', @p, true)", connection, transaction))
        {
            session.Parameters.AddWithValue("u", BrandManager.Id.ToString());
            session.Parameters.AddWithValue("p", string.Join(',', DefaultRoles.Bundles[AppRoles.BrandManager]));
            await session.ExecuteNonQueryAsync(Ct);
        }

        await using var start = new NpgsqlCommand("SELECT forecast.start_forecast_run('all')", connection, transaction);
        (await Should.ThrowAsync<PostgresException>(() => start.ExecuteScalarAsync(Ct))).SqlState.ShouldBe("SS301", "the endpoint's permission is checked by the database too");
    }

    private async Task<ForecastRunDto> WaitForEndAsync(long id)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(90);
        while (true)
        {
            using var response = await SendAsync(HttpMethod.Get, $"/api/v1/forecasting/runs/{id}", Planner);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            var run = (await response.Content.ReadFromJsonAsync<ForecastRunDto>(Ct))!;
            if (run.Status is "Succeeded" or "Failed" || DateTimeOffset.UtcNow > deadline)
            {
                return run;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500), Ct);
        }
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, TestUser user)
    {
        using var browser = _host.NewBrowser();
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _host.Token(user.Principal()));
        var response = await browser.Client.SendAsync(request, Ct);
        await response.Content.LoadIntoBufferAsync(Ct);
        return response;
    }
}
