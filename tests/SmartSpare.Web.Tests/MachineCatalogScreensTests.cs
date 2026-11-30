using System.Text.Json;
using Bunit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using MudBlazor;
using SmartSpare.ApiContracts;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Fleet;
using SmartSpare.ApiContracts.Inventory;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.Web.Client.Features.Fleet;
using SmartSpare.Web.Client.Features.Inventory;
using SmartSpare.Web.Client.Features.MasterData;
using SmartSpare.Web.Client.Http;

namespace SmartSpare.Web.Tests;

/// <summary>
/// The machine catalogue on the machine screens (STAGE_7_PLAN 12.6, PR 7l3b): the fleet label shown as the display name,
/// the inactive and decommissioned badges, the editable card with VIN, name and hours read-only and its version from
/// MachineDetails.record, the duplicate-label conflict explained, a stale version offering a reload, and decommissioning
/// refused with the open orders.
/// </summary>
public sealed class MachineCatalogScreensTests : ClientTestContext
{
    private static readonly MachineDto Record = new(7, "FT724KLP2024DEMO", "724 Vario (2024)", "Tractor #2", 4, 142, 1, 3, 2024,
        new DateOnly(2024, 3, 15), MachineStatuses.Active, 1492, false, "41");

    private readonly FakeFleetClient _fleet = new();
    private readonly FakeMachineCatalog _catalog = new();

