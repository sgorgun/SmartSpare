using SmartSpare.Host.IntegrationTests.Support;
using SmartSpare.Infrastructure.Jobs;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// The single host's jobs connect as <c>smartspare_jobs</c> (STAGE_8_PLAN 12.1 F10, #395): its API requests use
/// <c>smartspare_api</c> (<c>app_write</c> only), which may not store model versions, so before the fix the Sunday
/// <c>forecasting.train</c> failed once its computation was done. Here the real job runs through <see cref="JobRunner"/>, as Quartz
/// runs it, on a small demand history in Forecasting's copy.
/// </summary>
[Trait("Category", "Integration")]
[Collection(IdentityDatabaseGroup4.Name)]
public sealed class JobLoginTests(IdentityDatabaseFixture database) : IAsyncLifetime
{
    private static readonly short[] Hubs = [93, 94];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync() =>
        await database.ExecuteAsync(
            """
            DELETE FROM forecast.ml_model_version;
            DELETE FROM forecast.demand_week_copy WHERE warehouse_id = ANY(@hubs);
            DELETE FROM forecast.demand_week_revision WHERE warehouse_id = ANY(@hubs);
            DELETE FROM forecast.warehouse_copy WHERE warehouse_id = ANY(@hubs);
            """,
            ("hubs", Hubs));

    [Fact]
    public async Task Only_the_jobs_login_stores_model_versions()
    {
        (await database.ScalarAsync<bool>("SELECT has_table_privilege('smartspare_jobs', 'forecast.ml_model_version', 'INSERT')"))
            .ShouldBeTrue("the jobs login holds app_ml");
        (await database.ScalarAsync<bool>("SELECT has_table_privilege('smartspare_api', 'forecast.ml_model_version', 'INSERT')"))
            .ShouldBeFalse("the API login (every user request) does not");
    }

    [Fact]
    public async Task The_weekly_training_runs_in_the_single_host_and_stores_its_versions()
    {
        await SeedDemandAsync();
        await using var host = new HostFactory { ConnectionString = database.ApiConnectionString, JobsConnectionString = database.JobsConnectionString };

        var exitCode = await JobRunner.RunAsync(host.Services, "forecasting.train", Ct);

        exitCode.ShouldBe(JobRunner.Succeeded, "the training stores its results as the jobs login");
        (await database.ScalarAsync<long>("SELECT count(*) FROM forecast.ml_model_version WHERE status IN ('active', 'rejected')"))
            .ShouldBeGreaterThan(0, "a version per demand class went through promote_model");
    }

    /// <summary>2 hubs x 8 parts over the 104 complete weeks before this week (Europe/Vilnius), seeded as ModelTrainerTests does.</summary>
    private async Task SeedDemandAsync()
    {
        await database.ExecuteAsync(
            """
            INSERT INTO forecast.warehouse_copy (warehouse_id, code, name, is_central_hub, is_archived, source_occurred_at)
            SELECT h, 'TJ' || h, 'Test hub ' || h, false, false, now() FROM unnest(@hubs) AS h
            ON CONFLICT (warehouse_id) DO NOTHING;
            """,
            ("hubs", Hubs));
        var vilnius = TimeZoneInfo.FindSystemTimeZoneById("Europe/Vilnius");
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, vilnius).DateTime);
        var thisMonday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var random = new Random(11);
        for (var week = 0; week < 104; week++)
        {
            var parts = new List<long>();
            var sale = new List<decimal>();
            foreach (var part in Enumerable.Range(1, 8))
            {
                if (random.NextDouble() < (part <= 4 ? 0.3 : 0.8))
                {
                    parts.Add(-9100 - part);
                    sale.Add(random.Next(1, part <= 4 ? 4 : 9));
                }
            }

            foreach (var hub in Hubs)
            {
                await database.ExecuteAsync(
                    "SELECT forecast.apply_demand_week(@hub, @week, 1, @parts, @sale, @zero, @zero)",
                    ("hub", hub), ("week", thisMonday.AddDays(-7 * (104 - week))), ("parts", parts.ToArray()), ("sale", sale.ToArray()),
                    ("zero", parts.Select(_ => 0m).ToArray()));
            }
        }
    }
}
