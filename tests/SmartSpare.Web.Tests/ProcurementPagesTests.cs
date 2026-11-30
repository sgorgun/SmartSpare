using Bunit;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using MudBlazor;
using SmartSpare.ApiContracts;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Inventory;
using SmartSpare.ApiContracts.Procurement;
using SmartSpare.Web.Client.Features.Identity;
using SmartSpare.Web.Client.Features.Inventory;
using SmartSpare.Web.Client.Features.MasterData;
using SmartSpare.Web.Client.Features.Procurement;
using SmartSpare.Web.Client.Http;

namespace SmartSpare.Web.Tests;

/// <summary>
/// The supplier screens (PR 7k3d): the supplier list on the catalogue components, contact persons with anonymisation,
/// part suppliers with the primary supplier, the append-only price history with its correction hint (ADR 0030 amendment
/// 2) and the default lead time; masked contacts offer no form without the personal-data permission (PR 7r1).
/// </summary>
public sealed class ProcurementPagesTests : ClientTestContext
{
    private readonly FakeSupplierCatalog _catalog = new();
    private readonly FakeProcurementClient _procurement = new();
    private readonly FakeSupplierResponsiblesClient _responsibles = new();

    public ProcurementPagesTests()
    {
        Services.AddScoped<CatalogClient>(_ => _catalog);
        Services.AddScoped<ProcurementClient>(_ => _procurement);
        Services.AddScoped<InventoryClient>(_ => _responsibles);
        Services.AddScoped<IdentityClient>(_ => new FakeOrganisationClient());
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero)));
        Services.AddLogging();
        Services.AddPermissionAuthorization();
        Services.AddTransient<IAuthorizationService, DefaultAuthorizationService>();
        UseWebAssemblyRenderer();
        Render<MudPopoverProvider>();
    }

    [Fact]
    public void Every_role_reads_suppliers_but_only_the_administrator_gets_the_new_button()
    {
        var keeper = Render<SuppliersPage>(p => p.AddCascadingValue(State(User("keeper", AppRoles.WarehouseKeeper))));
        keeper.WaitForAssertion(() => keeper.Find("[data-testid=catalog-grid]").TextContent.ShouldContain("CLAAS-PL"));
        keeper.FindAll("[data-testid=catalog-new]").ShouldBeEmpty();
        _catalog.Routes.ShouldAllBe(r => r == "api/v1/procurement/suppliers");

        var admin = Render<SuppliersPage>(p => p.AddCascadingValue(State(User("admin", AppRoles.Administrator))));
        admin.WaitForAssertion(() => admin.FindAll("[data-testid=catalog-new]").ShouldHaveSingleItem());
    }

    [Fact]
    public void A_new_supplier_is_checked_with_the_shared_validator_before_it_is_sent()
    {
        var page = Render<SuppliersPage>(p => p.AddCascadingValue(State(User("admin", AppRoles.Administrator))));
        page.WaitForAssertion(() => page.FindAll("[data-testid=catalog-new]").ShouldHaveSingleItem());

        page.Find("[data-testid=catalog-new]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=catalog-editor]"));   // the click's render may finish after Click() returns
        page.Find("input[data-testid=supplier-code], [data-testid=supplier-code] input").Change("NEW-SUP");
        page.Find("input[data-testid=supplier-name], [data-testid=supplier-name] input").Change("New supplier");
        page.Find("[data-testid=catalog-save]").Click();
        page.WaitForAssertion(() => page.Find("[data-testid=catalog-editor-error]").TextContent.ShouldContain("two-letter country code"));
        _catalog.Creates.ShouldBeEmpty();

        page.Find("input[data-testid=supplier-country], [data-testid=supplier-country] input").Change("PL");
        page.Find("[data-testid=catalog-save]").Click();
        page.WaitForAssertion(() => _catalog.Creates.ShouldHaveSingleItem().CurrencyCode.ShouldBe("EUR"));
        page.WaitForAssertion(() => page.Find("[data-testid=contacts-panel]").ShouldNotBeNull("a new supplier stays open for its contacts and parts"));
        page.WaitForAssertion(() => _responsibles.Loaded.ShouldContain(("procurement", "suppliers", 9L), "the responsibles come from the Procurement API"));
    }

    [Fact]
    public void Anonymising_a_contact_asks_first_and_an_anonymised_contact_offers_no_editing()
    {
        var panel = Render<SupplierContactsPanel>(p => p.Add(x => x.SupplierId, 1).Add(x => x.MayEdit, true).Add(x => x.MayViewPersonalData, true));
        panel.WaitForAssertion(() => panel.FindAll("[data-testid=contact-row]").Count.ShouldBe(2));
        panel.FindAll("[data-testid=contact-edit]").ShouldHaveSingleItem("the anonymised contact has no edit");
        panel.FindAll("[data-testid=contact-anonymised]").ShouldHaveSingleItem();

        panel.Find("[data-testid=contact-anonymise]").Click();
        panel.WaitForElement("[data-testid=contact-confirm]").TextContent.ShouldContain("Anna Muster");
        _procurement.Anonymised.ShouldBeEmpty();
        panel.Find("[data-testid=contact-confirm-yes]").Click();
        panel.WaitForAssertion(() => _procurement.Anonymised.ShouldBe([11L]));
    }

    [Fact]
    public void Masked_contacts_offer_no_form_and_say_why()
    {
        _procurement.MaskContacts = true;

        var panel = Render<SupplierContactsPanel>(p => p.Add(x => x.SupplierId, 1).Add(x => x.MayEdit, true).Add(x => x.MayViewPersonalData, false));

        panel.WaitForAssertion(() => panel.Find("[data-testid=contacts-masked]").TextContent.ShouldContain("'View supplier contact personal data'"));
        panel.Find("[data-testid=contact-row]").TextContent.ShouldContain("A. M.");
        panel.Find("[data-testid=contact-row]").TextContent.ShouldNotContain("anna@");
        panel.FindAll("[data-testid=contact-edit]").ShouldBeEmpty("changing a contact needs the personal-data permission (STAGE_7_PLAN 14.7)");
        panel.FindAll("[data-testid=contact-new]").ShouldBeEmpty("adding one too");
    }

    [Fact]
    public void A_contact_is_checked_with_the_shared_validator()
    {
        var panel = Render<SupplierContactsPanel>(p => p.Add(x => x.SupplierId, 1).Add(x => x.MayEdit, true).Add(x => x.MayViewPersonalData, true));
        panel.WaitForAssertion(() => panel.FindAll("[data-testid=contact-row]").Count.ShouldBe(2));

        panel.Find("[data-testid=contact-new]").Click();
        panel.WaitForElement("input[data-testid=contact-name], [data-testid=contact-name] input").Change("Jonas");
        panel.Find("input[data-testid=contact-email], [data-testid=contact-email] input").Change("not-an-address");
        panel.Find("[data-testid=contact-save]").Click();
        panel.WaitForAssertion(() => panel.Find("[data-testid=contacts-error]").TextContent.ShouldContain("e-mail address"));
        _procurement.AddedContacts.ShouldBeEmpty();
    }

    [Fact]
    public void The_primary_supplier_is_marked_and_only_another_part_supplier_can_be_made_primary()
    {
        var panel = Render<SupplierPartsPanel>(p => p.Add(x => x.SupplierId, 1).Add(x => x.MayEdit, true));
        panel.WaitForAssertion(() => panel.FindAll("[data-testid=supplier-part-row]").Count.ShouldBe(2));

        panel.FindAll("[data-testid=supplier-part-primary]").ShouldHaveSingleItem();
        panel.FindAll("[data-testid=supplier-part-make-primary]").ShouldHaveSingleItem().Click();
        panel.WaitForAssertion(() => _procurement.Actions.ShouldBe([(22L, "primary", "5")]));
    }

    [Fact]
    public void Without_supplier_maintenance_part_suppliers_and_prices_are_read_only()
    {
        var panel = Render<SupplierPartsPanel>(p => p.Add(x => x.SupplierId, 1).Add(x => x.MayEdit, false));
        panel.WaitForAssertion(() => panel.FindAll("[data-testid=supplier-part-row]").Count.ShouldBe(2));

        panel.FindAll("[data-testid=supplier-part-edit]").ShouldBeEmpty();
        panel.FindAll("[data-testid=supplier-part-new]").ShouldBeEmpty();
        panel.FindAll("[data-testid=supplier-part-prices]")[0].Click();
        panel.WaitForAssertion(() => panel.FindAll("[data-testid=price-row]").Count.ShouldBe(3));
        panel.FindAll("[data-testid=price-withdraw]").ShouldBeEmpty();
        panel.FindAll("[data-testid=price-add]").ShouldBeEmpty();
    }

    [Fact]
    public void The_price_history_explains_how_to_correct_a_price_and_only_a_future_price_can_be_withdrawn()
    {
        var panel = Render<SupplierPricesPanel>(p => p.Add(x => x.SupplierPartId, 11L).Add(x => x.Currency, "EUR").Add(x => x.MayEdit, true));
        panel.WaitForAssertion(() => panel.FindAll("[data-testid=price-row]").Count.ShouldBe(3));

        panel.Find("[data-testid=prices-hint]").TextContent.ShouldContain("add a new price from today");
        panel.FindAll("[data-testid=price-state]").Select(s => s.TextContent.Trim()).ShouldBe(["Future", "Current", "Past"]);
        panel.FindAll("[data-testid=price-withdraw]").ShouldHaveSingleItem().Click();
        panel.WaitForAssertion(() => _procurement.Withdrawn.ShouldBe([(11L, 3L)]));
    }

    [Fact]
    public void A_new_price_starts_today_by_default_and_a_zero_price_is_refused_before_it_is_sent()
    {
        var panel = Render<SupplierPricesPanel>(p => p.Add(x => x.SupplierPartId, 11L).Add(x => x.Currency, "PLN").Add(x => x.MayEdit, true));
        panel.WaitForAssertion(() => panel.FindAll("[data-testid=price-row]").Count.ShouldBe(3));

        panel.Find("[data-testid=price-add]").Click();
        panel.WaitForAssertion(() => panel.Find("[data-testid=prices-error]").TextContent.ShouldNotBeEmpty());
        _procurement.AddedPrices.ShouldBeEmpty();

        panel.Find("input[data-testid=price-amount], [data-testid=price-amount] input").Change("18.40");
        panel.Find("[data-testid=price-add]").Click();
        panel.WaitForAssertion(() => _procurement.AddedPrices.ShouldHaveSingleItem().ShouldBe(new SupplierPriceCreate(new DateOnly(2026, 12, 1), 18.40m, "PLN")));
    }

    [Fact]
    public void The_default_lead_time_is_read_by_everyone_and_saved_by_a_maintainer()
    {
        var reader = Render<LeadTimePolicyCard>(p => p.Add(x => x.MayEdit, false));
        reader.WaitForAssertion(() => reader.Find("[data-testid=lead-time-value]").TextContent.ShouldContain("30"));

        var editor = Render<LeadTimePolicyCard>(p => p.Add(x => x.MayEdit, true));
        editor.WaitForAssertion(() => editor.Find("[data-testid=lead-time-save]").ShouldNotBeNull());
        editor.Find("input[data-testid=lead-time-days], [data-testid=lead-time-days] input").Change("45");
        editor.Find("[data-testid=lead-time-save]").Click();
        editor.WaitForAssertion(() => _procurement.PolicyChanges.ShouldBe([((short)45, "7")]));
    }
}

