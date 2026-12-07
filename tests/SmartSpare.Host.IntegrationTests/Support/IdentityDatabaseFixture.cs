extern alias runner;

using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Options;
using Npgsql;
using SmartSpare.Modules.Identity;
using runner::SmartSpare.MigrationRunner;

namespace SmartSpare.Host.IntegrationTests.Support;

/// <summary>
/// A copy of the migrated template database (<see cref="HostDatabaseServer"/>: PostgreSQL 17, bootstrapped and migrated exactly
/// as the migration runner does it), one per test collection. The host connects as the application login
/// <c>smartspare_api</c> (only its real privileges); test data is written as the migrator.
/// </summary>
public sealed class IdentityDatabaseFixture : IAsyncLifetime
{
    public const string Password = "a long enough demo password";

    public string ApiConnectionString { get; private set; } = null!;

    public string MigratorConnectionString { get; private set; } = null!;

    /// <summary>The single host's jobs login, <c>smartspare_jobs</c> (<c>app_write</c> and <c>app_ml</c>, F10).</summary>
    public string JobsConnectionString { get; private set; } = null!;

    /// <summary>This collection's own copy of the migrated template (<see cref="HostDatabaseServer"/>).</summary>
    public string DatabaseName { get; private set; } = null!;

    public async ValueTask InitializeAsync()
    {
        var server = await HostDatabaseServer.GetAsync();
        DatabaseName = await HostDatabaseServer.CopyAsync(TestContext.Current.CancellationToken);
        MigratorConnectionString = new NpgsqlConnectionStringBuilder(server.Options.BuildMigratorConnectionString()) { Database = DatabaseName }.ConnectionString;
        ApiConnectionString = new NpgsqlConnectionStringBuilder(server.Container.GetConnectionString())
        {
            Database = DatabaseName,
            Username = "smartspare_api",
            Password = server.Options.Passwords.Api,
        }.ConnectionString;
        JobsConnectionString = new NpgsqlConnectionStringBuilder(ApiConnectionString) { Username = "smartspare_jobs", Password = server.Options.Passwords.Jobs }.ConnectionString;
    }

    /// <summary>
    /// Creates an active user with <see cref="Password"/>, hashed with the given iteration count. The user belongs to an
    /// employee with a position of its own whose role template is <paramref name="roles"/> (ADR 0026); the position's code
    /// is <c>T_</c> and the first 12 hex digits of the id. <paramref name="brandCodes"/> become brand-manager assignments on
    /// the brands and Identity's projection of them, as if <c>ResponsibilitiesChanged</c> had been delivered.
    /// </summary>
    public async Task<Guid> CreateUserAsync(string userName, string[] roles, string[] brandCodes, int iterations = IdentityModuleInstaller.PasswordHashIterations)
    {
        var id = Guid.NewGuid();
        var hasherOptions = new PasswordHasherOptions();
        IdentityModuleInstaller.ConfigurePasswordHasher(hasherOptions);
        hasherOptions.IterationCount = iterations;
        var hash = new PasswordHasher<object>(Options.Create(hasherOptions)).HashPassword(new object(), Password);

        await InsertEmployeeAsync(
            """
            INSERT INTO iam.position (code, name) VALUES ('T_' || upper(left(replace(@id::text, '-', ''), 12)), 'Test position');
            INSERT INTO iam.position_role (position_id, role_id)
            SELECT p.id, r.id FROM iam.position p JOIN iam.role r ON r.code = ANY(@roles) WHERE p.code = 'T_' || upper(left(replace(@id::text, '-', ''), 12));
            INSERT INTO iam.employee (id, code, full_name, position_id)
            SELECT @id, @code, 'Test User', p.id
            FROM iam.position p WHERE p.code = 'T_' || upper(left(replace(@id::text, '-', ''), 12));
            INSERT INTO iam.app_user (id, employee_id, user_name, password_hash) VALUES (@id, @id, @name, @hash);
            INSERT INTO inventory.employee_snapshot (employee_id, code, display_name, is_active, account_id, source_occurred_at)
            SELECT e.id, e.code, e.full_name, true, @id, 'epoch' FROM iam.employee e WHERE e.id = @id;
            INSERT INTO catalog.brand_responsible (brand_id, employee_id, record_kind, assignment_role)
            SELECT b.id, @id, 'brand', 'BRAND_MANAGER' FROM catalog.brand b WHERE b.code = ANY(@brands);
            INSERT INTO iam.employee_responsibility (record_kind, record_id, employee_id, assignment_role)
            SELECT 'brand', b.id, @id, 'BRAND_MANAGER' FROM catalog.brand b WHERE b.code = ANY(@brands);
            """,
            ("id", id), ("name", userName), ("hash", hash), ("roles", roles), ("brands", brandCodes));
        return id;
    }

