using Npgsql;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// The forecast run's lifecycle in PostgreSQL (ADR 0035): the claim only one worker can win, the lease and its expiry, a run
/// interrupted too often that fails instead of staying running, and one active run per scope enforced by the database.
/// </summary>
[Trait("Category", "Integration")]
[Collection(ForecastingDatabaseGroup.Name)]
public sealed class ForecastRunLifecycleTests(ForecastingDatabaseFixture database) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await database.ExecuteAsync("DELETE FROM forecast.forecast_run");

    public async ValueTask DisposeAsync() => await database.ExecuteAsync("DELETE FROM forecast.forecast_run");

    [Fact]
    public async Task Of_two_concurrent_claims_exactly_one_wins()
    {
        var run = await database.ScalarAsync<long>("SELECT forecast.schedule_forecast_run('all')");
        await using var first = await OpenAsync();
        await using var second = await OpenAsync();
        await using var transaction = await first.BeginTransactionAsync(Ct);

        var won = await ClaimAsync(first, "worker-a", transaction);
        var lost = await ClaimAsync(second, "worker-b");   // the row is locked by the first claim: SKIP LOCKED passes it
        await transaction.CommitAsync(Ct);

        won.ShouldBe(run);
        lost.ShouldBeNull("the run is claimed once");
        (await database.ScalarAsync<string>("SELECT lease_owner FROM forecast.forecast_run WHERE id = @id", ("id", run))).ShouldBe("worker-a");
        (await ClaimAsync(second, "worker-b")).ShouldBeNull("a running run with a valid lease is not claimable");
    }

    [Fact]
    public async Task An_expired_lease_is_claimed_again_and_only_the_lease_owner_renews_or_finishes()
    {
        var run = await database.ScalarAsync<long>("SELECT forecast.schedule_forecast_run('all')");
        await using var connection = await OpenAsync();
        (await ClaimAsync(connection, "worker-a")).ShouldBe(run);
        await ExpireAsync(run);

        (await ClaimAsync(connection, "worker-b")).ShouldBe(run, "the worker that held it stopped; the next one resumes it");

        (await database.ScalarAsync<short>("SELECT attempts FROM forecast.forecast_run WHERE id = @id", ("id", run))).ShouldBe((short)2);
        (await database.ScalarAsync<bool>("SELECT forecast.renew_forecast_lease(@id, 'worker-a', 120)", ("id", run))).ShouldBeFalse("the old worker lost its lease");
        (await database.ScalarAsync<bool>("SELECT forecast.finish_forecast_run(@id, 'worker-a', NULL)", ("id", run))).ShouldBeFalse("only the lease's owner finishes the run");
        (await database.ScalarAsync<bool>("SELECT forecast.renew_forecast_lease(@id, 'worker-b', 120)", ("id", run))).ShouldBeTrue();
        (await database.ScalarAsync<bool>("SELECT forecast.finish_forecast_run(@id, 'worker-b', NULL)", ("id", run))).ShouldBeTrue();
        (await database.ScalarAsync<string>("SELECT status::text FROM forecast.forecast_run WHERE id = @id", ("id", run))).ShouldBe("succeeded");
        (await database.ScalarAsync<bool>("SELECT lease_owner IS NULL AND finished_at IS NOT NULL FROM forecast.forecast_run WHERE id = @id", ("id", run))).ShouldBeTrue();
    }

    [Fact]
    public async Task A_run_whose_worker_keeps_stopping_fails_instead_of_staying_running()
    {
        var run = await database.ScalarAsync<long>("SELECT forecast.schedule_forecast_run('all')");
        await using var connection = await OpenAsync();
        foreach (var worker in new[] { "worker-a", "worker-b", "worker-c" })
        {
            (await ClaimAsync(connection, worker)).ShouldBe(run);
            await ExpireAsync(run);   // the container died mid-run
        }

        (await ClaimAsync(connection, "worker-d")).ShouldBeNull("the third interruption ends the run; nothing is left to claim");

        (await database.ScalarAsync<string>("SELECT status::text FROM forecast.forecast_run WHERE id = @id", ("id", run))).ShouldBe("failed");
        (await database.ScalarAsync<string>("SELECT error_message FROM forecast.forecast_run WHERE id = @id", ("id", run))).ShouldContain("interrupted 3 times");
        (await database.ScalarAsync<long>("SELECT forecast.schedule_forecast_run('all')")).ShouldNotBe(run, "a new request starts a new run");
    }

    [Fact]
    public async Task The_database_keeps_one_active_run_per_scope_and_a_second_request_returns_it()
    {
        var first = await database.ScalarAsync<long>("SELECT forecast.schedule_forecast_run('all')");

        (await database.ScalarAsync<long>("SELECT forecast.schedule_forecast_run('all')")).ShouldBe(first, "a second request returns the pending run");
        var error = await Should.ThrowAsync<PostgresException>(() => database.ExecuteAsync(
            """
            INSERT INTO forecast.forecast_run (status, horizon_weeks, first_week, triggered_by, started_at, scope)
            VALUES ('pending', 12, DATE '2026-12-07', 'scheduler', NULL, 'all')
            """));
        (error.SqlState, error.ConstraintName).ShouldBe(("23505", "uq_forecast_run_active"), "enforced by the database, not only by the functions");
        (await database.ScalarAsync<long>("SELECT forecast.schedule_forecast_run('one-hub')")).ShouldNotBe(first, "another scope has its own run");
    }

    private async Task<NpgsqlConnection> OpenAsync()
    {
        var connection = new NpgsqlConnection(database.MigratorConnectionString);
        await connection.OpenAsync(Ct);
        return connection;
    }

    private static async Task<long?> ClaimAsync(NpgsqlConnection connection, string owner, NpgsqlTransaction? transaction = null)
    {
        await using var command = new NpgsqlCommand("SELECT forecast.claim_forecast_run(@owner, 120, 3)", connection, transaction);
        command.Parameters.AddWithValue("owner", owner);
        return await command.ExecuteScalarAsync(Ct) is long id ? id : null;
    }

    private async Task ExpireAsync(long run) =>
        await database.ExecuteAsync("UPDATE forecast.forecast_run SET lease_expires_at = now() - interval '1 second' WHERE id = @id", ("id", run));
}
