using System.Globalization;
using Microsoft.Extensions.Logging;
using Npgsql;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Infrastructure.RabbitMq;

namespace SmartSpare.MigrationRunner;

/// <summary>What a demo refresh needs: where, as whom, and how big.</summary>
public sealed record DemoRefreshRequest(
    string MigratorConnectionString,
    string DemoPassword,
    string? SuperadministratorPassword,
    int Parts,
    string RunBy,
    string Environment,
    RabbitMqOptions? Broker);

/// <summary>What a refresh did.</summary>
public sealed record DemoRefreshResult(int QueuesPurged, int TablesWiped, int UsersWithPassword);

/// <summary>
/// The demo refresh (STAGE_7_PLAN 14.18, ADR 0032): wipes the demo data and loads it again with the day it runs as
/// "today", so a demo always shows current data. It rebuilds rather than shifts: the stock ledger, the audit trail and
/// the price history are append-only, and no date in them is ever moved.
/// <list type="number">
/// <item>Refused unless the environment is marked as a demo (<see cref="EnvironmentVariable"/>) and confirmed.</item>
/// <item>Purges every queue of the broker, if one is configured, so no message about wiped data is delivered later.</item>
/// <item>In one transaction, as the owner: TRUNCATE ... RESTART IDENTITY of every application table except the
/// migration histories, the Data Protection keys and the refresh log (outbox and inbox included), then the seed
/// snapshot (<c>db/demo/migration_seed.sql</c>: what the migrations seeded, with the same ids).</item>
/// <item>The demo dataset T001 through <see cref="PsqlScript"/> (the image has no psql), the demo passwords, and one row in
/// <c>util.demo_refresh_log</c>.</item>
/// <item>Fails unless <c>mart.v_data_quality</c> reports no failed row.</item>
/// </list>
/// The ids and codes are the same after every refresh (fixed seeds, identities restarted), so FT724KLP2024DEMO,
/// CUST-000142 and the purchase-order numbers are where the demo path, the docs and the E2E scenarios expect them.
/// </summary>
public static partial class DemoRefresh
{
    /// <summary>Set to <c>true</c> only where the data may be wiped: locally and in the demo deployment, never in production.</summary>
    public const string EnvironmentVariable = "SMARTSPARE_DEMO_ENVIRONMENT";

    public const string ConfirmFlag = "--confirm";

    public const string DemoDatasetResource = "demo/T001__demo_dataset.sql";

    /// <summary>The demo decisions, run after the forecasting pipeline (STAGE_8_PLAN 15.37, docs/operations/DEMO_REFRESH.md).</summary>
    public const string DemoDecisionsResource = "demo/T002__demo_decisions.sql";

    public const string SeedSnapshotResource = "demo/migration_seed.sql";

    /// <summary>
    /// The time limit of the data-quality check, which reads the whole dataset. The driver's default of 30 seconds ended the
    /// load of 20,000 SKUs of 25 December 2026 as failed although its data was committed (docs/operations/LOAD_TEST.md).
    /// </summary>
    private static readonly TimeSpan QualityCheckTimeout = TimeSpan.FromMinutes(10);

    /// <summary>The tables a refresh keeps: they belong to the deployment, not to the demo.</summary>
    public static readonly IReadOnlySet<string> KeptTables = new HashSet<string>(StringComparer.Ordinal)
    {
        "iam.data_protection_keys", "util.demo_refresh_log",
    };

    /// <summary>Why the refresh must not run, or null: the demo mark and the confirmation are both required.</summary>
    public static string? Refusal(string? demoEnvironment, bool confirmed)
    {
        if (!string.Equals(demoEnvironment?.Trim(), "true", StringComparison.OrdinalIgnoreCase))
        {
            return $"Refused: {EnvironmentVariable} is not 'true'. The demo refresh wipes every table; it runs only where the environment is marked as a demo.";
        }

        return confirmed ? null : $"Refused: add {ConfirmFlag}. The demo refresh wipes every table and reloads the demo data.";
    }

    public static async Task<DemoRefreshResult> RunAsync(DemoRefreshRequest request, ILogger logger, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(logger);

        var queues = 0;
        if (!string.IsNullOrWhiteSpace(request.Broker?.ConnectionString))
        {
            queues = await BrokerQueuePurge.PurgeAllAsync(request.Broker, cancellationToken).ConfigureAwait(false);
            LogPurged(logger, queues);
        }

        var wiped = await WipeAsync(request.MigratorConnectionString, cancellationToken).ConfigureAwait(false);
        LogWiped(logger, wiped);

        await using (var connection = await OpenAsync(request.MigratorConnectionString, cancellationToken).ConfigureAwait(false))
        {
            var variables = new Dictionary<string, string>(StringComparer.Ordinal) { ["parts"] = request.Parts.ToString(CultureInfo.InvariantCulture) };
            await PsqlScript.RunAsync(connection, await ResourceAsync(DemoDatasetResource).ConfigureAwait(false), variables, cancellationToken).ConfigureAwait(false);
        }

        LogLoaded(logger, request.Parts);
        var users = await DemoPasswords.SetAsync(
            request.MigratorConnectionString, request.DemoPassword, cancellationToken, request.SuperadministratorPassword).ConfigureAwait(false);

        await using (var connection = await OpenAsync(request.MigratorConnectionString, cancellationToken).ConfigureAwait(false))
        {
            await ExecuteAsync(connection, "SET ROLE smartspare_owner", cancellationToken).ConfigureAwait(false);
            await using (var log = new NpgsqlCommand(
                "INSERT INTO util.demo_refresh_log (run_by, environment, parts, queues_purged) VALUES (@by, @environment, @parts, @queues)", connection))
            {
                log.Parameters.AddWithValue("by", request.RunBy);
                log.Parameters.AddWithValue("environment", request.Environment);
                log.Parameters.AddWithValue("parts", request.Parts);
                log.Parameters.AddWithValue("queues", queues);
                await log.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
            }

            var failed = await FailedQualityRowsAsync(connection, cancellationToken).ConfigureAwait(false);
            if (failed > 0)
            {
                throw new InvalidOperationException($"The refreshed demo data fails {failed} data-quality row(s); see mart.v_data_quality.");
            }
        }

        return new DemoRefreshResult(queues, wiped, users);
    }