/// <summary>A <see cref="CatalogClient"/> with two suppliers.</summary>
public sealed class FakeSupplierCatalog() : CatalogClient(new HttpClient())
{
    public static readonly IReadOnlyList<SupplierDto> All =
    [
        new(1, "CLAAS-PL", "CLAAS Parts Logistics", "DE", "orders@claas-parts.example", 28, "EUR", false, "1"),
        new(2, "BALTIC-AP", "Baltic Agro Parts", "LT", null, 7, "EUR", false, "1"),
    ];

    public List<string> Routes { get; } = [];

    public List<SupplierWrite> Creates { get; } = [];

    public override Task<ApiResult<PagedResponse<T>>> ListAsync<T>(
        string route, string? search, bool archived, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        Routes.Add(route);
        object items = new PagedResponse<SupplierDto>(All, page, pageSize, All.Count);
        return Task.FromResult(ApiResult.Success((PagedResponse<T>)items));
    }

    public override Task<ApiResult<T>> CreateAsync<TWrite, T>(string route, TWrite body, CancellationToken cancellationToken = default)
    {
        var write = (SupplierWrite)(object)body!;
        Creates.Add(write);
        return Task.FromResult(ApiResult.Success((T)(object)new SupplierDto(9, write.Code, write.Name, write.CountryCode, write.OrderEmail,
            write.DefaultLeadTimeDays, write.CurrencyCode, false, "1")));
    }
}

