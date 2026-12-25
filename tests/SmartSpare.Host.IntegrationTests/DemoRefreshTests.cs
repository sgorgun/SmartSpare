extern alias runner;

using System.Globalization;
using System.Net;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Images;
using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Npgsql;
using SmartSpare.Host.IntegrationTests.Support;
using SmartSpare.Modules.Identity.Contracts;
using Testcontainers.PostgreSql;
using runner::SmartSpare.MigrationRunner;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// The demo refresh (STAGE_7_PLAN 14.18, ADR 0032) on its own database: the baseline is the demo dataset loaded by real
/// psql, as "Load demo data" does. A refresh, which loads it through the runner's PsqlScript, must give the same
/// database (so the two loaders cannot drift apart), restore it after the demo changed seeded and demo data, keep every
/// id and code stable, leave every demo user able to sign in, record itself, and leave the privilege self-check empty.
/// </summary>
[Trait("Category", "Integration")]
public sealed class DemoRefreshTests : IAsyncLifetime
{
    private const int Parts = 200;
    private const string Password = "a long enough demo password";

    /// <summary>The demo users who sign in (README); the anonymised E0012 cannot.</summary>
    private static readonly string[] DemoUsers =
    [
        "tomas.radzevicius", "rasa.kazlauskiene", "darius.petraitis", "mantas.petrauskas", "jonas.balciunas", "egle.stankeviciute",
        "lukas.vaitkus", "ruta.jankauskaite", "ignas.zukauskas", "vida.mockute", "admin.smartspare", "superadmin.smartspare",
    ];

    /// <summary>
    /// PostgreSQL 17 with a movable clock (tools/docker/postgres-faketime, the date check's image): T001 dates everything from
    /// the day it loads, so the psql load and the refresh must see the same day. The clock starts at noon of the run's day
    /// and runs on, so a test of a few minutes never crosses midnight (STAGE_8_PLAN 12.1 F7: a run that started at 23:59 UTC
    /// compared a load of one day with a refresh of the next).
    /// </summary>
    private static readonly IFutureDockerImage FaketimeImage = new ImageFromDockerfileBuilder()
        .WithDockerfileDirectory(Path.Combine(DemoDatabaseFixture.RepositoryRoot(), "tools", "docker", "postgres-faketime"))
        .WithName("smartspare/postgres-faketime:17-tests")
        .WithCleanUp(false)
        .Build();

