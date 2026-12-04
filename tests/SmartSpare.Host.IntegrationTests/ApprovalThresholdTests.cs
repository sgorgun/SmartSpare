using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Npgsql;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Procurement;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// The approval threshold per currency (STAGE_7_PLAN 14.12, PR 7o1a): every role reads the thresholds, only a holder of
/// Procurement.ApprovalThreshold.Edit sets or removes one, a change needs If-Match, the database refuses a write without
/// the permission, and every change is audited.
/// </summary>
[Trait("Category", "Integration")]
[Collection(IdentityDatabaseGroup3.Name)]
public sealed class ApprovalThresholdTests(IdentityDatabaseFixture database) : IAsyncLifetime
{
    private const string Currency = "CHF";

    private static readonly TestUser Admin = TestUser.Create("threshold.admin", [AppRoles.Administrator]);
    private static readonly TestUser Planner = TestUser.Create("threshold.planner", [AppRoles.InventoryPlanner]);
    private static readonly TestUser Keeper = TestUser.Create("threshold.keeper", [AppRoles.WarehouseKeeper]);

    private HostFactory _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };
        await database.ExecuteAsync("DELETE FROM procurement.approval_threshold WHERE currency_code = @c", ("c", Currency));
    }

    public async ValueTask DisposeAsync()
    {
        await database.ExecuteAsync("DELETE FROM procurement.approval_threshold WHERE currency_code = @c", ("c", Currency));
        await _host.DisposeAsync();
    }

    [Fact]
    public async Task Every_role_reads_the_thresholds_and_the_seed_keeps_the_former_constant()
    {
        using var response = await SendAsync(HttpMethod.Get, "/api/v1/procurement/approval-thresholds", null, Keeper);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var thresholds = (await response.Content.ReadFromJsonAsync<List<ApprovalThresholdDto>>(Ct))!;
        thresholds.ShouldContain(t => t.CurrencyCode == "EUR" && t.Amount == 5000.00m, "the former EUR 5,000 constant is the seed row");
    }

    [Fact]
    public async Task Only_the_threshold_permission_sets_a_threshold_and_a_change_needs_the_version_read()
    {
        using (var planner = await SendAsync(HttpMethod.Put, $"/api/v1/procurement/approval-thresholds/{Currency}", new ApprovalThresholdWrite(4000), Planner))
        {
            planner.StatusCode.ShouldBe(HttpStatusCode.Forbidden, "a planner creates orders but never sets their threshold (14.12)");
        }

        ApprovalThresholdDto created;
        using (var create = await SendAsync(HttpMethod.Put, $"/api/v1/procurement/approval-thresholds/{Currency.ToLowerInvariant()}", new ApprovalThresholdWrite(4000), Admin))
        {
            create.StatusCode.ShouldBe(HttpStatusCode.OK, await create.Content.ReadAsStringAsync(Ct));
            created = (await create.Content.ReadFromJsonAsync<ApprovalThresholdDto>(Ct))!;
            created.ShouldBe(created with { CurrencyCode = Currency, Amount = 4000 });
        }

        using (var noVersion = await SendAsync(HttpMethod.Put, $"/api/v1/procurement/approval-thresholds/{Currency}", new ApprovalThresholdWrite(4500), Admin))
        {
            noVersion.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await Problem.ReadAsync(noVersion)).Code.ShouldBe("Catalog.VersionRequired");
        }

        ApprovalThresholdDto changed;
        using (var change = await SendAsync(HttpMethod.Put, $"/api/v1/procurement/approval-thresholds/{Currency}", new ApprovalThresholdWrite(4500), Admin, created.Version))
        {
            change.StatusCode.ShouldBe(HttpStatusCode.OK, await change.Content.ReadAsStringAsync(Ct));
            changed = (await change.Content.ReadFromJsonAsync<ApprovalThresholdDto>(Ct))!;
            changed.Amount.ShouldBe(4500);
        }

        using (var stale = await SendAsync(HttpMethod.Put, $"/api/v1/procurement/approval-thresholds/{Currency}", new ApprovalThresholdWrite(9000), Admin, created.Version))
        {
            stale.StatusCode.ShouldBe(HttpStatusCode.Conflict, "a concurrent change is never overwritten");
        }

        (await database.ScalarAsync<long>(
            "SELECT count(*) FROM audit.audit_log WHERE table_name = 'procurement.approval_threshold' AND record_id = (SELECT id::text FROM procurement.approval_threshold WHERE currency_code = @c)",
            ("c", Currency))).ShouldBeGreaterThanOrEqualTo(2, "both the creation and the change are audited");

        using (var remove = await SendAsync(HttpMethod.Delete, $"/api/v1/procurement/approval-thresholds/{Currency}", null, Admin, changed.Version))
        {
            remove.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        using var gone = await SendAsync(HttpMethod.Delete, $"/api/v1/procurement/approval-thresholds/{Currency}", null, Admin, changed.Version);
        gone.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await Problem.ReadAsync(gone)).Code.ShouldBe("Procurement.ApprovalThresholdNotFound");
    }

    [Fact]
    public async Task An_unknown_currency_and_a_bad_amount_are_refused()
    {
        using (var unknown = await SendAsync(HttpMethod.Put, "/api/v1/procurement/approval-thresholds/XYZ", new ApprovalThresholdWrite(100), Admin))
        {
            unknown.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
            (await Problem.ReadAsync(unknown)).Code.ShouldBe("Procurement.UnknownCurrency");
        }

        using var zero = await SendAsync(HttpMethod.Put, $"/api/v1/procurement/approval-thresholds/{Currency}", new ApprovalThresholdWrite(0), Admin);
        zero.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task The_database_refuses_a_threshold_write_without_the_permission()
    {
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

        await using var write = new NpgsqlCommand("UPDATE procurement.approval_threshold SET amount = 1 WHERE currency_code = 'EUR'", connection, transaction);
        var error = await Should.ThrowAsync<PostgresException>(() => write.ExecuteNonQueryAsync(Ct));

        error.SqlState.ShouldBe("SS301", "the endpoint's permission is checked by the database too (#232)");
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body, TestUser user, string? version = null)
    {
        using var browser = _host.NewBrowser();
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative)) { Content = body is null ? null : JsonContent.Create(body) };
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
