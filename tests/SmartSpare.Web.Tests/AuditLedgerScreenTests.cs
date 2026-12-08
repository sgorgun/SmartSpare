using Bunit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Reporting;
using SmartSpare.Web.Client.Features.Reporting;
using SmartSpare.Web.Client.Http;

namespace SmartSpare.Web.Tests;

/// <summary>
/// The audit ledger screen (STAGE_9_PLAN 3, PR 9d, #307): newest entries first with who (initials), what, the change as
/// old → new per column and the reason; the filters go to the API, and "Older entries" follows the cursor.
/// </summary>
public sealed class AuditLedgerScreenTests : ClientTestContext
{
    private static readonly DateTimeOffset At = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    private static readonly string NextCursor = AuditLedgerSearch.Cursor(At.AddMinutes(-5), 1);

    private readonly FakeReportingClient _reporting = new();

    public AuditLedgerScreenTests()
    {
        Services.AddScoped<ReportingClient>(_ => _reporting);
        Services.AddLogging();
        Services.AddPermissionAuthorization();
        Services.AddTransient<IAuthorizationService, DefaultAuthorizationService>();
        UseWebAssemblyRenderer();
        Render<MudPopoverProvider>();
    }

    [Fact]
    public void An_update_shows_its_actor_as_initials_and_each_changed_column_from_old_to_new()
    {
        var page = Render<AuditLedgerScreen>(p => p.AddCascadingValue(State(User("sponsor", AppRoles.Sponsor))));

        page.WaitForAssertion(() => page.FindAll("[data-testid=audit-who]").Count.ShouldBe(2));
        page.FindAll("[data-testid=audit-who]")[0].TextContent.ShouldBe("R. K.");
        page.FindAll("[data-testid=audit-change]")[0].TextContent.ShouldBe("name: Panevezys hub → Panevėžys hub");
        page.FindAll("[data-testid=audit-who]")[1].TextContent.ShouldBe("System (smartspare_jobs)", "a job has no person");
        page.Find("[data-testid=audit-more]");
    }

    [Fact]
    public void Older_entries_follow_the_cursor_and_a_search_sends_the_filters()
    {
        var page = Render<AuditLedgerScreen>(p => p.AddCascadingValue(State(User("admin", AppRoles.Administrator))));
        page.WaitForAssertion(() => page.Find("[data-testid=audit-more]"));

        page.Find("[data-testid=audit-more]").Click();
        page.WaitForAssertion(() => _reporting.Queries[^1].Cursor.ShouldBe(NextCursor));

        page.Find("input[data-testid=audit-table]").Change("inventory.warehouse");
        page.WaitForElement("[data-testid=audit-search]").Click();
        page.WaitForAssertion(() => _reporting.Queries[^1].ShouldBe(new AuditLedgerQuery(Table: "inventory.warehouse")));
    }

    [Fact]
    public void No_match_and_a_refusal_are_said_in_words()
    {
        _reporting.Next = ApiResult.Success(new AuditLedgerPage([], null));
        var empty = Render<AuditLedgerScreen>(p => p.AddCascadingValue(State(User("admin", AppRoles.Administrator))));
        empty.WaitForAssertion(() => empty.Find("[data-testid=audit-empty]"));

        _reporting.Next = ApiResult.Failure<AuditLedgerPage>(new ProblemInfo(403, "Authorization.Forbidden", null, "Not allowed.", "t1"));
        var refused = Render<AuditLedgerScreen>(p => p.AddCascadingValue(State(User("admin", AppRoles.Administrator))));
        refused.WaitForAssertion(() => refused.Find("[data-testid=audit-error]"));
        refused.FindAll("[data-testid=audit-entries]").ShouldBeEmpty();
    }

    private sealed class FakeReportingClient() : ReportingClient(new HttpClient())
    {
        public ApiResult<AuditLedgerPage>? Next { get; set; }

        public List<AuditLedgerQuery> Queries { get; } = [];

        public override Task<ApiResult<AuditLedgerPage>> GetAuditAsync(AuditLedgerQuery filter, CancellationToken cancellationToken = default)
        {
            Queries.Add(filter);
            return Task.FromResult(Next ?? ApiResult.Success(new AuditLedgerPage(
            [
                new(2, At, "UPDATE", "inventory.warehouse", "4", ["name"], """{"name": "Panevezys hub"}""", """{"name": "Panevėžys hub"}""",
                    "Spelling", "R. K.", "rasa.kazlauskiene", "smartspare_api"),
                new(1, At.AddMinutes(-5), "INSERT", "inventory.stock_reservation", "9", [], null, """{"id": 9}""", null, null, null, "smartspare_jobs"),
            ], NextCursor)));
        }
    }
}
