using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// #567: a module's rate limit counts per user in the single host too, as in the services: the limiter runs after
/// authentication. "Try a series" allows 10 calls a minute; two users from one client IP have a window each, and the
/// refusal carries Retry-After. The limiter refuses before the handler, so this host needs no database.
/// </summary>
public sealed class RateLimitPartitionTests
{
    private static readonly TestUser First = TestUser.Create("limit.first", [AppRoles.InventoryPlanner]);
    private static readonly int[] TriedWeeks = [1, 0, 2];

    private static readonly TestUser Second = TestUser.Create("limit.second", [AppRoles.InventoryPlanner]);

    [Fact]
    public async Task Two_users_behind_one_ip_have_a_window_each_and_the_refusal_has_retry_after()
    {
        await using var host = new FakeIdentityHostFactory();
        using var browser = host.NewBrowser();   // one client IP for both users

        for (var call = 0; call < 10; call++)
        {
            using var allowed = await TryAsync(host, browser, First);
            allowed.StatusCode.ShouldNotBe(HttpStatusCode.TooManyRequests, $"call {call + 1} of 10 is within the limit");
        }

        using var refused = await TryAsync(host, browser, First);
        refused.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        refused.Headers.RetryAfter.ShouldNotBeNull("every 429 says when to try again");

        using var other = await TryAsync(host, browser, Second);
        other.StatusCode.ShouldNotBe(HttpStatusCode.TooManyRequests, "the second user has a window of their own");
    }

    private static async Task<HttpResponseMessage> TryAsync(HostFactory host, Browser browser, TestUser user)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/v1/forecasting/predictions", UriKind.Relative))
        {
            Content = JsonContent.Create(new { weeks = TriedWeeks }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", host.Token(user.Principal()));
        return await browser.Client.SendAsync(request, TestContext.Current.CancellationToken);
    }
}
