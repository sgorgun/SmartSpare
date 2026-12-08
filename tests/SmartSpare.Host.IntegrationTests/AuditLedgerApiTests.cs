using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Reporting;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// The audit ledger (STAGE_9_PLAN 3, PR 9d, #307, UC08, US18): an administrator and the sponsor browse it through
/// <c>mart.audit_ledger(...)</c>, newest first, filtered and keyset-paged; a planner does not; a malformed filter is refused
/// before the database sees it.
/// </summary>
[Trait("Category", "Integration")]
[Collection(IdentityDatabaseGroup5.Name)]
public sealed class AuditLedgerApiTests(IdentityDatabaseFixture database) : IAsyncLifetime
{
    private const string Table = "test.audit_ledger_9d";

    private static readonly TestUser Administrator = TestUser.Create("audit.admin", [AppRoles.Administrator]);
    private static readonly TestUser Sponsor = TestUser.Create("audit.sponsor", [AppRoles.Sponsor]);
    private static readonly TestUser Planner = TestUser.Create("audit.planner", [AppRoles.InventoryPlanner]);

    private readonly string _record = Guid.NewGuid().ToString("N")[..12];   // each test's own record: the trail is append-only
    private HostFactory _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };

        // Three changes of one test record, a minute apart; the audit trail is append-only, so the rows stay (own table name).
        await database.ExecuteAsync(
            $"INSERT INTO audit.audit_log (occurred_at, action, table_name, record_id, old_values, new_values, changed_columns, reason) VALUES "
            + $"(now() - interval '3 minutes', 'INSERT', '{Table}', '{_record}', NULL, '{{\"id\": 7, \"name\": \"A\"}}', NULL, 'created'), "
            + $"(now() - interval '2 minutes', 'UPDATE', '{Table}', '{_record}', '{{\"id\": 7, \"name\": \"A\"}}', '{{\"id\": 7, \"name\": \"B\"}}', ARRAY['name'], 'renamed'), "
            + $"(now() - interval '1 minute', 'UPDATE', '{Table}', '{_record}', '{{\"id\": 7, \"name\": \"B\"}}', '{{\"id\": 7, \"name\": \"C\"}}', ARRAY['name'], 'renamed again')");
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task An_administrator_pages_through_one_record_newest_first()
    {
        var first = await PageAsync(Administrator, $"table={Table}&record={_record}&limit=2");

        first.Entries.Select(e => e.Reason).ShouldBe(["renamed again", "renamed"]);
        first.Entries[0].ChangedColumns.ShouldBe(["name"]);
        first.Entries[0].NewValues.ShouldNotBeNull().ShouldContain("\"C\"");
        first.NextCursor.ShouldNotBeNull("a third entry is older");

        var second = await PageAsync(Administrator, $"table={Table}&record={_record}&limit=2&cursor={Uri.EscapeDataString(first.NextCursor)}");
        second.Entries.Single().Action.ShouldBe("INSERT");
        second.Entries.Single().OldValues.ShouldBeNull();
        second.NextCursor.ShouldBeNull("the last page");
    }

    [Fact]
    public async Task The_sponsor_filters_by_operation_and_a_planner_is_refused()
    {
        var updates = await PageAsync(Sponsor, $"table={Table}&record={_record}&action=UPDATE");
        updates.Entries.Count.ShouldBe(2);
        updates.Entries.ShouldAllBe(e => e.Action == "UPDATE" && e.Table == Table);

        using var planner = await GetAsync(Planner, $"table={Table}");
        planner.StatusCode.ShouldBe(HttpStatusCode.Forbidden, "a planner has no Audit.Log.View");
    }

    [Theory]
    [InlineData("action=TRUNCATE")]
    [InlineData("cursor=not-a-cursor")]
    [InlineData("limit=500")]
    public async Task A_malformed_filter_is_refused_before_the_database(string query)
    {
        using var response = await GetAsync(Administrator, query);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    private async Task<AuditLedgerPage> PageAsync(TestUser user, string query)
    {
        using var response = await GetAsync(user, query);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<AuditLedgerPage>(Ct))!;
    }

    private async Task<HttpResponseMessage> GetAsync(TestUser user, string query)
    {
        using var browser = _host.NewBrowser();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/api/v1/reporting/audit?" + query, UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _host.Token(user.Principal()));
        var response = await browser.Client.SendAsync(request, Ct);
        await response.Content.LoadIntoBufferAsync(Ct);
        return response;
    }
}
