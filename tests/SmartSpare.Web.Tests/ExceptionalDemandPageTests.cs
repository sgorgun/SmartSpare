using Bunit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Inventory;
using SmartSpare.Web.Client.Features.Inventory;
using SmartSpare.Web.Client.Http;

namespace SmartSpare.Web.Tests;

/// <summary>
/// The exceptional-demand screen (US08, #104): candidates and flagged lines, flagging and unflagging with the planner's
/// reason, and no request without one.
/// </summary>
public sealed class ExceptionalDemandPageTests : ClientTestContext
{
    private static readonly DateTimeOffset At = new(2026, 10, 14, 9, 30, 0, TimeSpan.Zero);

    private readonly FakeExceptionalDemandClient _inventory = new();

    public ExceptionalDemandPageTests()
    {
        Services.AddScoped<InventoryClient>(_ => _inventory);
        Services.AddLogging();
        Services.AddPermissionAuthorization();
        Services.AddTransient<IAuthorizationService, DefaultAuthorizationService>();
        UseWebAssemblyRenderer();
        Render<MudPopoverProvider>();
    }

    [Fact]
    public void Candidates_and_flagged_lines_are_listed_with_their_figures()
    {
        var page = Render<ExceptionalDemandPage>(p => p.AddCascadingValue(State(User("planner", AppRoles.InventoryPlanner))));

        page.WaitForAssertion(() => page.Find("[data-testid=exceptional-candidates]").TextContent.ShouldContain("RE504836"));
        page.Find("[data-testid=exceptional-candidates]").TextContent.ShouldContain("VLN");
        page.Find("[data-testid=exceptional-flags]").TextContent.ShouldContain("One-off export order");
        page.Find("[data-testid=flag-48211]").GetAttribute("aria-label").ShouldBe("Flag the line of RE504836 as exceptional");
    }

    [Fact]
    public void Flagging_without_a_reason_sends_nothing_and_asks_for_one()
    {
        var page = Render<ExceptionalDemandPage>(p => p.AddCascadingValue(State(User("planner", AppRoles.InventoryPlanner))));
        page.WaitForAssertion(() => page.Find("[data-testid=flag-48211]"));

        page.Find("[data-testid=flag-48211]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=exceptional-error]").TextContent.ShouldContain("at least 5 characters"));
        _inventory.Changes.ShouldBeEmpty();
    }

    [Fact]
    public void A_line_is_flagged_and_unflagged_with_the_planner_s_reason()
    {
        var page = Render<ExceptionalDemandPage>(p => p.AddCascadingValue(State(User("planner", AppRoles.InventoryPlanner))));
        page.WaitForAssertion(() => page.Find("[data-testid=flag-48211]"));

        page.Find("input[data-testid=exceptional-reason], [data-testid=exceptional-reason] input").Change("One-off export order");
        page.Find("[data-testid=flag-48211]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=exceptional-notice]").TextContent.ShouldContain("flagged"));
        _inventory.Changes.ShouldBe([("flag", new ExceptionalDemandChange(48211, At, "One-off export order"))]);

        page.Find("input[data-testid=exceptional-reason], [data-testid=exceptional-reason] input").Change("Regular customer order");
        page.Find("[data-testid=unflag-48100]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=exceptional-notice]").TextContent.ShouldContain("removed"));
        _inventory.Changes[1].ShouldBe(("unflag", new ExceptionalDemandChange(48100, At.AddDays(-30), "Regular customer order")));
    }

    private sealed class FakeExceptionalDemandClient() : InventoryClient(new HttpClient())
    {
        public List<(string Action, ExceptionalDemandChange Change)> Changes { get; } = [];

        public override Task<ApiResult<List<ExceptionalDemandCandidate>>> ListExceptionalDemandCandidatesAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult.Success(new List<ExceptionalDemandCandidate>
            {
                new(48211, At, 1, "VLN", 1042, "RE504836", "Engine oil filter", "ISSUE_SALE", 120m, 4.2m, 6.1m, 19.0m),
            }));

        public override Task<ApiResult<List<ExceptionalDemandFlag>>> ListExceptionalDemandFlagsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(ApiResult.Success(new List<ExceptionalDemandFlag>
            {
                new(48100, At.AddDays(-30), "KLP", 1043, "AH128449", "Fuel filter", 80m, "One-off export order", "manual", At),
            }));

        public override Task<ApiResult<NoContent>> FlagExceptionalDemandAsync(ExceptionalDemandChange request, CancellationToken cancellationToken = default)
        {
            Changes.Add(("flag", request));
            return Task.FromResult(ApiResult.Success(new NoContent()));
        }

        public override Task<ApiResult<NoContent>> UnflagExceptionalDemandAsync(ExceptionalDemandChange request, CancellationToken cancellationToken = default)
        {
            Changes.Add(("unflag", request));
            return Task.FromResult(ApiResult.Success(new NoContent()));
        }
    }
}
