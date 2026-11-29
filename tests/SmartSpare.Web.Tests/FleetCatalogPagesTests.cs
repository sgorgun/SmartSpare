using Bunit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using SmartSpare.ApiContracts;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Fleet;
using SmartSpare.ApiContracts.Inventory;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.Web.Client.Features.Fleet;
using SmartSpare.Web.Client.Features.MasterData;
using SmartSpare.Web.Client.Http;

namespace SmartSpare.Web.Tests;

/// <summary>
/// The customer and machine model screens (STAGE_7_PLAN 12.6, PR 7l3a): masked names exactly as the API returns them with
/// the reason, no writing without the personal-data permission, anonymising for private farmers only, and the machine
/// model editor with its brand and machine type.
/// </summary>
public sealed class FleetCatalogPagesTests : ClientTestContext
{
    private const string MaskedNote = "Name hidden: private customer's personal data. Viewing it requires the 'View customer personal data' permission.";

    private readonly FakeFleetCatalog _catalog = new();
    private readonly FakeFleetLookups _fleet = new();

    public FleetCatalogPagesTests()
    {
        _fleet.Catalog = _catalog;
        Services.AddScoped<CatalogClient>(_ => _catalog);
        Services.AddScoped<FleetClient>(_ => _fleet);
        Services.AddLogging();
        Services.AddPermissionAuthorization();
        Services.AddTransient<IAuthorizationService, DefaultAuthorizationService>();
        UseWebAssemblyRenderer();
        Render<MudPopoverProvider>();
    }

    [Fact]
    public void Without_the_personal_data_permission_names_show_masked_with_the_reason_and_nothing_can_be_written()
    {
        _catalog.Customers = [FakeFleetCatalog.Company, FakeFleetCatalog.Farmer with { Name = "CUST-000142 · J. P.", NameMasked = true }];

        var page = Render<CustomersPage>(p => p.AddCascadingValue(State(User("keeper", AppRoles.WarehouseKeeper))));

        page.WaitForAssertion(() => page.FindAll("[data-testid=customer-name]").Count.ShouldBe(2));
        page.FindAll("[data-testid=customer-name]").Select(n => n.TextContent).ShouldBe(["Agro Baltic UAB", "CUST-000142 · J. P."]);
        page.Find("[data-testid=customers-masked-note]").TextContent.ShouldContain(MaskedNote);
        page.Find("[data-testid=customer-name-masked]").GetAttribute("aria-label").ShouldBe(MaskedNote);
        page.Find("[data-testid=catalog-grid]").TextContent.ShouldContain("CUST-000142");
        page.Find("[data-testid=catalog-grid]").TextContent.ShouldContain("KLP");
        page.FindAll("[data-testid=catalog-new]").ShouldBeEmpty();
        page.FindAll("[data-testid=catalog-edit]").ShouldBeEmpty();
        page.FindAll("[data-testid=customer-anonymise]").ShouldBeEmpty();
    }

    [Fact]
    public void An_engineer_sees_real_names_and_edits_a_customer_but_cannot_anonymise()
    {
        var page = Render<CustomersPage>(p => p.AddCascadingValue(State(User("engineer", AppRoles.ServiceEngineer))));

        page.WaitForAssertion(() => page.FindAll("[data-testid=catalog-edit]").Count.ShouldBe(2));
        page.FindAll("[data-testid=customers-masked-note]").ShouldBeEmpty();
        page.FindAll("[data-testid=customer-anonymise]").ShouldBeEmpty();

        page.FindAll("[data-testid=catalog-edit]")[1].Click();

        page.WaitForAssertion(() => page.Find("[data-testid=catalog-editor]"));   // the click's render may finish after Click() returns
        page.Find("input[data-testid=customer-code], [data-testid=customer-code] input").HasAttribute("disabled").ShouldBeTrue("the code never changes");
        page.Find("input[data-testid=customer-name-input], [data-testid=customer-name-input] input").Change("Jonas Petraitis Jr.");
        page.Find("[data-testid=catalog-save]").Click();

        page.WaitForAssertion(() => _catalog.Updates.ShouldHaveSingleItem().ShouldBe(
            (FakeFleetCatalog.Farmer.Id, new CustomerWrite("CUST-000142", "Jonas Petraitis Jr.", CustomerKinds.Individual, 1, 42.5m), "7")));
    }

