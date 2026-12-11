using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Inventory;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// The read cache and HTTP revalidation through the API (ADR 0036), on a real catalogue: a write is visible in the next
/// cached lookup at once (no stale data after a write), and a record read answers 304 to the version the client holds
/// until the record changes. Single host and PostgreSQL 17 as <c>smartspare_api</c>.
/// </summary>
[Trait("Category", "Integration")]
[Collection(IdentityDatabaseGroup6.Name)]
public sealed class ReadCacheApiTests(IdentityDatabaseFixture database) : IAsyncLifetime
{
    private const string Reasons = "/api/v1/inventory/adjustment-reasons";

    private readonly string _tag = "RC" + Convert.ToHexString(RandomNumberGenerator.GetBytes(3));

    private HostFactory _host = null!;
    private TestUser _planner = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };
        var plannerId = await database.CreateUserAsync($"cache.planner.{_tag.ToLowerInvariant()}", [AppRoles.InventoryPlanner], []);
        _planner = new TestUser(plannerId, "cache.planner", "unused", [AppRoles.InventoryPlanner], []);
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task A_created_updated_and_archived_record_shows_in_the_cached_lookup_at_once()
    {
        (await LookupAsync()).ShouldBeEmpty("cached: no reason with this prefix yet");

        var reason = await CreateAsync("_DENT", "Dented at receipt");
        (await LookupAsync()).Select(i => i.Name).ShouldBe(["Dented at receipt"], "the create removed the catalogue's tag");

        var renamed = await PutAsync(reason, "Dented in transit");
        (await LookupAsync()).Select(i => i.Name).ShouldBe(["Dented in transit"], "the update removed the tag");

        using var browser = _host.NewBrowser();
        using (var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"{Reasons}/{reason.Id}/archive", UriKind.Relative)))
        {
            request.Headers.Authorization = new("Bearer", Token());
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{renamed.Version}\"");
            using var archived = await browser.Client.SendAsync(request, Ct);
            archived.StatusCode.ShouldBe(HttpStatusCode.OK, await archived.Content.ReadAsStringAsync(Ct));
        }

        (await LookupAsync()).ShouldBeEmpty("the archive removed the tag");
    }

    [Fact]
    public async Task A_record_read_answers_304_to_the_current_version_and_200_after_a_change()
    {
        var reason = await CreateAsync("_RUST", "Rust");
        var path = $"{Reasons}/{reason.Id}";
        using var browser = _host.NewBrowser();

        string etag;
        using (var first = await browser.GetAsync(path, bearer: Token()))
        {
            first.StatusCode.ShouldBe(HttpStatusCode.OK);
            etag = first.Headers.ETag!.Tag;
            etag.ShouldBe($"\"{reason.Version}\"");
            (first.Headers.CacheControl!.Private, first.Headers.CacheControl.NoCache).ShouldBe((true, true), "Cache-Control: private, no-cache");
        }

        using (var same = await browser.GetIfNoneMatchAsync(path, etag, bearer: Token()))
        {
            same.StatusCode.ShouldBe(HttpStatusCode.NotModified, "the client's copy is current");
            (await same.Content.ReadAsByteArrayAsync(Ct)).ShouldBeEmpty();
            same.Headers.ETag!.Tag.ShouldBe(etag);
        }

        var changed = await PutAsync(reason, "Rust on the surface");

        using var after = await browser.GetIfNoneMatchAsync(path, etag, bearer: Token());
        after.StatusCode.ShouldBe(HttpStatusCode.OK, "a 304 never hides a change: the version is the record's xmin");
        after.Headers.ETag!.Tag.ShouldBe($"\"{changed.Version}\"");
        (await after.Content.ReadFromJsonAsync<AdjustmentReasonDto>(Ct))!.Name.ShouldBe("Rust on the surface");
    }

    private async Task<List<CatalogLookupItem>> LookupAsync()
    {
        using var browser = _host.NewBrowser();
        using var response = await browser.GetAsync($"{Reasons}/lookup?search={_tag}", bearer: Token());
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadFromJsonAsync<List<CatalogLookupItem>>(Ct))!;
    }

    private async Task<AdjustmentReasonDto> CreateAsync(string suffix, string name)
    {
        using var browser = _host.NewBrowser();
        using var response = await browser.PostAsync(Reasons, new AdjustmentReasonWrite(_tag + suffix, name, AdjustmentDirections.Out, false), bearer: Token());
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<AdjustmentReasonDto>(Ct))!;
    }

    private async Task<AdjustmentReasonDto> PutAsync(AdjustmentReasonDto reason, string name)
    {
        using var client = _host.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Put, new Uri($"{Reasons}/{reason.Id}", UriKind.Relative))
        {
            Content = JsonContent.Create(new AdjustmentReasonWrite(reason.Code, name, reason.Direction, false)),
        };
        request.Headers.TryAddWithoutValidation("If-Match", $"\"{reason.Version}\"");
        request.Headers.Authorization = new("Bearer", Token());
        using var response = await client.SendAsync(request, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<AdjustmentReasonDto>(Ct))!;
    }

    private string Token() => _host.Token(_planner.Principal());
}