/// <summary>A <see cref="ProcurementClient"/> with two contacts, two part suppliers and three prices.</summary>
public sealed class FakeProcurementClient() : ProcurementClient(new HttpClient())
{
    public List<long> Anonymised { get; } = [];

    public List<SupplierContactWrite> AddedContacts { get; } = [];

    public List<(long Id, string Action, string Version)> Actions { get; } = [];

    public List<(long SupplierPartId, long PriceId)> Withdrawn { get; } = [];

    public List<SupplierPriceCreate> AddedPrices { get; } = [];

    public List<(short Days, string Version)> PolicyChanges { get; } = [];

    /// <summary>Answer the contacts as the server masks them without Procurement.Supplier.ViewPersonalData (STAGE_7_PLAN 14.7).</summary>
    public bool MaskContacts { get; set; }

    public override Task<ApiResult<List<SupplierContactDto>>> ListContactsAsync(int supplierId, CancellationToken cancellationToken = default) =>
        Task.FromResult(ApiResult.Success(MaskContacts
            ? new List<SupplierContactDto> { new(11, supplierId, "A. M.", null, null, null, null, null, "3", Masked: true) }
            : new List<SupplierContactDto>
            {
                new(11, supplierId, "Anna Muster", "Buyer", "anna@claas-parts.example", null, null, null, "3"),
                new(12, supplierId, "Anonymised Contact", null, null, null, null, DateTimeOffset.UnixEpoch, "4"),
            }));

