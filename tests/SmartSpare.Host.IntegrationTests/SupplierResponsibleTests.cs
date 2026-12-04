using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Inventory;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// Responsible employees of suppliers (PR 7k4a): an administrator assigns a buyer from Procurement's employee copy, an
/// unknown employee or a role of another record kind is refused, and only a supplier maintainer changes them.
/// </summary>
[Trait("Category", "Integration")]
[Collection(IdentityDatabaseGroup3.Name)]
public sealed class SupplierResponsibleTests(IdentityDatabaseFixture database) : IAsyncLifetime
{
    private static readonly TestUser Admin = TestUser.Create("suprsp.admin", [AppRoles.Administrator]);
    private static readonly TestUser Planner = TestUser.Create("suprsp.planner", [AppRoles.InventoryPlanner]);

    private readonly string _tag = new([.. RandomNumberGenerator.GetBytes(6).Select(b => (char)('A' + (b % 26)))]);

    private readonly Guid _employee = Guid.NewGuid();

    private HostFactory _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };
        await database.ExecuteAsync(
            """
            INSERT INTO procurement.supplier (code, name, country_code, default_lead_time_days) VALUES ('R-' || @tag, 'Resp ' || @tag, 'DE', 20);
            INSERT INTO procurement.employee_snapshot (employee_id, code, display_name, is_active, source_occurred_at) VALUES (@employee, 'E9' || substr(@tag, 1, 3), 'Test Buyer', true, now());
            """,
            ("tag", _tag), ("employee", _employee));
    }

    public async ValueTask DisposeAsync()
    {
        await database.ExecuteAsync(
            """
            DELETE FROM procurement.supplier_responsible WHERE employee_id = @employee;
            DELETE FROM procurement.employee_snapshot WHERE employee_id = @employee;
            DELETE FROM procurement.supplier WHERE code = 'R-' || @tag;
            """,
            ("tag", _tag), ("employee", _employee));
        await _host.DisposeAsync();
    }

    [Fact]
    public async Task An_administrator_assigns_a_buyer_and_the_list_shows_the_employee()
    {
        var id = await database.ScalarAsync<int>("SELECT id FROM procurement.supplier WHERE code = 'R-' || @tag", ("tag", _tag));

        using var saved = await SendAsync(HttpMethod.Put, $"/api/v1/procurement/suppliers/{id}/responsibles", new ResponsiblesRequest([new ResponsibleEntry(_employee, "buyer")]), Admin);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
        var list = (await saved.Content.ReadFromJsonAsync<List<ResponsibleDto>>(Ct))!;
        var entry = list.ShouldHaveSingleItem();
        (entry.EmployeeName, entry.Role, entry.RoleName, entry.GrantsScope).ShouldBe(("Test Buyer", "BUYER", "Buyer", false));

        using var cleared = await SendAsync(HttpMethod.Put, $"/api/v1/procurement/suppliers/{id}/responsibles", new ResponsiblesRequest([]), Admin);
        (await cleared.Content.ReadFromJsonAsync<List<ResponsibleDto>>(Ct))!.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_unknown_employee_a_foreign_role_and_a_planner_are_refused()
    {
        var id = await database.ScalarAsync<int>("SELECT id FROM procurement.supplier WHERE code = 'R-' || @tag", ("tag", _tag));
        var path = $"/api/v1/procurement/suppliers/{id}/responsibles";

        using var unknown = await SendAsync(HttpMethod.Put, path, new ResponsiblesRequest([new ResponsibleEntry(Guid.NewGuid(), "BUYER")]), Admin);
        unknown.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, await unknown.Content.ReadAsStringAsync(Ct));
        using var role = await SendAsync(HttpMethod.Put, path, new ResponsiblesRequest([new ResponsibleEntry(_employee, "KEEPER")]), Admin);
        role.StatusCode.ShouldBe(HttpStatusCode.BadRequest, await role.Content.ReadAsStringAsync(Ct));
        using var planner = await SendAsync(HttpMethod.Put, path, new ResponsiblesRequest([new ResponsibleEntry(_employee, "BUYER")]), Planner);
        planner.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body, TestUser user)
    {
        using var browser = _host.NewBrowser();
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative)) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _host.Token(user.Principal()));
        var response = await browser.Client.SendAsync(request, Ct);
        await response.Content.LoadIntoBufferAsync(Ct);
        return response;
    }
}
