using Bunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using SmartSpare.Web.Client.Http;
using SmartSpare.Web.Client.Layout;

namespace SmartSpare.Web.Tests;

/// <summary>
/// The waiting state of a request to a service that is starting from zero (ADR 0009 amendment 4): after three seconds the
/// layout says the service is starting, and the message goes as soon as the answer arrives; a quick answer shows nothing.
/// </summary>
public sealed class ServiceWaitTests : ClientTestContext
{
    private readonly ServiceWaitState _state = new();
    private readonly FakeTimeProvider _time = new();

    public ServiceWaitTests() => Services.AddSingleton(_state);

    [Fact]
    public async Task A_request_waiting_three_seconds_is_marked_until_it_answers()
    {
        var answer = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var client = Client(answer.Task);

        var pending = client.GetAsync(new Uri("https://smartspare.test/api/v1/inventory/parts"), Ct);
        _time.Advance(TimeSpan.FromSeconds(2.9));
        _state.IsWaiting.ShouldBeFalse("a warm service answers within the threshold");

        _time.Advance(TimeSpan.FromSeconds(0.2));
        _state.IsWaiting.ShouldBeTrue();

        using var response = new HttpResponseMessage(System.Net.HttpStatusCode.OK);
        answer.SetResult(response);
        using var received = await pending;
        _state.IsWaiting.ShouldBeFalse();
    }

    [Fact]
    public async Task A_quick_answer_never_marks_the_request()
    {
        using var response = new HttpResponseMessage(System.Net.HttpStatusCode.OK);
        using var client = Client(Task.FromResult(response));
        var changes = 0;
        _state.Changed += () => changes++;

        using var received = await client.GetAsync(new Uri("https://smartspare.test/api/v1/inventory/parts"), Ct);
        _time.Advance(TimeSpan.FromSeconds(10));

        _state.IsWaiting.ShouldBeFalse();
        changes.ShouldBe(0);
    }

    [Fact]
    public async Task A_failed_request_clears_its_mark()
    {
        var answer = new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var client = Client(answer.Task);

        var pending = client.GetAsync(new Uri("https://smartspare.test/api/v1/fleet/service-orders"), Ct);
        _time.Advance(TimeSpan.FromSeconds(5));
        _state.IsWaiting.ShouldBeTrue();

        answer.SetException(new HttpRequestException("gateway timeout"));
        await Should.ThrowAsync<HttpRequestException>(pending);
        _state.IsWaiting.ShouldBeFalse();
    }

    [Fact]
    public void The_layout_says_the_service_is_starting_while_a_request_waits()
    {
        var banner = Render<ServiceWaitBanner>();
        banner.FindAll("[data-testid=service-wait]").ShouldBeEmpty();

        _state.Begin();
        banner.WaitForAssertion(() =>
            banner.Find("[data-testid=service-wait]").TextContent.ShouldContain("Starting the service, this can take up to 30 seconds."));
        banner.Find("[data-testid=service-wait]").GetAttribute("role").ShouldBe("status");

        _state.End();
        banner.WaitForAssertion(() => banner.FindAll("[data-testid=service-wait]").ShouldBeEmpty());
    }

    private static CancellationToken Ct => Xunit.TestContext.Current.CancellationToken;

    private HttpClient Client(Task<HttpResponseMessage> answer) =>
        new(new SlowRequestHandler(_state, _time) { InnerHandler = new FixedAnswer(answer) });

    private sealed class FixedAnswer(Task<HttpResponseMessage> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => answer;
    }
}
