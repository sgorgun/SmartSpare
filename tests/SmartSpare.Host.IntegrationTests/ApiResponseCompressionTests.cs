using System.Net;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// The API's JSON is compressed, the pages and <c>/bff</c> are not (#582, <c>ApiResponseCompression</c>): compressing the
/// antiforgery token with text an attacker can influence would open it to BREACH. Single host and PostgreSQL 17.
/// </summary>
[Trait("Category", "Integration")]
[Collection(IdentityDatabaseGroup6.Name)]
public sealed class ApiResponseCompressionTests(IdentityDatabaseFixture database) : IAsyncLifetime
{
    private HostFactory _host = null!;
    private TestUser _planner = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };
        var id = await database.CreateUserAsync($"compression.planner.{Guid.NewGuid():N}"[..40], [AppRoles.InventoryPlanner], []);
        _planner = new TestUser(id, "compression.planner", "unused", [AppRoles.InventoryPlanner], []);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Theory]
    [InlineData("br")]
    [InlineData("gzip")]
    public async Task The_API_answers_compressed_JSON(string encoding)
    {
        using var response = await GetAsync("/api/v1/inventory/adjustment-reasons", encoding, authenticated: true);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Content.Headers.ContentType?.MediaType.ShouldBe("application/json");
        response.Content.Headers.ContentEncoding.ShouldBe([encoding]);
    }

    [Theory]
    [InlineData("/bff/antiforgery")]
    [InlineData("/login")]
    public async Task The_pages_and_the_BFF_stay_uncompressed(string path)
    {
        using var response = await GetAsync(path, "br, gzip", authenticated: false);

        response.Content.Headers.ContentEncoding.ShouldBeEmpty($"{path} may carry the antiforgery token (BREACH)");
    }

    private async Task<HttpResponseMessage> GetAsync(string path, string encoding, bool authenticated)
    {
        using var client = _host.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        request.Headers.TryAddWithoutValidation("Accept-Encoding", encoding);
        if (authenticated)
        {
            request.Headers.Authorization = new("Bearer", _host.Token(_planner.Principal()));
        }

        return await client.SendAsync(request, Ct);
    }
}