    [Fact]
    public void An_administrator_anonymises_a_private_farmer_after_confirming_and_never_a_company()
    {
        var page = Render<CustomersPage>(p => p.AddCascadingValue(State(User("admin", AppRoles.Administrator))));

        page.WaitForAssertion(() => page.FindAll("[data-testid=customer-anonymise]").ShouldHaveSingleItem());
        page.Find("[data-testid=customer-anonymise]").Click();
        page.WaitForAssertion(() => page.Find("[data-testid=customer-anonymise-confirm]").TextContent.ShouldContain("CUST-000142"));
        _fleet.Anonymised.ShouldBeEmpty("nothing is erased before the confirmation");

        page.Find("[data-testid=customer-anonymise-yes]").Click();

        page.WaitForAssertion(() => _fleet.Anonymised.ShouldBe([FakeFleetCatalog.Farmer.Id]));
        page.WaitForAssertion(() => page.Find("[data-testid=customer-anonymised]").TextContent.ShouldContain("Anonymised"));
        page.FindAll("[data-testid=customer-anonymise]").ShouldBeEmpty();
        page.FindAll("[data-testid=catalog-edit]").Count.ShouldBe(1, "an anonymised customer cannot be changed");
    }

    [Fact]
    public void A_stale_customer_version_reloads_the_form_with_a_notice()
    {
        _catalog.UpdateProblem = new ProblemInfo(409, "Database.ConcurrencyConflict", "Conflict", null, null);
        var page = Render<CustomersPage>(p => p.AddCascadingValue(State(User("engineer", AppRoles.ServiceEngineer))));
        page.WaitForAssertion(() => page.FindAll("[data-testid=catalog-edit]").Count.ShouldBe(2));

        page.FindAll("[data-testid=catalog-edit]")[0].Click();

        page.WaitForAssertion(() => page.Find("[data-testid=catalog-editor]"));   // the click's render may finish after Click() returns
        page.Find("[data-testid=catalog-save]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=catalog-editor-notice]").ShouldNotBeNull());
        page.FindAll("[data-testid=catalog-editor-error]").ShouldBeEmpty();
    }

    [Fact]
    public void Machine_models_show_brand_and_type_by_name_and_an_engineer_changes_the_type()
    {
        var page = Render<MachineModelsPage>(p => p.AddCascadingValue(State(User("engineer", AppRoles.ServiceEngineer))));

        page.WaitForAssertion(() => page.Find("[data-testid=catalog-grid]").TextContent.ShouldContain("Combine harvester"));
        page.Find("[data-testid=catalog-grid]").TextContent.ShouldContain("CLAAS");
        _fleet.TypeCalls.ShouldBe(1);

        page.Find("[data-testid=catalog-edit]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=catalog-editor]"));   // the click's render may finish after Click() returns
        page.Find("input[data-testid=machine-model-code], [data-testid=machine-model-code] input").HasAttribute("disabled").ShouldBeTrue();
        page.Find("input[data-testid=machine-model-name], [data-testid=machine-model-name] input").Change("Lexion 8900 TT");
        page.Find("[data-testid=catalog-save]").Click();

        page.WaitForAssertion(() => _catalog.ModelUpdates.ShouldHaveSingleItem().ShouldBe((4L, new MachineModelWrite("CL-LEX-8900", "Lexion 8900 TT", 1, 2), "9")));
    }

    [Fact]
    public void A_duplicate_model_name_is_explained()
    {
        _catalog.UpdateProblem = new ProblemInfo(409, "Database.UniqueViolation", "Conflict", null, null);
        var page = Render<MachineModelsPage>(p => p.AddCascadingValue(State(User("engineer", AppRoles.ServiceEngineer))));
        page.WaitForAssertion(() => page.FindAll("[data-testid=catalog-edit]").ShouldHaveSingleItem());

        page.Find("[data-testid=catalog-edit]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=catalog-editor]"));   // the click's render may finish after Click() returns
        page.Find("[data-testid=catalog-save]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=catalog-editor-error]").TextContent.ShouldBe("This brand already has a model with that name."));
    }

    [Fact]
    public void A_keeper_reads_machine_models_without_editing()
    {
        var page = Render<MachineModelsPage>(p => p.AddCascadingValue(State(User("keeper", AppRoles.WarehouseKeeper))));

        page.WaitForAssertion(() => page.Find("[data-testid=catalog-grid]").TextContent.ShouldContain("Lexion 8900"));
        page.FindAll("[data-testid=catalog-new]").ShouldBeEmpty();
        page.FindAll("[data-testid=catalog-edit]").ShouldBeEmpty();
    }
}