    /// <summary>The failed rows of <c>mart.v_data_quality</c>, read within its own time limit whatever the connection's is.</summary>
    public static async Task<int> FailedQualityRowsAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        await using var quality = new NpgsqlCommand("SELECT coalesce(sum(failed_rows), 0)::int FROM mart.v_data_quality", connection)
        {
            CommandTimeout = (int)QualityCheckTimeout.TotalSeconds,
        };
        return (int)(await quality.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!;
    }

    /// <summary>
    /// Runs the demo decisions (<c>T002__demo_decisions.sql</c>) through <see cref="PsqlScript"/>: the demo users decide the
    /// latest run's recommendations. Needs a succeeded forecast run, so it follows the pipeline of a refresh or a load.
    /// </summary>
    public static async Task RunDecisionsAsync(string connectionString, CancellationToken cancellationToken)
    {
        var connection = await OpenAsync(connectionString, cancellationToken).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            await PsqlScript.RunAsync(connection, await ResourceAsync(DemoDecisionsResource).ConfigureAwait(false), new Dictionary<string, string>(), cancellationToken)
                .ConfigureAwait(false);
        }
    }

    /// <summary>Truncates every application table but the kept ones and loads the seed snapshot, in one transaction.</summary>
    private static async Task<int> WipeAsync(string connectionString, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(connectionString, cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, "SET ROLE smartspare_owner", cancellationToken).ConfigureAwait(false);
        // A running service holding a lock makes the refresh fail clearly instead of waiting without end.
        await ExecuteAsync(connection, "SET lock_timeout = '30s'", cancellationToken).ConfigureAwait(false);
        var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await using (transaction.ConfigureAwait(false))
        {
            var tables = await TablesAsync(connection, cancellationToken).ConfigureAwait(false);
            await ExecuteAsync(connection, $"TRUNCATE {string.Join(", ", tables)} RESTART IDENTITY CASCADE", cancellationToken).ConfigureAwait(false);
            await PsqlScript.RunAsync(connection, await ResourceAsync(SeedSnapshotResource).ConfigureAwait(false), new Dictionary<string, string>(), cancellationToken)
                .ConfigureAwait(false);
            await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
            return tables.Count;
        }
    }

    /// <summary>Every application table (partitions through their parent), quoted, but the migration histories and the kept ones.</summary>
    private static async Task<List<string>> TablesAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(
            """
            SELECT n.nspname, c.relname
            FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE c.relkind IN ('r', 'p') AND NOT c.relispartition
              AND n.nspname NOT IN ('pg_catalog', 'information_schema', 'public') AND n.nspname NOT LIKE 'pg\_%'
              AND c.relname <> '__ef_migrations_history'
            ORDER BY 1, 2
            """,
            connection);
        var tables = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
        {
            var schema = reader.GetString(0);
            var name = reader.GetString(1);
            if (!KeptTables.Contains($"{schema}.{name}"))
            {
                tables.Add($"\"{schema}\".\"{name}\"");
            }
        }

        return tables;
    }

    private static async Task<NpgsqlConnection> OpenAsync(string connectionString, CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        return connection;
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
#pragma warning disable CA2100 // Fixed statements and catalogue table names of this database only.
        await using var command = new NpgsqlCommand(sql, connection) { CommandTimeout = 0 };
#pragma warning restore CA2100
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Purged {Queues} queue(s) of the broker.")]
    private static partial void LogPurged(ILogger logger, int queues);

    [LoggerMessage(Level = LogLevel.Information, Message = "Wiped {Tables} table(s) and loaded the seed snapshot.")]
    private static partial void LogWiped(ILogger logger, int tables);

    [LoggerMessage(Level = LogLevel.Information, Message = "Loaded the demo dataset with {Parts} SKUs.")]
    private static partial void LogLoaded(ILogger logger, int parts);

    private static async Task<string> ResourceAsync(string name)
    {
        var stream = typeof(DemoRefresh).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"The MigrationRunner was built without the embedded resource {name}.");
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync().ConfigureAwait(false);
    }
}
