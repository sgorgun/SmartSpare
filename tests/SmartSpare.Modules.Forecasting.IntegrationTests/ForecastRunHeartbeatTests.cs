using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using SmartSpare.Infrastructure.Jobs;
using SmartSpare.Modules.Forecasting.Features.Runs;
using SmartSpare.Modules.Forecasting.Infrastructure.Monitoring;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;
using SmartSpare.Modules.Forecasting.Infrastructure.Runs;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// The forecast run's heartbeat on a login that needs a password (STAGE_8_PLAN 12.1 F31). In Azure the weekly run failed: the
/// heartbeat opened its own connection from the string read back from the run's context, from which Npgsql had removed the
/// password once the context's connection was open, so the first renewal threw "No password has been provided" and the run
/// ended Failed when it finished. Earlier tests never renewed a lease: the host tests' clock never advances, and the real-clock
/// demo run finishes before its first heartbeat. Here the real executor runs on the migrator login (SCRAM, password required)
/// with a fake clock moved past several heartbeats and the planning snapshot's 10-minute timeout, the path the Azure run took.
/// </summary>
[Trait("Category", "Integration")]
[Collection(ForecastingDatabaseGroup.Name)]
public sealed class ForecastRunHeartbeatTests(ForecastingDatabaseFixture database) : IAsyncLifetime
{
    private const short Hub = 3101;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await CleanAsync();
        await database.ExecuteAsync(
            "INSERT INTO forecast.warehouse_copy (warehouse_id, code, name, is_central_hub, is_archived, source_occurred_at) VALUES (@id, 'HBT', 'Heartbeat test hub', false, false, 'epoch')",
            ("id", Hub));
    }

    public async ValueTask DisposeAsync()
    {
        await CleanAsync();
        await database.ExecuteAsync("DELETE FROM forecast.warehouse_copy WHERE warehouse_id = @id", ("id", Hub));
    }

    [Fact]
    public async Task A_run_on_a_password_login_renews_its_lease_until_it_ends()
    {
        new NpgsqlConnectionStringBuilder(database.MigratorConnectionString).Password.ShouldNotBeNullOrEmpty("the login needs a password, as in Azure");
        var time = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var provider = Services(time);
        await using var scope = provider.CreateAsyncScope();
        var run = await database.ScalarAsync<long>("SELECT forecast.schedule_forecast_run('all')");

        var drain = scope.ServiceProvider.GetRequiredService<ForecastRunExecutor>().DrainAsync(Ct);
        var claimedUntil = await WaitForAsync(() => LeaseAsync(run), lease => lease is not null, "the run was not claimed");

        // The context's open connection no longer carries the password: what the heartbeat used to connect with.
        var context = scope.ServiceProvider.GetRequiredService<ForecastingDbContext>();
        new NpgsqlConnectionStringBuilder(context.Database.GetConnectionString()).Password.ShouldBeNull();

        // The clock moves on while we wait: the heartbeat's timer may start only after the claim this test saw.
        await WaitForAsync(() => LeaseAsync(run), lease => lease > claimedUntil, "the first heartbeat did not renew the lease (F31: its connection had no password)",
            () => time.Advance(TimeSpan.FromSeconds(5)));

        // Past the snapshot's timeout (no Inventory or Fleet answers here), with a heartbeat on the way every 30 seconds.
        for (var i = 0; i < 400 && !drain.IsCompleted; i++)
        {
            time.Advance(TimeSpan.FromSeconds(5));
            await Task.Delay(20, Ct);
        }

        var outcome = await drain;
        outcome.Executed.ShouldBe(1, "the run ends instead of failing on a renewal");
        outcome.Failed.ShouldHaveSingleItem().RunId.ShouldBe(run);
        (await database.ScalarAsync<string>("SELECT status::text FROM forecast.forecast_run WHERE id = @id", ("id", run))).ShouldBe("failed");
        (await database.ScalarAsync<string>("SELECT error_message FROM forecast.forecast_run WHERE id = @id", ("id", run)))
            .ShouldContain("did not answer the planning snapshot");
    }

    /// <summary>
    /// The weekly job exits with <see cref="JobRunner.Failed"/> when its run ends Failed (STAGE_8_PLAN 15.41 item 4). Before, it
    /// returned success after a snapshot timeout, so the cold Azure run of F29 showed as a succeeded job.
    /// </summary>
    [Fact]
    public async Task The_weekly_job_fails_when_its_run_ends_failed()
    {
        var time = new FakeTimeProvider(DateTimeOffset.UtcNow);
        await using var provider = Services(time);

        var job = JobRunner.RunAsync(provider, ForecastRunJob.JobName, Ct);
        for (var i = 0; i < 400 && !job.IsCompleted; i++)
        {
            time.Advance(TimeSpan.FromSeconds(5));
            await Task.Delay(20, Ct);
        }

        (await job).ShouldBe(JobRunner.Failed, "the run timed out waiting for the planning snapshot, so the job must not succeed");
        (await database.ScalarAsync<string>("SELECT status::text FROM forecast.forecast_run ORDER BY id DESC LIMIT 1")).ShouldBe("failed");
    }

    private ServiceProvider Services(FakeTimeProvider time)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMetrics();
        services.AddSingleton<TimeProvider>(time);
        ForecastingDatabase.Instance.AddTo(services, typeof(ForecastingModuleInstaller).Assembly, database.MigratorConnectionString, ForecastingDbContext.HistorySchema);
        services.AddScoped<Domain.LeadTimes.ILeadTimes, LeadTimes>();
        services.AddScoped<IModelStore, DatabaseModelStore>();
        services.AddSingleton<ForecastingMetrics>();
        services.AddSingleton<ForecastingMonitor>();
        services.AddScoped<ForecastComputation>();
        services.AddScoped<PlanningSnapshotStore>();
        services.AddScoped<ForecastRunStore>();
        services.AddScoped<ForecastRunExecutor>();
        services.AddJob<ForecastRunJob>();
        return services.BuildServiceProvider();
    }

    private async Task<DateTime?> LeaseAsync(long run)
    {
        await using var connection = new NpgsqlConnection(database.MigratorConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand("SELECT lease_expires_at FROM forecast.forecast_run WHERE id = @id", connection);
        command.Parameters.AddWithValue("id", run);
        return await command.ExecuteScalarAsync(Ct) is DateTime value ? value : null;
    }

    private static async Task<T> WaitForAsync<T>(Func<Task<T>> read, Func<T, bool> done, string failure, Action? tick = null)
    {
        var until = DateTime.UtcNow.AddSeconds(30);
        while (true)
        {
            var value = await read();
            if (done(value))
            {
                return value;
            }

            DateTime.UtcNow.ShouldBeLessThan(until, failure);
            tick?.Invoke();
            await Task.Delay(50, Ct);
        }
    }

    private async Task CleanAsync()
    {
        await database.ExecuteAsync("DELETE FROM forecast.forecast_run");
        await database.ExecuteAsync("DELETE FROM forecast.planning_snapshot");
        await database.ExecuteAsync("DELETE FROM forecast.outbox_message");
    }
}
