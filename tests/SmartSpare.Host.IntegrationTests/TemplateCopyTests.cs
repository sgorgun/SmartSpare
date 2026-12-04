using System.Text.RegularExpressions;
using Npgsql;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// The copies the host tests run on (STAGE_8_PLAN 15.20 item 3, #386): a copy of the migrated template must be the database a
/// fresh migration gives, privileges included, because <c>CREATE DATABASE ... TEMPLATE</c> does not copy database-level grants;
/// and the template stays read-only, so no test can change what the other collections start from.
/// </summary>
[Trait("Category", "Integration")]
[Collection(IdentityDatabaseGroup.Name)]
public sealed partial class TemplateCopyTests(IdentityDatabaseFixture database)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_copy_passes_the_privilege_self_check_as_a_freshly_migrated_database_does()
    {
        (await database.ScalarAsync<long>("SELECT count(*) FROM util.v_privilege_findings"))
            .ShouldBe(0, "the self-check of a copy is empty, as on a freshly migrated database");
    }

    [Fact]
    public async Task A_copy_grants_the_database_privileges_of_the_bootstrap_and_nothing_to_public()
    {
        var server = await HostDatabaseServer.GetAsync();
        var grant = HostDatabaseServer.DatabaseGrants(server.Options).Single(s => s.Contains("GRANT CONNECT", StringComparison.Ordinal));
        var expected = LoginList().Match(grant).Groups[1].Value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal).ToList();
        expected.ShouldContain("smartspare_api");

        var connecting = new List<string>();
        await using (var connection = new NpgsqlConnection(database.MigratorConnectionString))
        {
            await connection.OpenAsync(Ct);
            await using var command = new NpgsqlCommand(
                "SELECT r.rolname FROM pg_roles r WHERE r.rolcanlogin AND NOT r.rolsuper AND has_database_privilege(r.rolname, current_database(), 'CONNECT') ORDER BY 1",
                connection);
            await using var reader = await command.ExecuteReaderAsync(Ct);
            while (await reader.ReadAsync(Ct))
            {
                connecting.Add(reader.GetString(0));
            }
        }

        connecting.Order(StringComparer.Ordinal).ToList().ShouldBe(expected, customMessage: "exactly the logins the bootstrap grants CONNECT on a real database");
        (await database.ScalarAsync<bool>(
                "SELECT NOT EXISTS (SELECT 1 FROM pg_database d, aclexplode(d.datacl) a WHERE d.datname = current_database() AND a.grantee = 0)"))
            .ShouldBeTrue("PUBLIC holds no privilege on the copy (the bootstrap revokes them)");
        database.DatabaseName.ShouldStartWith("smartspare_c");
    }

    [Fact]
    public async Task The_template_is_read_only()
    {
        (await database.ScalarAsync<bool>("SELECT datistemplate AND NOT datallowconn FROM pg_database WHERE datname = 'smartspare'"))
            .ShouldBeTrue("the template accepts no connection while the collections copy it");
        (await database.ScalarAsync<long>("SELECT count(*) FROM pg_stat_activity WHERE datname = 'smartspare'"))
            .ShouldBe(0, "nothing is connected to the template");
    }

    [GeneratedRegex(@"\bTO\s+([a-z_,\s]+?)\s*;?\s*$", RegexOptions.Singleline)]
    private static partial Regex LoginList();
}
