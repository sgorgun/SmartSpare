extern alias runner;

using System.Globalization;
using System.Security.Cryptography;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using Testcontainers.PostgreSql;
using runner::SmartSpare.MigrationRunner;

namespace SmartSpare.Host.IntegrationTests.Support;

/// <summary>
/// PostgreSQL 17 migrated exactly as the migration runner does it and loaded as "Load demo data" does: the T001 demo
/// dataset, the demo users' passwords set by <c>MigrationRunner set-demo-passwords</c>, the forecasting pipeline
/// (<see cref="DemoPipeline"/> in the real host, jobs as <c>smartspare_jobs</c>) and the demo decisions of T002. The host
/// connects as <c>smartspare_api</c>.
/// <para>
/// With <see cref="ExternalApiVariable"/> and <see cref="ExternalMigratorVariable"/> set, it uses that database instead,
/// which <c>tools/demo_dates.sh</c> loaded and ran the pipeline and the decisions on (at 2,000 SKUs, on a key date under
/// libfaketime), and only sets the demo users' passwords: the demo story's claims are then the same tests on every date
/// and size (owner's decision of 11 December 2026, #558).
/// </para>
/// </summary>
public sealed class DemoDatabaseFixture : IAsyncLifetime
{
    public const string Password = "a long enough demo password";

    public const string ExternalApiVariable = "SMARTSPARE_DEMO_STORY_API";

    public const string ExternalMigratorVariable = "SMARTSPARE_DEMO_STORY_MIGRATOR";

    /// <summary>In the external mode, the number of SKUs the database was loaded with (T001's <c>parts</c>).</summary>
    public const string ExternalPartsVariable = "SMARTSPARE_DEMO_STORY_PARTS";

    /// <summary>The number of SKUs production loads (<c>demo-rebuild.yml</c>, the demo refresh).</summary>
    public const int ProductionParts = 2000;

    /// <summary>A small catalogue is enough: users, hubs and brands do not depend on the number of SKUs.</summary>
    private const int DemoParts = 200;

    private PostgreSqlContainer? _container;

    public string ApiConnectionString { get; private set; } = null!;

    public string MigratorConnectionString { get; private set; } = null!;

    /// <summary>The number of SKUs T001 loaded.</summary>
    public int Parts { get; private set; } = DemoParts;

    public async ValueTask InitializeAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        if (Environment.GetEnvironmentVariable(ExternalApiVariable) is { Length: > 0 } api
            && Environment.GetEnvironmentVariable(ExternalMigratorVariable) is { Length: > 0 } migrator)
        {
            ApiConnectionString = api;
            MigratorConnectionString = migrator;
            Parts = int.Parse(
                Environment.GetEnvironmentVariable(ExternalPartsVariable)
                    ?? throw new InvalidOperationException($"{ExternalPartsVariable} names the number of SKUs the external database holds"),
                CultureInfo.InvariantCulture);
            await DemoPasswords.SetAsync(MigratorConnectionString, Password, ct, superadministratorPassword: Password);
            return;
        }

        _container = new PostgreSqlBuilder("postgres:17").Build();
        await _container.StartAsync(ct);

        var options = new MigrationRunnerOptions
        {
            AdminConnectionString = _container.GetConnectionString(),
            Passwords = new BootstrapPasswords { Migrator = NewPassword(), Api = NewPassword(), Jobs = NewPassword(), Reporting = NewPassword() },
        };
        await new DatabaseMigrator(options, SmartSpare.ModuleCatalog.ModuleCatalog.Databases(), NullLogger<DatabaseMigrator>.Instance).RunAsync(ct);
        MigratorConnectionString = options.BuildMigratorConnectionString();
        ApiConnectionString = new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
        {
            Database = "smartspare",
            Username = "smartspare_api",
            Password = options.Passwords.Api,
        }.ConnectionString;

        await RunScriptAsync("T001__demo_dataset.sql", options.Passwords.Migrator!, ct);
        await DemoPasswords.SetAsync(MigratorConnectionString, Password, ct, superadministratorPassword: Password);

        // The pipeline "Load demo data" runs after T001 (STAGE_8_PLAN 15.37), then the demo decisions.
        var jobs = new NpgsqlConnectionStringBuilder(ApiConnectionString) { Username = "smartspare_jobs", Password = options.Passwords.Jobs }.ConnectionString;
        await using (var host = new HostFactory { ConnectionString = ApiConnectionString, JobsConnectionString = jobs, WithSystemClock = true })
        {
            var exitCode = await DemoPipeline.RunAsync(host.Services, ct);
            if (exitCode != 0)
            {
                throw new InvalidOperationException($"The demo pipeline failed with exit code {exitCode}.");
            }
        }

        // Through PsqlScript, as MigrationRunner demo-decisions runs it in Azure.
        await DemoRefresh.RunDecisionsAsync(MigratorConnectionString, ct);
    }

    private async Task RunScriptAsync(string file, string migratorPassword, CancellationToken ct)
    {
        var script = await File.ReadAllBytesAsync(Path.Combine(RepositoryRoot(), "db", "testdata", file), ct);
        var container = _container ?? throw new InvalidOperationException("No container: the demo database is external.");
        await container.CopyAsync(script, $"/tmp/{file}", ct: ct);
        var result = await container.ExecAsync(
            ["bash", "-c", $"PGPASSWORD='{migratorPassword}' psql -X -q -v ON_ERROR_STOP=1 -h localhost -U smartspare_migrator -d smartspare -v parts={DemoParts} -f /tmp/{file}"],
            ct);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"{file} failed: {result.Stderr}");
        }
    }

    public async Task<T> ScalarAsync<T>(string sql)
    {
        await using var connection = new NpgsqlConnection(MigratorConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    /// <summary>The rows of a query, each read by <paramref name="read"/>.</summary>
    public async Task<List<T>> RowsAsync<T>(string sql, Func<NpgsqlDataReader, T> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        await using var connection = new NpgsqlConnection(MigratorConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var rows = new List<T>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            rows.Add(read(reader));
        }

        return rows;
    }

    /// <summary>Id → code of a small lookup table (brands, hubs).</summary>
    public async Task<Dictionary<short, string>> CodesAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(MigratorConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        var codes = new Dictionary<short, string>();
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            codes[reader.GetInt16(0)] = reader.GetString(1);
        }

        return codes;
    }

    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
        }
    }

    internal static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "SmartSpare.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("SmartSpare.slnx not found above " + AppContext.BaseDirectory);
    }

    private static string NewPassword() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
}

[CollectionDefinition(Name)]
public sealed class DemoDatabaseGroup : ICollectionFixture<DemoDatabaseFixture>
{
    public const string Name = "Demo database";
}