    /// <summary>
    /// Runs <paramref name="sql"/>, which inserts an employee with the code <c>@code</c>, in one transaction with a random free
    /// code (12.1 F9). Codes follow <c>^E[0-9]{4,6}$</c>, so they end at E999999: "the highest code plus one" overflowed once other
    /// tests had added random high codes (and <c>lpad</c> truncated it into a code in use), and the range a test takes depends on
    /// which classes share a database. A random code from E100000-E899999 (E0... are seeded, E9... belong to
    /// <c>EmployeeCopyTests</c>) is retried with another one only when that code is taken.
    /// </summary>
    public async Task InsertEmployeeAsync(string sql, params (string Name, object Value)[] parameters)
    {
        for (var attempt = 1; ; attempt++)
        {
            var code = "E" + RandomNumberGenerator.GetInt32(100_000, 900_000).ToString(System.Globalization.CultureInfo.InvariantCulture);
            await using var connection = new NpgsqlConnection(MigratorConnectionString);
            await connection.OpenAsync(TestContext.Current.CancellationToken);
            await using var transaction = await connection.BeginTransactionAsync(TestContext.Current.CancellationToken);
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            foreach (var (name, value) in parameters)
            {
                command.Parameters.AddWithValue(name, value);
            }

            command.Parameters.AddWithValue("code", code);
            try
            {
                await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
                await transaction.CommitAsync(TestContext.Current.CancellationToken);
                return;
            }
            catch (PostgresException e) when (e.SqlState == PostgresErrorCodes.UniqueViolation && e.ConstraintName == "uq_employee_code" && attempt < 5)
            {
                await transaction.RollbackAsync(TestContext.Current.CancellationToken);
            }
        }
    }

    public async Task ExecuteAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(MigratorConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        await command.ExecuteNonQueryAsync(TestContext.Current.CancellationToken);
    }

    public async Task<T> ScalarAsync<T>(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(MigratorConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand(sql, connection);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        return (T)(await command.ExecuteScalarAsync(TestContext.Current.CancellationToken))!;
    }

    public async Task<short[]> BrandIdsAsync(params string[] codes)
    {
        await using var connection = new NpgsqlConnection(MigratorConnectionString);
        await connection.OpenAsync(TestContext.Current.CancellationToken);
        await using var command = new NpgsqlCommand("SELECT id FROM catalog.brand WHERE code = ANY(@codes) ORDER BY id", connection);
        command.Parameters.AddWithValue("codes", codes);
        var ids = new List<short>();
        await using var reader = await command.ExecuteReaderAsync(TestContext.Current.CancellationToken);
        while (await reader.ReadAsync(TestContext.Current.CancellationToken))
        {
            ids.Add(reader.GetInt16(0));
        }

        return [.. ids];
    }

    /// <summary>
    /// After every test of the shared database: the copy-leak guard (STAGE_8_PLAN 12.1 F6, 15.19). A copy row or an undelivered
    /// catalogue event whose source is gone fails the run here, naming the table, instead of a later test failing by chance.
    /// </summary>
    public async ValueTask DisposeAsync()
    {
        try
        {
            var leaks = await CopyLeakGuard.FindAsync(MigratorConnectionString, CancellationToken.None);
            if (leaks.Count > 0)
            {
                throw new InvalidOperationException(
                    "Tests left copies of deleted records behind; remove them in the test's cleanup (STAGE_8_PLAN 12.1 F6):"
                    + Environment.NewLine + string.Join(Environment.NewLine, leaks));
            }
        }
        finally
        {
            // The copy goes with the container when the test run ends (Testcontainers' reaper); dropping it here would wait for
            // the hosts' pooled connections to close.
            NpgsqlConnection.ClearPool(new NpgsqlConnection(MigratorConnectionString));
        }
    }
}

// The host tests run in six collections, in parallel, each on its own copy of the template (STAGE_8_PLAN 15.20 item 3,
// #386, 15.43); the classes are balanced by their measured duration. Collections 1-3 and 4-6 run on two CI runners
// (tools/integration_shards.py), the demo collection and the classes without one on a third. A new class joins the
// shortest collection.
[CollectionDefinition(Name)]
public sealed class IdentityDatabaseGroup : ICollectionFixture<IdentityDatabaseFixture>
{
    public const string Name = "Host database 1";
}

[CollectionDefinition(Name)]
public sealed class IdentityDatabaseGroup2 : ICollectionFixture<IdentityDatabaseFixture>
{
    public const string Name = "Host database 2";
}

[CollectionDefinition(Name)]
public sealed class IdentityDatabaseGroup3 : ICollectionFixture<IdentityDatabaseFixture>
{
    public const string Name = "Host database 3";
}

[CollectionDefinition(Name)]
public sealed class IdentityDatabaseGroup4 : ICollectionFixture<IdentityDatabaseFixture>
{
    public const string Name = "Host database 4";
}

[CollectionDefinition(Name)]
public sealed class IdentityDatabaseGroup5 : ICollectionFixture<IdentityDatabaseFixture>
{
    public const string Name = "Host database 5";
}

[CollectionDefinition(Name)]
public sealed class IdentityDatabaseGroup6 : ICollectionFixture<IdentityDatabaseFixture>
{
    public const string Name = "Host database 6";
}
