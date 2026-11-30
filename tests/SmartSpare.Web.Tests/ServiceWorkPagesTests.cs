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
/// The service work screens (STAGE_7_PLAN 3.5 and 4.3, PR 7m3b): the catalogue with norm hours, the machines a work applies
/// to and its kit, the "norm hours need review" mark of a converted work cleared by saving it, and the works with their
/// norm hours on a service order.
/// </summary>
public sealed class ServiceWorkPagesTests : ClientTestContext
{
    private readonly FakeServiceWorkCatalog _catalog = new();

    public ServiceWorkPagesTests()
    {
        Services.AddScoped<CatalogClient>(_ => _catalog);
        Services.AddLogging();
        Services.AddPermissionAuthorization();
        Services.AddTransient<IAuthorizationService, DefaultAuthorizationService>();
        UseWebAssemblyRenderer();
        Render<MudPopoverProvider>();
    }

    [Fact]
    public void The_list_shows_norm_hours_the_review_mark_what_a_work_applies_to_and_its_kit()
    {
        var page = Render<ServiceWorksPage>(p => p.AddCascadingValue(State(User("keeper", AppRoles.WarehouseKeeper))));

        page.WaitForAssertion(() => page.FindAll("[data-testid=work-norm-hours]").Select(h => h.TextContent).ShouldBe(["2.5 h", "1 h", "1.5 h"]));
        page.FindAll("[data-testid=work-review]").ShouldHaveSingleItem("only the converted plan of an unknown kind");
        var grid = page.Find("[data-testid=catalog-grid]").TextContent;
        grid.ShouldContain("CL-LEX-8700 · Lexion 8700");
        grid.ShouldContain("CLAAS");
        grid.ShouldContain("Any machine");
        grid.ShouldContain("2 part(s)");
        page.FindAll("[data-testid=catalog-new]").ShouldBeEmpty("a keeper reads only");
    }

    [Fact]
    public void Saving_a_work_marked_for_review_confirms_it_with_the_version_read_and_the_kit_by_name()
    {
        var page = Render<ServiceWorksPage>(p => p.AddCascadingValue(State(User("engineer", AppRoles.ServiceEngineer))));
        page.WaitForAssertion(() => page.FindAll("[data-testid=catalog-edit]").Count.ShouldBe(3));

        page.FindAll("[data-testid=catalog-edit]")[1].Click();
        page.WaitForElement("[data-testid=work-review-note]").TextContent.ShouldContain("Norm hours need review");
        page.WaitForAssertion(() => page.Find("input[data-testid=work-kit-part], [data-testid=work-kit-part] input").GetAttribute("value")
            .ShouldBe("CLAAS 0011534571 — Engine oil filter LEXION"));
        page.Find("[data-testid=catalog-save]").Click();

        page.WaitForAssertion(() => _catalog.Updates.ShouldHaveSingleItem());
        var (id, body, version) = _catalog.Updates[0];
        (id, body.Code, body.Name, body.NormHours, body.ModelId, body.BrandId, version).ShouldBe((77L, "PLAN-77", "Annual inspection", 1m, (int?)null, (short?)null, "5"));
        body.Kit.ShouldBe([new ServiceWorkPartDto(1203, 1)], "the same values confirm the norm hours");
    }

    [Fact]
    public void A_kit_line_without_a_part_is_refused_before_anything_is_sent()
    {
        var page = Render<ServiceWorksPage>(p => p.AddCascadingValue(State(User("engineer", AppRoles.ServiceEngineer))));
        page.WaitForAssertion(() => page.Find("[data-testid=catalog-new]"));

        page.Find("[data-testid=catalog-new]").Click();
        page.WaitForElement("input[data-testid=work-code], [data-testid=work-code] input").Change("NEW-WORK");
        page.Find("input[data-testid=work-name], [data-testid=work-name] input").Change("New work");
        page.Find("[data-testid=work-kit-add]").Click();
        page.WaitForElement("[data-testid=catalog-save]").Click();

        page.WaitForAssertion(() => page.Find("[data-testid=catalog-editor-error]").TextContent.ShouldContain("Choose a part for every kit line"));
        _catalog.Creates.ShouldBe(0);
    }
}

/// <summary>A <see cref="CatalogClient"/> with three works, models, brands and the parts of their kits.</summary>
public sealed class FakeServiceWorkCatalog() : CatalogClient(new HttpClient())
{
    public List<(long Id, ServiceWorkWrite Body, string Version)> Updates { get; } = [];

    public int Creates { get; private set; }

    public override Task<ApiResult<PagedResponse<T>>> ListAsync<T>(
        string route, string? search, bool archived, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        object items = route switch
        {
            "api/v1/fleet/service-works" => Page<ServiceWorkDto>(archived ? [] :
            [
                new(12, "PLAN-12", "Engine service", 2.5m, 4, null, [new(1203, 1), new(1210, 30)], false, "3"),
                new(77, "PLAN-77", "Annual inspection", 1, null, null, [new(1203, 1)], false, "5", NormHoursReview: true),
                new(80, "CL-ENG-OIL", "Engine oil change (CLAAS)", 1.5m, null, 1, [], false, "1"),
            ]),
            "api/v1/fleet/machine-models" => Page<MachineModelDto>(archived ? [] : [new(4, "CL-LEX-8700", "Lexion 8700", 1, 2, false, "1")]),
            "api/v1/inventory/brands" => Page<BrandDto>(archived ? [] : [new(1, "CLAAS", "CLAAS", "DE", false, "1")]),
            _ => throw new InvalidOperationException(route),
        };
        return Task.FromResult(ApiResult.Success((PagedResponse<T>)items));
    }

    public override Task<ApiResult<T>> GetAsync<T>(string route, long id, CancellationToken cancellationToken = default)
    {
        object item = route == "api/v1/inventory/parts"
            ? new PartDto(id, "CLAAS", "0011534571", "Engine oil filter LEXION", "Oil filter", "PCS", 42.10m, 1, 1, "OIL_FILTER", 1, null, false, null, null, false, "1")
            : throw new InvalidOperationException(route);
        return Task.FromResult(ApiResult.Success((T)item));
    }

    public override Task<ApiResult<List<CatalogLookupItem>>> LookupAsync(string route, string? search, CancellationToken cancellationToken = default) =>
        Task.FromResult(ApiResult.Success(new List<CatalogLookupItem>()));

    public override Task<ApiResult<T>> CreateAsync<TWrite, T>(string route, TWrite body, CancellationToken cancellationToken = default)
    {
        Creates++;
        return Task.FromResult(ApiResult.Failure<T>(new ProblemInfo(500, null, null, null, null)));
    }

    public override Task<ApiResult<T>> UpdateAsync<TWrite, T>(string route, long id, TWrite body, string version, CancellationToken cancellationToken = default)
    {
        var write = (ServiceWorkWrite)(object)body!;
        Updates.Add((id, write, version));
        object saved = new ServiceWorkDto((int)id, write.Code, write.Name, write.NormHours, write.ModelId, write.BrandId, write.Kit, false, "6");
        return Task.FromResult(ApiResult.Success((T)saved));
    }

    private static PagedResponse<TItem> Page<TItem>(IReadOnlyList<TItem> items) => new([.. items], 1, CatalogLimits.MaxPageSize, items.Count);
}