/// <summary>A <see cref="CatalogClient"/> with customers, machine models, hubs and brands.</summary>
public sealed class FakeFleetCatalog() : CatalogClient(new HttpClient())
{
    public static readonly CustomerDto Company = new(141, "CUST-000141", "Agro Baltic UAB", false, CustomerKinds.Company, 1, 1200m, null, false, "6");

    public static readonly CustomerDto Farmer = new(142, "CUST-000142", "Jonas Petraitis", false, CustomerKinds.Individual, 1, 42.5m, null, false, "7");

    public IReadOnlyList<CustomerDto> Customers { get; set; } = [Company, Farmer];

    public ProblemInfo? UpdateProblem { get; set; }

    public List<(long Id, CustomerWrite Body, string Version)> Updates { get; } = [];

    public List<(long Id, MachineModelWrite Body, string Version)> ModelUpdates { get; } = [];

    public override Task<ApiResult<PagedResponse<T>>> ListAsync<T>(
        string route, string? search, bool archived, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        object items = route switch
        {
            "api/v1/fleet/customers" => Page(archived ? [] : Customers),
            "api/v1/fleet/machine-models" => Page<MachineModelDto>(archived ? [] : [new(4, "CL-LEX-8900", "Lexion 8900", 1, 2, false, "9")]),
            "api/v1/inventory/warehouses" => Page<WarehouseDto>(archived ? [] : [new(1, "KLP", "Klaipėda hub", "Klaipėda", null, false, null, null, false, "1")]),
            "api/v1/inventory/brands" => Page<BrandDto>(archived ? [] : [new(1, "CLAAS", "CLAAS", "DE", false, "1")]),
            _ => throw new InvalidOperationException(route),
        };
        return Task.FromResult(ApiResult.Success((PagedResponse<T>)items));
    }

    public override Task<ApiResult<T>> GetAsync<T>(string route, long id, CancellationToken cancellationToken = default)
    {
        UpdateProblem = null;
        object item = route == "api/v1/fleet/customers" ? Customers.Single(c => c.Id == id) with { Version = "8" } : throw new InvalidOperationException(route);
        return Task.FromResult(ApiResult.Success((T)item));
    }

    public override Task<ApiResult<List<CatalogLookupItem>>> LookupAsync(string route, string? search, CancellationToken cancellationToken = default) =>
        Task.FromResult(ApiResult.Success(new List<CatalogLookupItem>()));

    public override Task<ApiResult<T>> UpdateAsync<TWrite, T>(string route, long id, TWrite body, string version, CancellationToken cancellationToken = default)
    {
        if (UpdateProblem is { } problem)
        {
            return Task.FromResult(ApiResult.Failure<T>(problem));
        }

        object result;
        switch (body)
        {
            case CustomerWrite customer:
                Updates.Add((id, customer, version));
                result = Customers.Single(c => c.Id == id) with { Name = customer.Name };
                break;
            case MachineModelWrite model:
                ModelUpdates.Add((id, model, version));
                result = new MachineModelDto((int)id, model.Code, model.Name, model.BrandId, model.MachineTypeId, false, "10");
                break;
            default:
                throw new InvalidOperationException(route);
        }

        return Task.FromResult(ApiResult.Success((T)result));
    }

    private static PagedResponse<TItem> Page<TItem>(IReadOnlyList<TItem> items) => new([.. items], 1, CatalogLimits.MaxPageSize, items.Count);
}

/// <summary>A <see cref="FleetClient"/> with the reference lookups and anonymisation.</summary>
public sealed class FakeFleetLookups() : FleetClient(new HttpClient())
{
    public int TypeCalls { get; private set; }

    public List<long> Anonymised { get; } = [];

    public FakeFleetCatalog? Catalog { get; set; }

    public override Task<ApiResult<List<MachineTypeDto>>> ListMachineTypesAsync(CancellationToken cancellationToken = default)
    {
        TypeCalls++;
        return Task.FromResult(ApiResult.Success(new List<MachineTypeDto> { new(1, "TRACTOR", "Tractor"), new(2, "COMBINE", "Combine harvester") }));
    }

    public override Task<ApiResult<CustomerDto>> AnonymiseCustomerAsync(long id, CancellationToken cancellationToken = default)
    {
        Anonymised.Add(id);
        var anonymised = FakeFleetCatalog.Farmer with { Name = "Anonymised Customer", AnonymisedAt = DateTimeOffset.UnixEpoch };
        if (Catalog is not null)
        {
            Catalog.Customers = [.. Catalog.Customers.Select(c => c.Id == id ? anonymised : c)];
        }

        return Task.FromResult(ApiResult.Success(anonymised));
    }
}