    public override Task<ApiResult<SupplierContactDto>> AddContactAsync(int supplierId, SupplierContactWrite request, CancellationToken cancellationToken = default)
    {
        AddedContacts.Add(request);
        return Task.FromResult(ApiResult.Success(new SupplierContactDto(13, supplierId, request.FullName, null, request.Email, null, null, null, "1")));
    }

    public override Task<ApiResult<SupplierContactDto>> AnonymiseContactAsync(int supplierId, long contactId, CancellationToken cancellationToken = default)
    {
        Anonymised.Add(contactId);
        return Task.FromResult(ApiResult.Success(new SupplierContactDto(contactId, supplierId, "Anonymised Contact", null, null, null, null, DateTimeOffset.UnixEpoch, "5")));
    }

    public override Task<ApiResult<List<SupplierPartDto>>> ListSupplierPartsAsync(int supplierId, bool archived, CancellationToken cancellationToken = default) =>
        Task.FromResult(ApiResult.Success(new List<SupplierPartDto>
        {
            new(11, supplierId, "CLAAS-PL", "CLAAS Parts Logistics", 1201, "CLAAS", "0011-2233", "Oil filter", "CPL-1", 10, 5, 28, true, false, 18.40m, "EUR", "4"),
            new(22, supplierId, "CLAAS-PL", "CLAAS Parts Logistics", 1202, "CLAAS", "0022-3344", "V-belt", null, 2, 1, 21, false, false, null, null, "5"),
        }));

