using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Identity;
using SmartSpare.ApiContracts.Inventory;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// The archive and restore steps of the records the demo data's golden access matrix (AccessMatrixTests) lists, every role
/// and every brand, so they run on a database of their own collection, as an administrator: a position, an employee who
/// leaves and comes back, a role and a brand. Their exchanges are the recorded typical examples of these operations
/// (docs/api/examples); the other catalogues' steps are in RecordLifecycleTests.
/// </summary>
[Trait("Category", "Integration")]
[Collection(IdentityDatabaseGroup2.Name)]
public sealed class OwnDatabaseLifecycleTests(IdentityDatabaseFixture database) : IAsyncLifetime
{
    /// <summary>Letters only: role codes allow capital letters and underscores.</summary>
    private readonly string _tag = "L" + new string([.. RandomNumberGenerator.GetBytes(5).Select(b => (char)('A' + (b % 26)))]);

    private HostFactory _host = null!;
    private TestUser _admin = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };
        var id = await database.CreateUserAsync($"{_tag.ToLowerInvariant()}.admin", [AppRoles.Administrator], []);
        _admin = new TestUser(id, $"{_tag.ToLowerInvariant()}.admin", IdentityDatabaseFixture.Password, [AppRoles.Administrator], []);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task A_position_an_employee_and_a_role_are_archived_and_restored()
    {
        var position = await ExpectAsync(HttpMethod.Post, "/api/v1/identity/positions",
            new CreatePositionRequest($"EX_{_tag}", $"Example position {_tag}", null, [AppRoles.InventoryPlanner]), null, HttpStatusCode.Created);
        var archivedPosition = await ExpectAsync(HttpMethod.Post, $"/api/v1/identity/positions/{position["id"]}/archive", null, Version(position), HttpStatusCode.OK);
        archivedPosition["isArchived"]!.GetValue<bool>().ShouldBeTrue();
        var restoredPosition = await ExpectAsync(HttpMethod.Post, $"/api/v1/identity/positions/{position["id"]}/restore", null, Version(archivedPosition), HttpStatusCode.OK);
        restoredPosition["isArchived"]!.GetValue<bool>().ShouldBeFalse();

        var employee = await ExpectAsync(HttpMethod.Post, "/api/v1/identity/employees",
            new CreateEmployeeRequest($"E9{RandomNumberGenerator.GetInt32(1000, 10_000)}", $"Example Employee {_tag}", null, null, position["id"]!.GetValue<short>(), null),
            null, HttpStatusCode.Created);
        var left = await ExpectAsync(HttpMethod.Post, $"/api/v1/identity/employees/{employee["id"]}/archive",
            new ArchiveEmployeeRequest(DateOnly.FromDateTime(DateTime.UtcNow)), Version(employee), HttpStatusCode.OK);
        left["isArchived"]!.GetValue<bool>().ShouldBeTrue();
        var back = await ExpectAsync(HttpMethod.Post, $"/api/v1/identity/employees/{employee["id"]}/restore", null, Version(left), HttpStatusCode.OK);
        back["isArchived"]!.GetValue<bool>().ShouldBeFalse();

        var role = await ExpectAsync(HttpMethod.Post, "/api/v1/identity/roles",
            new CreateRoleRequest($"EXAMPLE_{_tag}", $"Example role {_tag}", null, [Permissions.Inventory.Part.View]), null, HttpStatusCode.Created);
        var archivedRole = await ExpectAsync(HttpMethod.Post, $"/api/v1/identity/roles/{role["id"]}/archive", null, Version(role), HttpStatusCode.OK);
        archivedRole["isArchived"]!.GetValue<bool>().ShouldBeTrue();
        var restoredRole = await ExpectAsync(HttpMethod.Post, $"/api/v1/identity/roles/{role["id"]}/restore", null, Version(archivedRole), HttpStatusCode.OK);
        restoredRole["isArchived"]!.GetValue<bool>().ShouldBeFalse();
    }

    /// <summary>#569: positions are listed by name, and two with the same name by id, so neither moves between pages.</summary>
    [Fact]
    public async Task Positions_with_the_same_name_keep_their_order_between_pages()
    {
        var name = $"Twin position {_tag}";
        var first = await ExpectAsync(HttpMethod.Post, "/api/v1/identity/positions", new CreatePositionRequest($"TA_{_tag}", name, null, [AppRoles.InventoryPlanner]), null, HttpStatusCode.Created);
        var second = await ExpectAsync(HttpMethod.Post, "/api/v1/identity/positions", new CreatePositionRequest($"TB_{_tag}", name, null, [AppRoles.InventoryPlanner]), null, HttpStatusCode.Created);

        var page1 = await ExpectAsync(HttpMethod.Get, $"/api/v1/identity/positions?search={Uri.EscapeDataString(name)}&pageSize=1&page=1", null, null, HttpStatusCode.OK);
        var page2 = await ExpectAsync(HttpMethod.Get, $"/api/v1/identity/positions?search={Uri.EscapeDataString(name)}&pageSize=1&page=2", null, null, HttpStatusCode.OK);

        page1["totalCount"]!.GetValue<int>().ShouldBe(2);
        var ids = new[] { first["id"]!.GetValue<int>(), second["id"]!.GetValue<int>() };
        new[] { page1["items"]![0]!["id"]!.GetValue<int>(), page2["items"]![0]!["id"]!.GetValue<int>() }.ShouldBe([ids.Min(), ids.Max()]);
    }

    [Fact]
    public async Task A_brand_is_archived_and_restored()
    {
        var brand = await ExpectAsync(HttpMethod.Post, "/api/v1/inventory/brands", new BrandWrite(_tag, $"Example brand {_tag}", "DE"), null, HttpStatusCode.Created);
        var archived = await ExpectAsync(HttpMethod.Post, $"/api/v1/inventory/brands/{brand["id"]}/archive", null, Version(brand), HttpStatusCode.OK);
        archived["isArchived"]!.GetValue<bool>().ShouldBeTrue();
        var restored = await ExpectAsync(HttpMethod.Post, $"/api/v1/inventory/brands/{brand["id"]}/restore", null, Version(archived), HttpStatusCode.OK);
        restored["isArchived"]!.GetValue<bool>().ShouldBeFalse();
    }

    private static string Version(JsonNode record) => record["version"]!.ToString();

    private async Task<JsonNode> ExpectAsync(HttpMethod method, string path, object? body, string? version, HttpStatusCode expected)
    {
        using var browser = _host.NewBrowser();
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative))
        {
            Content = body is null ? null : JsonContent.Create(body, body.GetType()),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _host.Token(_admin.Principal()));
        if (version is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        }

        using var response = await browser.Client.SendAsync(request, Ct);
        var text = await response.Content.ReadAsStringAsync(Ct);
        response.StatusCode.ShouldBe(expected, $"{method} {path}: {text}");
        return JsonNode.Parse(text)!;
    }
}