    private PostgreSqlContainer _container = null!;
    private MigrationRunnerOptions _options = null!;
    private string _migrator = null!;
    private string _api = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        await FaketimeImage.CreateAsync(Ct);
        _container = new PostgreSqlBuilder(FaketimeImage).Build();
        await _container.StartAsync(Ct);
        var noon = string.Create(CultureInfo.InvariantCulture, $"@{DateTime.UtcNow:yyyy-MM-dd} 12:00:00");
        (await _container.ExecAsync(["bash", "-c", $"echo '{noon}' > /tmp/faketime"], Ct)).ExitCode.ShouldBe(0);
        await Task.Delay(TimeSpan.FromSeconds(2), Ct);   // libfaketime caches the offset for a second
        _options = new MigrationRunnerOptions
        {
            AdminConnectionString = _container.GetConnectionString(),
            Passwords = new BootstrapPasswords { Migrator = NewPassword(), Api = NewPassword(), Jobs = NewPassword(), Reporting = NewPassword() },
        };
        await new DatabaseMigrator(_options, SmartSpare.ModuleCatalog.ModuleCatalog.Databases(), NullLogger<DatabaseMigrator>.Instance).RunAsync(Ct);
        _migrator = _options.BuildMigratorConnectionString();
        _api = new NpgsqlConnectionStringBuilder(_container.GetConnectionString())
        {
            Database = "smartspare",
            Username = "smartspare_api",
            Password = _options.Passwords.Api,
        }.ConnectionString;
    }

    public async ValueTask DisposeAsync() => await _container.DisposeAsync();

    [Fact]
    public async Task A_refresh_rebuilds_the_demo_exactly_as_psql_loads_it_and_restores_it_after_a_demo()
    {
        await LoadWithPsqlAsync();
        var baseline = await FingerprintAsync();
        baseline.Counts["fleet.machine"].ShouldBeGreaterThan(0);

        var first = await RefreshAsync();
        first.TablesWiped.ShouldBeGreaterThan(100);
        first.QueuesPurged.ShouldBe(0, "no broker in this test (the purge has its own test)");
        (await FingerprintAsync()).Differences(baseline).ShouldBeEmpty("the runner's PsqlScript loads T001 as psql does");

        // A demo changes seeded data (a new hub, the threshold, a brand) and demo data; the next refresh restores both.
        await ExecuteAsync(
            """
            SET ROLE smartspare_owner;
            INSERT INTO inventory.warehouse (code, name, city, address, is_central_hub) VALUES ('ZZTEST', 'Demo hub', 'Šiauliai', 'Tilžės g. 1', false);
            UPDATE procurement.approval_threshold SET amount = 9999 WHERE currency_code = 'EUR';
            UPDATE catalog.brand SET name = 'Renamed during the demo' WHERE code = 'JD';
            DELETE FROM fleet.engine_hours_reading WHERE id IN (SELECT min(id) FROM fleet.engine_hours_reading);
            """);
        (await FingerprintAsync()).Differences(baseline).ShouldNotBeEmpty();

        await RefreshAsync();

        (await FingerprintAsync()).Differences(baseline).ShouldBeEmpty("the same records with the same ids and codes after every refresh");
        (await ScalarAsync<decimal>("SELECT amount FROM procurement.approval_threshold WHERE currency_code = 'EUR'")).ShouldBe(5000m);
        (await ScalarAsync<string>("SELECT name FROM catalog.brand WHERE code = 'JD'")).ShouldNotBe("Renamed during the demo");
        (await ScalarAsync<long>("SELECT count(*) FROM inventory.warehouse WHERE code = 'ZZTEST'")).ShouldBe(0);
        (await ScalarAsync<long>("SELECT coalesce(sum(failed_rows), 0)::bigint FROM mart.v_data_quality")).ShouldBe(0);

        // Logged with who and where, and audited.
        (await ScalarAsync<long>("SELECT count(*) FROM util.demo_refresh_log WHERE run_by = 'test' AND environment = 'Integration' AND parts = 200")).ShouldBe(2);
        (await ScalarAsync<long>("SELECT count(*) FROM audit.audit_log WHERE table_name = 'util.demo_refresh_log'")).ShouldBeGreaterThanOrEqualTo(1);

        // Every demo user signs in through the credential check the BFF uses.
        await using var host = new HostFactory { ConnectionString = _api };
        foreach (var user in DemoUsers)
        {
            await using var scope = host.Services.CreateAsyncScope();
            var session = await scope.ServiceProvider.GetRequiredService<ICredentialVerifier>().VerifyAsync(user, Password, IPAddress.Loopback, Ct);
            session.IsSuccess.ShouldBeTrue($"{user} signs in after the refresh");
        }
    }

    /// <summary>
    /// The load of 20,000 SKUs of 25 December 2026 ended as failed because this query had the driver's default time limit. A
    /// lock makes it slow here: longer than the connection's limit of one second, which an ordinary command does not survive.
    /// </summary>
    [Fact]
    public async Task The_data_quality_check_has_its_own_time_limit()
    {
        var shortLimit = new NpgsqlConnectionStringBuilder(_migrator) { CommandTimeout = 1 }.ConnectionString;
        await using var blocker = new NpgsqlConnection(_migrator);
        await blocker.OpenAsync(Ct);
        await using var transaction = await blocker.BeginTransactionAsync(Ct);
        await using (var hold = new NpgsqlCommand("SET LOCAL ROLE smartspare_owner; LOCK TABLE inventory.stock_balance IN ACCESS EXCLUSIVE MODE", blocker, transaction))
        {
            await hold.ExecuteNonQueryAsync(Ct);
        }

        await using (var ordinary = new NpgsqlConnection(shortLimit))
        {
            await ordinary.OpenAsync(Ct);
            await using var read = new NpgsqlCommand("SELECT count(*) FROM inventory.stock_balance", ordinary);
            var refused = await Should.ThrowAsync<NpgsqlException>(() => read.ExecuteScalarAsync(Ct));
            refused.InnerException.ShouldBeOfType<TimeoutException>("the connection's own limit is one second");
        }

        await using var connection = new NpgsqlConnection(shortLimit);
        await connection.OpenAsync(Ct);
        var check = DemoRefresh.FailedQualityRowsAsync(connection, Ct);
        await Task.Delay(TimeSpan.FromSeconds(4), Ct);
        check.IsCompleted.ShouldBeFalse("the check waits for the locked table, longer than the connection's limit");
        await transaction.RollbackAsync(Ct);

        (await check).ShouldBe(0);
    }

    [Fact]
    public async Task Only_the_owner_may_truncate_and_the_self_check_says_so()
    {
        (await ScalarAsync<long>("SELECT count(*) FROM util.v_privilege_findings")).ShouldBe(0);

        await ExecuteAsync("SET ROLE smartspare_owner; GRANT TRUNCATE ON inventory.stock_movement TO app_write;");
        (await ScalarAsync<long>(
            "SELECT count(*) FROM util.v_privilege_findings WHERE finding = 'TRUNCATE privilege for an application role' AND object_name = 'app_write -> inventory.stock_movement'"))
            .ShouldBe(1, "TRUNCATE bypasses the ledger's append-only triggers");
        await ExecuteAsync("SET ROLE smartspare_owner; REVOKE TRUNCATE ON inventory.stock_movement FROM app_write;");
        (await ScalarAsync<long>("SELECT count(*) FROM util.v_privilege_findings")).ShouldBe(0);
    }

    [Fact]
    public void A_refresh_needs_the_demo_mark_and_the_confirmation()
    {
        DemoRefresh.Refusal(null, confirmed: true).ShouldNotBeNull().ShouldContain(DemoRefresh.EnvironmentVariable);
        DemoRefresh.Refusal("false", confirmed: true).ShouldNotBeNull();
        DemoRefresh.Refusal("true", confirmed: false).ShouldNotBeNull().ShouldContain(DemoRefresh.ConfirmFlag);
        DemoRefresh.Refusal("true", confirmed: true).ShouldBeNull();
        DemoRefresh.Refusal(" TRUE ", confirmed: true).ShouldBeNull();
    }

    private Task<DemoRefreshResult> RefreshAsync() =>
        DemoRefresh.RunAsync(new DemoRefreshRequest(_migrator, Password, Password, Parts, "test", "Integration", Broker: null), NullLogger.Instance, Ct);

    /// <summary>"Load demo data": T001 with the container's psql, then the passwords.</summary>
    private async Task LoadWithPsqlAsync()
    {
        var script = await File.ReadAllBytesAsync(Path.Combine(DemoDatabaseFixture.RepositoryRoot(), "db", "testdata", "T001__demo_dataset.sql"), Ct);
        await _container.CopyAsync(script, "/tmp/T001__demo_dataset.sql", ct: Ct);
        var result = await _container.ExecAsync(
            ["bash", "-c", $"PGPASSWORD='{_options.Passwords.Migrator}' psql -X -q -v ON_ERROR_STOP=1 -h localhost -U smartspare_migrator -d smartspare -v parts={Parts} -f /tmp/T001__demo_dataset.sql"],
            Ct);
        result.ExitCode.ShouldBe(0, result.Stderr);
        await DemoPasswords.SetAsync(_migrator, Password, Ct, superadministratorPassword: Password);
    }

    /// <summary>
    /// Per table its row count and highest id, and the ids of the named demo records: equal fingerprints mean the same
    /// records under the same ids. The audit trail and the refresh log are left out (they record the loads themselves).
    /// </summary>
    // Import errors are numbered in the order the validation function's plan reads the file (staging.validate_*), which
    // follows the table statistics; nothing refers to their ids and the screen lists them by line, so only the rows count.
    private static readonly HashSet<string> IdsInPlannerOrder = new(StringComparer.Ordinal) { "staging.import_error" };

    private async Task<Fingerprint> FingerprintAsync()
    {
        var counts = new SortedDictionary<string, long>(StringComparer.Ordinal);
        var maxIds = new SortedDictionary<string, long>(StringComparer.Ordinal);
        var hashes = new SortedDictionary<string, string>(StringComparer.Ordinal);
        await using var connection = new NpgsqlConnection(_migrator);
        await connection.OpenAsync(Ct);
        var tables = new List<(string Name, bool HasId)>();
        await using (var list = new NpgsqlCommand(
            """
            SELECT n.nspname || '.' || c.relname,
                   EXISTS (SELECT 1 FROM pg_attribute a WHERE a.attrelid = c.oid AND a.attname = 'id' AND a.atttypid IN ('int2'::regtype, 'int4'::regtype, 'int8'::regtype))
            FROM pg_class c JOIN pg_namespace n ON n.oid = c.relnamespace
            WHERE c.relkind IN ('r', 'p') AND NOT c.relispartition AND n.nspname NOT IN ('pg_catalog', 'information_schema', 'public')
              AND n.nspname NOT LIKE 'pg\_%' AND c.relname <> '__ef_migrations_history'
              AND n.nspname || '.' || c.relname NOT IN ('audit.audit_log', 'util.demo_refresh_log', 'iam.data_protection_keys')
            ORDER BY 1
            """, connection))
        await using (var reader = await list.ExecuteReaderAsync(Ct))
        {
            while (await reader.ReadAsync(Ct))
            {
                tables.Add((reader.GetString(0), reader.GetBoolean(1)));
            }
        }

        foreach (var (name, hasId) in tables)
        {
            var quoted = string.Join('.', name.Split('.').Select(p => $"\"{p}\""));
            // The content without timestamps (now() differs per load), UUIDs (random message ids) and the per-load secrets (salted hashes, stamps).
            var columns = new List<string>();
            await using (var cols = new NpgsqlCommand(
                "SELECT quote_ident(a.attname) FROM pg_attribute a JOIN pg_type ty ON ty.oid = a.atttypid WHERE a.attrelid = @t::regclass AND a.attnum > 0 AND NOT a.attisdropped "
                + "AND coalesce(nullif(ty.typbasetype, 0), a.atttypid) NOT IN ('timestamptz'::regtype, 'timestamp'::regtype, 'uuid'::regtype) "
                + "AND a.attname NOT IN ('password_hash', 'security_stamp', 'concurrency_stamp') ORDER BY a.attnum",
                connection))
            {
                cols.Parameters.AddWithValue("t", quoted);
                await using var cr = await cols.ExecuteReaderAsync(Ct);
                while (await cr.ReadAsync(Ct))
                {
                    columns.Add(cr.GetString(0));
                }
            }

            if (IdsInPlannerOrder.Contains(name))
            {
                columns.Remove("id");
            }

            var content = columns.Count == 0 ? "''" : $"coalesce(md5(string_agg(concat_ws('|', {string.Join(", ", columns)}), ',' ORDER BY concat_ws('|', {string.Join(", ", columns)}))), '')";
            await using var command = new NpgsqlCommand($"SELECT count(*), {(hasId ? "coalesce(max(id), 0)::bigint" : "0::bigint")}, {content} FROM {quoted}", connection);
            await using var reader = await command.ExecuteReaderAsync(Ct);
            await reader.ReadAsync(Ct);
            counts[name] = reader.GetInt64(0);
            maxIds[name] = reader.GetInt64(1);
            hashes[name] = reader.GetString(2);
        }

        await using var named = new NpgsqlCommand(
            """
            SELECT concat_ws(' | ',
                (SELECT 'FT724KLP2024DEMO=' || id FROM fleet.machine WHERE vin = 'FT724KLP2024DEMO'),
                (SELECT 'CUST-000142=' || id FROM fleet.customer WHERE customer_code = 'CUST-000142'),
                (SELECT 'CP-4821=' || id FROM catalog.part WHERE oem_part_number = 'CP-4821'),
                (SELECT string_agg(number || '=' || id, ',' ORDER BY number) FROM procurement.purchase_order),
                (SELECT string_agg(number || '=' || id, ',' ORDER BY number) FROM procurement.goods_receipt),
                (SELECT string_agg(number || '=' || id, ',' ORDER BY number) FROM fleet.service_order),
                (SELECT string_agg(number || '=' || id, ',' ORDER BY number) FROM inventory.transfer_order))
            """, connection);
        var records = (string)(await named.ExecuteScalarAsync(Ct))!;
        return new Fingerprint(counts, maxIds, hashes, records);
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_migrator);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Ct);
    }

    private async Task<T> ScalarAsync<T>(string sql)
    {
        await using var connection = new NpgsqlConnection(_migrator);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        return (T)(await command.ExecuteScalarAsync(Ct))!;
    }

    private static string NewPassword() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16));

    /// <summary>Records compare by value: the dictionaries are compared as their text.</summary>
    private sealed record Fingerprint(
        SortedDictionary<string, long> Counts, SortedDictionary<string, long> MaxIds, SortedDictionary<string, string> Hashes, string Records)
    {
        public bool Equals(Fingerprint? other) =>
            other is not null && Differences(other).Count == 0;

        public override int GetHashCode() => Records.GetHashCode(StringComparison.Ordinal);

        /// <summary>What differs from <paramref name="expected"/>, one line per table or record list.</summary>
        public List<string> Differences(Fingerprint expected) =>
        [
            .. Counts.Keys.Union(expected.Counts.Keys).Order(StringComparer.Ordinal)
                .Where(t => Counts.GetValueOrDefault(t, -1) != expected.Counts.GetValueOrDefault(t, -1) || MaxIds.GetValueOrDefault(t, -1) != expected.MaxIds.GetValueOrDefault(t, -1)
                            || Hashes.GetValueOrDefault(t) != expected.Hashes.GetValueOrDefault(t))
                .Select(t => $"{t}: {Counts.GetValueOrDefault(t, -1)} rows / max id {MaxIds.GetValueOrDefault(t, -1)}, expected {expected.Counts.GetValueOrDefault(t, -1)} / {expected.MaxIds.GetValueOrDefault(t, -1)}"
                             + (Hashes.GetValueOrDefault(t) == expected.Hashes.GetValueOrDefault(t) ? string.Empty : " (content differs)")),
            .. Records == expected.Records ? Array.Empty<string>() : [$"named records: {Records} expected {expected.Records}"],
        ];

        public override string ToString() =>
            string.Join(Environment.NewLine, Counts.Select(c => $"{c.Key}: {c.Value} rows, max id {MaxIds[c.Key]}")) + Environment.NewLine + Records;
    }
}