    public MachineCatalogScreensTests()
    {
        _fleet.NextMachine = ApiResult.Success(FakeFleetClient.Machine with
        {
            Machine = FakeFleetClient.Machine.Machine with { DisplayName = "Tractor #2", FleetLabel = "Tractor #2" },
            Record = Record,
        });
        Services.AddScoped<FleetClient>(_ => _fleet);
        Services.AddScoped<CatalogClient>(_ => _catalog);
        Services.AddScoped<InventoryClient>(_ => new FakeWarehouses());
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 11, 30, 9, 0, 0, TimeSpan.Zero)));
        Services.AddLogging();
        Services.AddPermissionAuthorization();
        Services.AddTransient<IAuthorizationService, DefaultAuthorizationService>();
        UseWebAssemblyRenderer();
        Render<MudPopoverProvider>();
    }

    [Fact]
    public void The_list_shows_the_display_name_with_the_vin_and_flags_inactive_and_decommissioned_machines()
    {
        _fleet.NextMachines = ApiResult.Success(new PagedResponse<MachineSummary>(
        [
            FakeFleetClient.Summary(1, "JD6R150VLN2019OVD", MaintenanceDueStatuses.Overdue) with { DisplayName = "JD-3", FleetLabel = "JD-3", MachineStatus = MachineStatuses.Inactive },
            FakeFleetClient.Summary(2, "FT724KLP2018OLD01", MaintenanceDueStatuses.Ok) with { DisplayName = "724 Vario (2018)", MachineStatus = MachineStatuses.Decommissioned },
            FakeFleetClient.Summary(7, "FT724KLP2024DEMO", MaintenanceDueStatuses.DueSoon) with { DisplayName = "724 Vario (2024)" },
        ], 1, FleetSearch.DefaultPageSize, 3));

        var page = Render<MachinesPage>(p => p.AddCascadingValue(State(User("keeper", AppRoles.WarehouseKeeper))));

        page.WaitForAssertion(() => page.FindAll("[data-testid=machine-row-name]").Select(n => n.TextContent).ShouldBe(["JD-3", "724 Vario (2018)", "724 Vario (2024)"]));
        page.Markup.ShouldContain("JD6R150VLN2019OVD");
        page.Find("[data-testid=machine-status-inactive]").TextContent.ShouldContain("Inactive");
        page.Find("[data-testid=machine-status-inactive] [aria-label]").GetAttribute("aria-label").ShouldBe("Status: Inactive");
        page.Find("[data-testid=machine-status-decommissioned]").TextContent.ShouldContain("Decommissioned");
        page.FindAll("[data-testid=machine-register]").ShouldBeEmpty("a keeper cannot register machines");
    }

    [Fact]
    public void An_engineer_registers_a_machine_only_with_the_shared_rules_met()
    {
        var page = Render<MachinesPage>(p => p.AddCascadingValue(State(User("engineer", AppRoles.ServiceEngineer))));

        page.WaitForAssertion(() => page.Find("[data-testid=machine-register]").Click());
        page.WaitForAssertion(() => page.Find("[data-testid=catalog-editor]"));
        page.Find("input[data-testid=machine-year], [data-testid=machine-year] input").GetAttribute("value").ShouldBe("2026", "the year comes from the clock");
        page.Find("[data-testid=catalog-save]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=catalog-editor-error]").TextContent.ShouldContain("Use the 8 to 20 letters and digits of the VIN."));
        page.Find("[data-testid=catalog-editor-error]").TextContent.ShouldContain("Choose the model.");
        _catalog.Creates.ShouldBeEmpty();
    }

    [Fact]
    public void The_card_edits_the_machine_with_vin_name_and_hours_read_only_and_the_version_it_read()
    {
        var page = Render<MachinePage>(p => p.Add(m => m.Id, 7).AddCascadingValue(State(User("engineer", AppRoles.ServiceEngineer))));

        page.WaitForAssertion(() => page.Find("[data-testid=machine-display-name]").TextContent.ShouldBe("Tractor #2"));
        page.Find("[data-testid=machine-vin]").TextContent.ShouldBe("FT724KLP2024DEMO");
        page.FindAll("[data-testid=machine-new-order]").ShouldHaveSingleItem("a machine in service takes orders");
        page.Find("[data-testid=machine-edit]").Click();
        page.WaitForAssertion(() => page.Find("[data-testid=catalog-editor]"));

        Disabled(page, "machine-vin-input").ShouldBeTrue("the VIN never changes");
        Disabled(page, "machine-name").ShouldBeTrue("the name comes from the model and the year");
        Disabled(page, "machine-hours-readonly").ShouldBeTrue("engine hours come only from readings");
        page.WaitForAssertion(() => page.Find("input[data-testid=machine-customer], [data-testid=machine-customer] input").GetAttribute("value").ShouldBe("CUST-000142 — Jonas Petraitis"));

        page.Find("input[data-testid=machine-label], [data-testid=machine-label] input").Change("Tractor #3");
        page.Find("[data-testid=catalog-save]").Click();

        page.WaitForAssertion(() => _catalog.Updates.ShouldHaveSingleItem().ShouldBe(
            (7L, new MachineWrite("FT724KLP2024DEMO", 4, 142, 1, 3, 2024, new DateOnly(2024, 3, 15), MachineStatuses.Active, "Tractor #3"), "41")));
        page.WaitForAssertion(() => page.FindAll("[data-testid=catalog-editor]").ShouldBeEmpty());
    }

    [Fact]
    public void A_fleet_label_the_customer_already_uses_is_explained()
    {
        _catalog.UpdateProblem = new ProblemInfo(409, "Database.UniqueViolation", "Conflict", null, null);
        var page = OpenEditor();

        page.Find("input[data-testid=machine-label], [data-testid=machine-label] input").Change("JD-3");
        page.Find("[data-testid=catalog-save]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=catalog-editor-error]").TextContent
            .ShouldBe("The customer already has a machine labelled “JD-3”. Fleet labels are unique per customer; choose another one or leave it empty."));
    }

    [Fact]
    public void A_stale_version_offers_a_reload_that_reads_the_machine_again()
    {
        _catalog.UpdateProblem = new ProblemInfo(409, "Database.ConcurrencyConflict", "Conflict", null, null);
        var page = OpenEditor();
        var reads = _fleet.MachineGets;

        page.Find("[data-testid=catalog-save]").Click();
        page.WaitForAssertion(() => page.Find("[data-testid=machine-editor-stale]"));
        page.FindAll("[data-testid=catalog-editor-error]").ShouldBeEmpty();

        _fleet.NextMachine = ApiResult.Success(_fleet.NextMachine!.Value! with { Record = Record with { Version = "42", FleetLabel = "Tractor #9" } });
        page.Find("[data-testid=machine-editor-reload]").Click();

        page.WaitForAssertion(() => _fleet.MachineGets.ShouldBe(reads + 1));
        page.WaitForAssertion(() => page.FindAll("[data-testid=machine-editor-stale]").ShouldBeEmpty());
        page.Find("input[data-testid=machine-label], [data-testid=machine-label] input").GetAttribute("value").ShouldBe("Tractor #9");
    }

    [Fact]
    public void Decommissioning_with_open_orders_is_refused_with_the_reasons()
    {
        _catalog.ActionProblem = new ProblemInfo(409, "SS501", "Conflict", null, null, ["Open service order SO-2026-000501."]);
        var page = Render<MachinePage>(p => p.Add(m => m.Id, 7).AddCascadingValue(State(User("engineer", AppRoles.ServiceEngineer))));

        page.WaitForAssertion(() => page.Find("[data-testid=catalog-archive]").TextContent.ShouldBe("Decommission"));
        page.Find("[data-testid=catalog-archive]").Click();
        page.WaitForAssertion(() => page.Find("[data-testid=catalog-archive-confirm]").TextContent.ShouldContain("Decommission Tractor #2?"));
        page.Find("[data-testid=catalog-archive-yes]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=catalog-archive-blocked]").TextContent.ShouldContain("open service orders"));
        page.Find("[data-testid=catalog-archive-blocked]").TextContent.ShouldContain("SO-2026-000501");
        _catalog.Actions.ShouldBe([(7L, "archive", "41")]);
    }

    [Fact]
    public void A_decommissioned_machine_is_restored_not_edited_and_a_keeper_gets_no_catalogue_actions()
    {
        _fleet.NextMachine = ApiResult.Success(_fleet.NextMachine!.Value! with
        {
            Machine = _fleet.NextMachine.Value!.Machine with { MachineStatus = MachineStatuses.Decommissioned },
            Record = Record with { Status = MachineStatuses.Decommissioned, IsArchived = true },
        });
        var engineer = Render<MachinePage>(p => p.Add(m => m.Id, 7).AddCascadingValue(State(User("engineer", AppRoles.ServiceEngineer))));
        engineer.WaitForAssertion(() => engineer.Find("[data-testid=catalog-restore]").TextContent.ShouldBe("Restore to active"));
        engineer.FindAll("[data-testid=machine-edit]").ShouldBeEmpty();
        engineer.Find("[data-testid=machine-status-decommissioned]");
        engineer.FindAll("[data-testid=machine-new-order]").ShouldBeEmpty("a decommissioned machine takes no service orders (14.11)");

        var keeper = Render<MachinePage>(p => p.Add(m => m.Id, 7).AddCascadingValue(State(User("keeper", AppRoles.WarehouseKeeper))));
        keeper.WaitForAssertion(() => keeper.Find("[data-testid=machine-history]"));
        keeper.FindAll("[data-testid=machine-edit]").ShouldBeEmpty();
        keeper.FindAll("[data-testid=catalog-restore]").ShouldBeEmpty();
    }

    [Fact]
    public void The_due_list_shows_the_display_name_and_flags_an_inactive_machine()
    {
        _fleet.ExtraDueRows.Add(new DueMaintenanceRow(9, "CL8700PNV2022XX", "Lexion 8700", "CLAAS", "CUST-000007", 5, "PNV", 1490,
            FakeFleetClient.Due("Engine service", 1500, 10, MaintenanceDueStatuses.DueSoon), MachineInactive: true, DisplayName: "Combine #2"));

        var page = Render<DueMaintenancePage>(p => p.AddCascadingValue(State(User("engineer", AppRoles.ServiceEngineer))));

        page.WaitForAssertion(() => page.FindAll("[data-testid=due-machine]").Select(m => m.TextContent).ShouldContain("Combine #2"));
        page.FindAll("[data-testid=machine-status-inactive]").ShouldHaveSingleItem();
        page.Markup.ShouldContain("CL8700PNV2022XX");
    }

    private IRenderedComponent<MachinePage> OpenEditor()
    {
        var page = Render<MachinePage>(p => p.Add(m => m.Id, 7).AddCascadingValue(State(User("engineer", AppRoles.ServiceEngineer))));
        page.WaitForAssertion(() => page.Find("[data-testid=machine-edit]").Click());
        page.WaitForAssertion(() => page.Find("[data-testid=catalog-editor]"));
        return page;
    }

    private static bool Disabled(IRenderedComponent<MachinePage> page, string testId) =>
        page.Find($"input[data-testid={testId}], [data-testid={testId}] input").HasAttribute("disabled");
}

