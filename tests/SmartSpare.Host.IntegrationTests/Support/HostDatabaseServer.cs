extern alias runner;

using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Testcontainers.PostgreSql;
using runner::SmartSpare.MigrationRunner;

namespace SmartSpare.Host.IntegrationTests.Support;

/// <summary>
/// One PostgreSQL 17 server for the host tests (STAGE_8_PLAN 15.20 item 3, #386): bootstrapped and migrated once, exactly as
/// the migration runner does it, into the database <c>smartspare</c>, which then becomes a read-only template
/// (<c>IS_TEMPLATE</c>, <c>ALLOW_CONNECTIONS false</c>: nothing connects to it during the tests). Each test collection gets
/// its own copy (<c>CREATE DATABASE ... TEMPLATE</c>), so the collections run in parallel without sharing data. A copy does not
/// inherit the database-level grants, so they are re-applied from the bootstrap script the runner uses for real databases.
/// </summary>
internal static partial class HostDatabaseServer
{
    private const string Template = "smartspare";

    /// <summary>How much of the server's log a failure message shows.</summary>
    private const int LogLines = 60;

    private static readonly Lazy<Task<Server>> Shared = new(StartAsync, LazyThreadSafetyMode.ExecutionAndPublication);

    private static readonly SemaphoreSlim CopyLock = new(1, 1);

    private static int _copies;

    /// <summary>The running server: its container, the runner's options (logins and passwords) and the admin connection.</summary>
    internal sealed record Server(PostgreSqlContainer Container, MigrationRunnerOptions Options)
    {
        public string Admin(string database) =>
            new NpgsqlConnectionStringBuilder(Container.GetConnectionString()) { Database = database }.ConnectionString;
    }

    public static Task<Server> GetAsync() => Shared.Value;

    /// <summary>A new copy of the template with the bootstrap's database grants; returns its name.</summary>
    public static async Task<string> CopyAsync(CancellationToken cancellationToken)
    {
        var server = await GetAsync();
        var name = string.Create(CultureInfo.InvariantCulture, $"smartspare_c{Interlocked.Increment(ref _copies)}");
        await CopyLock.WaitAsync(cancellationToken);
        try
        {
            await using var admin = new NpgsqlConnection(server.Admin("postgres"));
            await admin.OpenAsync(cancellationToken);
            await ExecuteAsync(admin, $"CREATE DATABASE {name} TEMPLATE {Template} OWNER smartspare_owner", cancellationToken);
            foreach (var statement in DatabaseGrants(server.Options))
            {
                await ExecuteAsync(admin, DatabaseName().Replace(statement, "DATABASE " + name), cancellationToken);
            }
        }
        finally
        {
            CopyLock.Release();
        }

        return name;
    }

    /// <summary>
    /// The database-level statements of the bootstrap script (REVOKE and GRANT ... ON DATABASE smartspare), as the runner
    /// applies them to a real database; a copy gets them with its own name.
    /// </summary>
    public static IReadOnlyList<string> DatabaseGrants(MigrationRunnerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return
        [
            .. BootstrapScript.Parse(BootstrapScript.Load(), options.Passwords.ToVariables())
                .Where(c => !c.GExec && DatabaseName().IsMatch(c.Sql))
                .Select(c => c.Sql),
        ];
    }

    /// <summary>
    /// The server's state for a failure message (#661): its connections by database and state against the limit, and the last
    /// lines of its log. The superuser's reserved connections let it in even when the limit is reached.
    /// </summary>
    public static async Task<string> DescribeAsync(CancellationToken cancellationToken)
    {
        var server = await GetAsync();
        string connections;
        try
        {
            await using var admin = new NpgsqlConnection(server.Admin("postgres"));
            await admin.OpenAsync(cancellationToken);
            await using var command = new NpgsqlCommand(
                """
                SELECT format('%s of %s connections: %s', sum(n), current_setting('max_connections'), string_agg(format('%s %s %s', datname, state, n), ', ' ORDER BY n DESC))
                FROM (SELECT datname, state, count(*) AS n FROM pg_stat_activity WHERE backend_type = 'client backend' GROUP BY datname, state) AS a
                """, admin);
            connections = (string)(await command.ExecuteScalarAsync(cancellationToken))!;
        }
        catch (NpgsqlException exception)
        {
            connections = $"connections unknown: {exception.Message}";
        }

        var (_, log) = await server.Container.GetLogsAsync(timestampsEnabled: false, ct: cancellationToken);
        return $"PostgreSQL: {connections}{Environment.NewLine}{string.Join(Environment.NewLine, log.Split('\n').TakeLast(LogLines))}";
    }

