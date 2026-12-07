using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Runs;

/// <summary>
/// The forecast run's lifecycle in the database (ADR 0035): every transition is one of <c>db/sql/forecasting/0021</c>'s
/// functions, so the database decides who may start a run, who holds it and how it ends.
/// </summary>
internal sealed class ForecastRunStore(ForecastingDbContext db, ModuleConnectionString<ForecastingDbContext> connection)
{
    /// <summary>The lease a claim takes and a heartbeat renews.</summary>
    public static readonly TimeSpan Lease = TimeSpan.FromMinutes(2);

    /// <summary>How often a running run renews its lease.</summary>
    public static readonly TimeSpan Heartbeat = TimeSpan.FromSeconds(30);

    /// <summary>A run claimed this many times without finishing is failed.</summary>
    public const int MaxAttempts = 3;

    /// <summary>The scope of a run: all hubs.</summary>
    public const string AllHubs = "all";

    /// <summary>A user's request (the DB twin checks Forecasting.Run.Start); the scope's active run if there is one.</summary>
    public Task<long> StartAsync(CancellationToken cancellationToken) => ScalarAsync<long>("SELECT forecast.start_forecast_run(@scope) AS \"Value\"", cancellationToken,
        new NpgsqlParameter<string>("scope", AllHubs));

    /// <summary>The weekly job's request; the scope's active run if there is one.</summary>
    public Task<long> ScheduleAsync(CancellationToken cancellationToken) => ScalarAsync<long>("SELECT forecast.schedule_forecast_run(@scope) AS \"Value\"", cancellationToken,
        new NpgsqlParameter<string>("scope", AllHubs));

    /// <summary>Claims the oldest pending run, or one whose lease expired, for <paramref name="owner"/>; null when none is left.</summary>
    public Task<long?> ClaimAsync(string owner, CancellationToken cancellationToken) => ScalarAsync<long?>(
        "SELECT forecast.claim_forecast_run(@owner, @lease, @max) AS \"Value\"", cancellationToken,
        new NpgsqlParameter<string>("owner", owner), new NpgsqlParameter<int>("lease", (int)Lease.TotalSeconds), new NpgsqlParameter<int>("max", MaxAttempts));

    /// <summary>Ends the run as succeeded (no error) or failed; false when <paramref name="owner"/> no longer holds it.</summary>
    public Task<bool> FinishAsync(long runId, string owner, string? error, CancellationToken cancellationToken) => ScalarAsync<bool>(
        "SELECT forecast.finish_forecast_run(@id, @owner, @error) AS \"Value\"", cancellationToken,
        new NpgsqlParameter<long>("id", runId), new NpgsqlParameter<string>("owner", owner), new NpgsqlParameter("error", (object?)error ?? DBNull.Value));

    /// <summary>Removes what an interrupted attempt of the run wrote, so the run is computed again from scratch.</summary>
    public async Task ClearOutputsAsync(long runId, CancellationToken cancellationToken) =>
        await db.Database.ExecuteSqlRawAsync(
            "DELETE FROM forecast.demand_forecast WHERE forecast_run_id = @id; DELETE FROM forecast.series_plan WHERE forecast_run_id = @id; DELETE FROM forecast.run_issue WHERE forecast_run_id = @id; SELECT forecast.clear_run_recommendations(@id);",
            [new NpgsqlParameter<long>("id", runId)], cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Deletes the records of "try a series" calls older than 90 days (8g2d, STAGE_8_PLAN 15.36); every run applies it, so the
    /// weekly run keeps a record at most 97 days. Returns how many were deleted.
    /// </summary>
    public Task<int> PurgePredictionTriesAsync(CancellationToken cancellationToken) =>
        ScalarAsync<int>("SELECT forecast.purge_prediction_tries(90) AS \"Value\"", cancellationToken);

    /// <summary>The heartbeat, on its own connection (the run's context is busy computing); false when the lease was lost.</summary>
    public static async Task<bool> RenewAsync(string connectionString, long runId, string owner, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = new NpgsqlCommand("SELECT forecast.renew_forecast_lease(@id, @owner, @lease)", connection);
        command.Parameters.Add(new NpgsqlParameter<long>("id", runId));
        command.Parameters.Add(new NpgsqlParameter<string>("owner", owner));
        command.Parameters.Add(new NpgsqlParameter<int>("lease", (int)Lease.TotalSeconds));
        return (bool)(await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
    }

    /// <summary>
    /// The configured connection string of the run's context, for the heartbeat's own connection: never read back from the
    /// context, whose opened connection no longer carries the password (F31).
    /// </summary>
    public string ConnectionString => connection.Value;

    private async Task<T> ScalarAsync<T>(string sql, CancellationToken cancellationToken, params NpgsqlParameter[] parameters) =>
        (await db.Database.SqlQueryRaw<T>(sql, parameters).ToListAsync(cancellationToken).ConfigureAwait(false)).Single();
}