/// <summary>A <see cref="CatalogClient"/> for the machine editor: the model, customer and hub of the machine, writes and actions.</summary>
public sealed class FakeMachineCatalog() : CatalogClient(new HttpClient())
{
    public ProblemInfo? UpdateProblem { get; set; }

    public ProblemInfo? ActionProblem { get; set; }

    public List<MachineWrite> Creates { get; } = [];

    public List<(long Id, MachineWrite Body, string Version)> Updates { get; } = [];

    public List<(long Id, string Action, string Version)> Actions { get; } = [];

    public override Task<ApiResult<T>> GetAsync<T>(string route, long id, CancellationToken cancellationToken = default)
    {
        object item = route switch
        {
            "api/v1/fleet/machine-models" => new MachineModelDto((int)id, "FT-724", "724 Vario", 1, 1, false, "1"),
            "api/v1/fleet/customers" => new CustomerDto(id, "CUST-000142", "Jonas Petraitis", false, CustomerKinds.Individual, 3, null, null, false, "1"),
            _ => throw new InvalidOperationException(route),
        };
        return Task.FromResult(ApiResult.Success((T)item));
    }

    public override Task<ApiResult<PagedResponse<T>>> ListAsync<T>(
        string route, string? search, bool archived, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        object items = route == "api/v1/inventory/warehouses"
            ? new PagedResponse<WarehouseDto>(archived ? [] : [new(3, "KLP", "Klaipėda hub", "Klaipėda", null, false, null, null, false, "1")], page, pageSize, archived ? 0 : 1)
            : throw new InvalidOperationException(route);
        return Task.FromResult(ApiResult.Success((PagedResponse<T>)items));
    }

