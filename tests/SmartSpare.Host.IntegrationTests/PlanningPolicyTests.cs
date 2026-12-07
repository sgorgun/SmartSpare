using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Npgsql;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// The planning policy (STAGE_8_PLAN 5.1, PR 8g2a): every planning role reads it, only a holder of Forecasting.Policy.Edit
/// changes it, a change needs If-Match, the database refuses a write without the permission, and every change is audited.
/// </summary>
[Trait("Category", "Integration")]
[Collection(IdentityDatabaseGroup6.Name)]
public sealed class PlanningPolicyTests(IdentityDatabaseFixture database) : IAsyncLifetime
{
    private const string Path = "/api/v1/forecasting/policy";

    private static readonly TestUser Admin = TestUser.Create("policy.admin", [AppRoles.Administrator]);
    private static readonly TestUser Planner = TestUser.Create("policy.planner", [AppRoles.InventoryPlanner]);
    private static readonly TestUser BrandManager = TestUser.Create("policy.brand", [AppRoles.BrandManager]);
    private static readonly TestUser Keeper = TestUser.Create("policy.keeper", [AppRoles.WarehouseKeeper]);

    private HostFactory _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        // Back to the seed row for the other classes of this collection.
        await database.ExecuteAsync("UPDATE forecast.planning_policy SET service_level = 0.950, review_weeks = 1, horizon_weeks = 12");
        await _host.DisposeAsync();
    }

    [Fact]
    public async Task Every_planning_role_reads_the_seeded_policy_with_its_z_and_a_keeper_does_not()
    {
        foreach (var user in new[] { Planner, BrandManager, Admin })
        {
            using var response = await SendAsync(HttpMethod.Get, null, user);
            response.StatusCode.ShouldBe(HttpStatusCode.OK, user.UserName);
            var policy = (await response.Content.ReadFromJsonAsync<PlanningPolicyDto>(Ct))!;
            policy.ShouldBe(policy with { ServiceLevel = 0.950m, Z = 1.645m, ReviewWeeks = 1, HorizonWeeks = 12 }, "the seed row: 95 %, one week, twelve weeks");
        }

        using var keeper = await SendAsync(HttpMethod.Get, null, Keeper);
        keeper.StatusCode.ShouldBe(HttpStatusCode.Forbidden, "a warehouse keeper does not plan");
    }

    [Fact]
    public async Task Only_the_policy_permission_changes_it_with_the_version_read_and_every_change_is_audited()
    {
        var current = await ReadAsync();
        var auditedBefore = await database.ScalarAsync<long>("SELECT count(*) FROM audit.audit_log WHERE table_name = 'forecast.planning_policy'");

        using (var planner = await SendAsync(HttpMethod.Put, new PlanningPolicyWrite(0.975m, 1, 12), Planner, current.Version))
        {
            planner.StatusCode.ShouldBe(HttpStatusCode.Forbidden, "a planner runs forecasts but does not set the policy (STAGE_8_PLAN 9)");
        }

        using (var noVersion = await SendAsync(HttpMethod.Put, new PlanningPolicyWrite(0.975m, 1, 12), Admin))
        {
            noVersion.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await Problem.ReadAsync(noVersion)).Code.ShouldBe("Catalog.VersionRequired");
        }

        PlanningPolicyDto changed;
        using (var change = await SendAsync(HttpMethod.Put, new PlanningPolicyWrite(0.975m, 2, 8), Admin, current.Version))
        {
            change.StatusCode.ShouldBe(HttpStatusCode.OK, await change.Content.ReadAsStringAsync(Ct));
            changed = (await change.Content.ReadFromJsonAsync<PlanningPolicyDto>(Ct))!;
        }

        changed.ShouldBe(changed with { ServiceLevel = 0.975m, Z = 1.960m, ReviewWeeks = 2, HorizonWeeks = 8 });
        changed.Version.ShouldNotBe(current.Version);
        (await ReadAsync()).ShouldBe(changed, "what the change answers is what a reader sees");

        using (var stale = await SendAsync(HttpMethod.Put, new PlanningPolicyWrite(0.900m, 1, 12), Admin, current.Version))
        {
            stale.StatusCode.ShouldBe(HttpStatusCode.Conflict, "a concurrent change is never overwritten");
        }

        (await database.ScalarAsync<long>("SELECT count(*) FROM audit.audit_log WHERE table_name = 'forecast.planning_policy'"))
            .ShouldBe(auditedBefore + 1, "the change is audited; the refused ones never reached the table");
    }

    [Theory]
    [InlineData(0.799, 1, 12)]
    [InlineData(1.0, 1, 12)]
    [InlineData(0.9501, 1, 12)]
    [InlineData(0.95, 0, 12)]
    [InlineData(0.95, 5, 12)]
    [InlineData(0.95, 1, 3)]
    [InlineData(0.95, 1, 13)]
    public async Task A_policy_outside_its_bounds_is_refused_in_plain_language(double serviceLevel, int reviewWeeks, int horizonWeeks)
    {
        var current = await ReadAsync();

        using var response = await SendAsync(HttpMethod.Put, new PlanningPolicyWrite((decimal)serviceLevel, reviewWeeks, horizonWeeks), Admin, current.Version);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync(Ct)).ShouldMatch("service level|review period|forecast horizon");
        (await ReadAsync()).ShouldBe(current, "nothing changed");
    }

    [Fact]
    public async Task The_database_refuses_a_policy_write_without_the_permission()
    {
        (await database.ScalarAsync<long>("SELECT count(*) FROM forecast.planning_policy")).ShouldBe(1, "the policy row exists");
        await using var connection = new NpgsqlConnection(database.ApiConnectionString);
        await connection.OpenAsync(Ct);
        await using var transaction = await connection.BeginTransactionAsync(Ct);
        await using (var session = new NpgsqlCommand(
            "SELECT set_config('app.user_id', @u, true), set_config('app.user_permissions', @p, true)", connection, transaction))
        {
            session.Parameters.AddWithValue("u", Planner.Id.ToString());
            session.Parameters.AddWithValue("p", string.Join(',', DefaultRoles.Bundles[AppRoles.InventoryPlanner]));
            await session.ExecuteNonQueryAsync(Ct);
        }

        await using var write = new NpgsqlCommand("UPDATE forecast.planning_policy SET service_level = 0.800", connection, transaction);
        var error = await Should.ThrowAsync<PostgresException>(() => write.ExecuteNonQueryAsync(Ct));

        error.SqlState.ShouldBe("SS301", "the endpoint's permission is checked by the database too");
    }

    private async Task<PlanningPolicyDto> ReadAsync()
    {
        using var response = await SendAsync(HttpMethod.Get, null, Admin);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<PlanningPolicyDto>(Ct))!;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, object? body, TestUser user, string? version = null)
    {
        using var browser = _host.NewBrowser();
        using var request = new HttpRequestMessage(method, new Uri(Path, UriKind.Relative)) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _host.Token(user.Principal()));
        if (version is not null)
        {
            request.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{version}\""));
        }

        var response = await browser.Client.SendAsync(request, Ct);
        await response.Content.LoadIntoBufferAsync(Ct);
        return response;
    }
}
