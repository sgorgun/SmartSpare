using Npgsql;
using SmartSpare.Host.IntegrationTests.Support;
using SmartSpare.Infrastructure.Jobs;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// The job <c>reporting.audit-purge</c> (#316; BA 2.8 and US18): run through <see cref="JobRunner"/> as in production,
/// it drops every audit partition older than 180 days and keeps the rest, and the application login can never ask for
/// a shorter retention. Single host and PostgreSQL 17.
/// </summary>
[Trait("Category", "Integration")]
[Collection(IdentityDatabaseGroup4.Name)]
public sealed class AuditPurgeJobTests(IdentityDatabaseFixture database) : IAsyncLifetime
{
    private const string Job = "reporting.audit-purge";

    private const string Bounds = """
        SELECT (regexp_match(pg_get_expr(c.relpartbound, c.oid), 'TO \(''([^'']+)''\)'))[1]::timestamptz AS upper_bound
        FROM pg_inherits i JOIN pg_class c ON c.oid = i.inhrelid
        WHERE i.inhparent = 'audit.audit_log'::regclass AND pg_get_expr(c.relpartbound, c.oid) <> 'DEFAULT'
        """;

    private const string Expired = $"SELECT count(*)::int FROM ({Bounds}) b WHERE b.upper_bound <= now() - interval '180 days'";

    private const string Kept = $"SELECT count(*)::int FROM ({Bounds}) b WHERE b.upper_bound > now() - interval '180 days'";

    private HostFactory _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task The_job_drops_the_partitions_older_than_180_days_and_keeps_the_rest()
    {
        var expiredBefore = await database.ScalarAsync<int>(Expired);
        var keptBefore = await database.ScalarAsync<int>(Kept);
        expiredBefore.ShouldBeGreaterThan(0, "the migrations create monthly partitions reaching back beyond 180 days");

        (await JobRunner.RunAsync(_host.Services, Job, Ct)).ShouldBe(JobRunner.Succeeded);

        (await database.ScalarAsync<int>(Expired)).ShouldBe(0);
        (await database.ScalarAsync<int>(Kept)).ShouldBe(keptBefore);
    }

    [Fact]
    public async Task The_application_login_cannot_shorten_the_retention()
    {
        await using var connection = new NpgsqlConnection(database.ApiConnectionString);
        await connection.OpenAsync(Ct);
        await using var call = new NpgsqlCommand("CALL audit.purge_expired(interval '30 days')", connection);

        var refused = await Should.ThrowAsync<PostgresException>(() => call.ExecuteNonQueryAsync(Ct));

        refused.SqlState.ShouldBe("22023");
        refused.MessageText.ShouldContain("at least 180 days");
    }
}