    public override Task<ApiResult<List<CatalogLookupItem>>> LookupAsync(string route, string? search, CancellationToken cancellationToken = default) =>
        Task.FromResult(ApiResult.Success(new List<CatalogLookupItem>()));

    public override Task<ApiResult<T>> CreateAsync<TWrite, T>(string route, TWrite body, CancellationToken cancellationToken = default)
    {
        Creates.Add((MachineWrite)(object)body!);
        return Task.FromResult(ApiResult.Failure<T>(new ProblemInfo(500, null, null, null, null)));
    }

    public override Task<ApiResult<T>> UpdateAsync<TWrite, T>(string route, long id, TWrite body, string version, CancellationToken cancellationToken = default)
    {
        if (UpdateProblem is { } problem)
        {
            return Task.FromResult(ApiResult.Failure<T>(problem));
        }

        var write = (MachineWrite)(object)body!;
        Updates.Add((id, write, version));
        object saved = new MachineDto(id, write.Code, "724 Vario (2024)", write.FleetLabel, write.ModelId, write.CustomerId, write.OperatingConditionId,
            write.HomeWarehouseId, write.ManufactureYear, write.CommissionedOn, write.Status, 1492, false, "42");
        return Task.FromResult(ApiResult.Success((T)saved));
    }

    public override Task<ApiResult<JsonElement>> ActionAsync(string route, long id, string action, string version, CancellationToken cancellationToken = default)
    {
        Actions.Add((id, action, version));
        return Task.FromResult(ActionProblem is { } problem ? ApiResult.Failure<JsonElement>(problem) : ApiResult.Success(default(JsonElement)));
    }
}