    private static async Task<Server> StartAsync()
    {
        var container = new PostgreSqlBuilder("postgres:17").Build();
        await container.StartAsync();
        var options = new MigrationRunnerOptions
        {
            AdminConnectionString = container.GetConnectionString(),
            Passwords = new BootstrapPasswords { Migrator = NewPassword(), Api = NewPassword(), Jobs = NewPassword(), Reporting = NewPassword() },
        };
        await new DatabaseMigrator(options, SmartSpare.ModuleCatalog.ModuleCatalog.Databases(), NullLogger<DatabaseMigrator>.Instance).RunAsync(CancellationToken.None);

        // Fleet's, Identity's and Inventory's copies as the publish jobs would fill them (STAGE_7_PLAN 3.2, ADR 0029); dated at
        // the epoch, so the events of a test are newer. In the template, so every copy starts with them.
        await using (var migrator = new NpgsqlConnection(options.BuildMigratorConnectionString()))
        {
            await migrator.OpenAsync();
            await ExecuteAsync(migrator,
                """
                INSERT INTO fleet.brand_snapshot (brand_id, code, name, is_archived, source_occurred_at)
                SELECT id, code, name, is_archived, 'epoch' FROM catalog.brand ON CONFLICT (brand_id) DO NOTHING;
                INSERT INTO iam.brand_snapshot (brand_id, code, name, is_archived, source_occurred_at)
                SELECT id, code, name, is_archived, 'epoch' FROM catalog.brand ON CONFLICT (brand_id) DO NOTHING;
                INSERT INTO fleet.warehouse_snapshot (warehouse_id, code, name, is_central_hub, is_archived, source_occurred_at)
                SELECT id, code, name, is_central_hub, is_archived, 'epoch' FROM inventory.warehouse ON CONFLICT (warehouse_id) DO NOTHING;
                INSERT INTO iam.warehouse_snapshot (warehouse_id, code, name, is_central_hub, is_archived, source_occurred_at)
                SELECT id, code, name, is_central_hub, is_archived, 'epoch' FROM inventory.warehouse ON CONFLICT (warehouse_id) DO NOTHING;
                INSERT INTO inventory.employee_snapshot (employee_id, code, display_name, is_active, account_id, source_occurred_at)
                SELECT e.id, e.code, e.full_name, NOT e.is_archived AND e.anonymised_at IS NULL, u.id, 'epoch'
                FROM iam.employee e LEFT JOIN iam.app_user u ON u.employee_id = e.id ON CONFLICT (employee_id) DO NOTHING;
                """,
                CancellationToken.None);
        }

        // Read-only from here on: no pooled connection may stay open (a copy needs none), and no new one may open.
        NpgsqlConnection.ClearAllPools();
        await using (var admin = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(container.GetConnectionString()) { Database = "postgres" }.ConnectionString))
        {
            await admin.OpenAsync();
            await ExecuteAsync(admin, $"ALTER DATABASE {Template} WITH IS_TEMPLATE true ALLOW_CONNECTIONS false", CancellationToken.None);
            await ExecuteAsync(admin, $"SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '{Template}' AND pid <> pg_backend_pid()", CancellationToken.None);
        }

        // The bootstrap limits each login's connections for one database (000_bootstrap_cluster.sql: 60 for the API). Here every
        // copy shares the logins, so on a machine that runs all collections at once the copies together reached the limit, and a
        // new host was refused with 53300 and answered 500 (#661). The server's own max_connections still applies.
        await using (var admin = new NpgsqlConnection(container.GetConnectionString()))
        {
            await admin.OpenAsync();
            await ExecuteAsync(admin, "ALTER ROLE smartspare_api CONNECTION LIMIT -1; ALTER ROLE smartspare_jobs CONNECTION LIMIT -1", CancellationToken.None);
        }

        return new Server(container, options);
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static string NewPassword() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    [GeneratedRegex(@"\bDATABASE smartspare\b")]
    private static partial Regex DatabaseName();
}