    public override Task<ApiResult<SupplierPartDto>> SupplierPartActionAsync(long id, string action, string version, CancellationToken cancellationToken = default)
    {
        Actions.Add((id, action, version));
        return Task.FromResult(ApiResult.Success(new SupplierPartDto(id, 1, "CLAAS-PL", "CLAAS Parts Logistics", 1202, "CLAAS", "0022-3344", "V-belt", null, 2, 1, 21, true, false,
            null, null, "6")));
    }

    public override Task<ApiResult<List<SupplierPriceDto>>> ListPricesAsync(long supplierPartId, CancellationToken cancellationToken = default) =>
        Task.FromResult(ApiResult.Success(new List<SupplierPriceDto>
        {
            new(3, new DateOnly(2027, 1, 1), 19.10m, "EUR", PriceStates.Future),
            new(2, new DateOnly(2026, 11, 1), 18.40m, "EUR", PriceStates.Current),
            new(1, new DateOnly(2026, 6, 1), 17.90m, "EUR", PriceStates.Past),
        }));

    public override Task<ApiResult<SupplierPriceDto>> AddPriceAsync(long supplierPartId, SupplierPriceCreate request, CancellationToken cancellationToken = default)
    {
        AddedPrices.Add(request);
        return Task.FromResult(ApiResult.Success(new SupplierPriceDto(4, request.ValidFrom, request.UnitPrice, request.CurrencyCode ?? "EUR", PriceStates.Current)));
    }

    public override Task<ApiResult<NoContent>> WithdrawPriceAsync(long supplierPartId, long priceId, CancellationToken cancellationToken = default)
    {
        Withdrawn.Add((supplierPartId, priceId));
        return Task.FromResult(ApiResult.Success(default(NoContent)));
    }

    public override Task<ApiResult<LeadTimePolicyDto>> GetLeadTimePolicyAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(ApiResult.Success(new LeadTimePolicyDto(30, "7")));

    public override Task<ApiResult<LeadTimePolicyDto>> ChangeLeadTimePolicyAsync(LeadTimePolicyWrite request, string version, CancellationToken cancellationToken = default)
    {
        PolicyChanges.Add((request.DefaultLeadTimeDays, version));
        return Task.FromResult(ApiResult.Success(new LeadTimePolicyDto(request.DefaultLeadTimeDays, "8")));
    }
}

/// <summary>An <see cref="InventoryClient"/> for the shared responsibles panel on a supplier: the supplier roles, no responsibles yet.</summary>
public sealed class FakeSupplierResponsiblesClient() : InventoryClient(new HttpClient())
{
    public List<(string Module, string Segment, long Id)> Loaded { get; } = [];

    public override Task<ApiResult<IReadOnlyList<AssignmentRoleDto>>> ListAssignmentRolesAsync(string kind, CancellationToken cancellationToken = default) =>
        Task.FromResult(ApiResult.Success<IReadOnlyList<AssignmentRoleDto>>([new AssignmentRoleDto("supplier", "BUYER", "Buyer", false)]));

    public override Task<ApiResult<IReadOnlyList<ResponsibleDto>>> GetResponsiblesAsync(string module, string segment, long id, CancellationToken cancellationToken = default)
    {
        Loaded.Add((module, segment, id));
        return Task.FromResult(ApiResult.Success<IReadOnlyList<ResponsibleDto>>([]));
    }
}
