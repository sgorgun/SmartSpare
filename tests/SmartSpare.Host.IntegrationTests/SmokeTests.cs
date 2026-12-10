using System.Net;
using SmartSpare.ApiContracts;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

// In-memory host, no external dependencies: deliberately not tagged Category=Integration,
// so it runs in CI. Tests that need Docker (Testcontainers) carry that tag.
public sealed class SmokeTests(HostFactory factory) : IClassFixture<HostFactory>
{
    /// <summary>
    /// One real business endpoint of each module (the stub <c>/api/{module}/ping</c> endpoints were removed, #55): the
    /// request reaches the module's pipeline, authentication and its permission policy without a database.
    /// </summary>
    public static TheoryData<string, string> ModuleEndpoints => new()
    {
        { "identity", "/api/v1/identity/permissions" },
        { "inventory", "/api/v1/inventory/units-of-measure" },
        { "fleet", "/api/v1/fleet/machine-types" },
        { "procurement", "/api/v1/procurement/approval-thresholds" },
        { "forecasting", "/api/v1/forecasting/runs" },
        { "reporting", "/api/v1/reporting/kpis" },
    };

    private static readonly TestUser Someone = TestUser.Create("someone", []);

    [Theory]
    [MemberData(nameof(ModuleEndpoints))]
    public async Task Every_module_answers_an_authenticated_user_without_the_permission_with_403(string module, string path)
    {
        using var browser = factory.NewBrowser();

        using var response = await browser.GetAsync(path, bearer: factory.Token(Someone.Principal()));

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden, $"the {module} module's endpoint authenticated the token and checked its permission");
        var problem = await Problem.ReadAsync(response);
        problem.Code.ShouldBe(ProblemCodes.Forbidden);
        problem.TraceId.ShouldNotBeNullOrEmpty();
    }

    [Theory]
    [MemberData(nameof(ModuleEndpoints))]
    public async Task Module_endpoints_require_an_authenticated_user_and_answer_401_without_a_redirect(string module, string path)
    {
        using var browser = factory.NewBrowser();

        using var response = await browser.GetAsync(path);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized, $"{module} without a session");
        response.Headers.Location.ShouldBeNull();
        var problem = await Problem.ReadAsync(response);
        problem.Code.ShouldBe(ProblemCodes.Unauthenticated);
        problem.TraceId.ShouldNotBeNullOrEmpty();
    }

    [Theory]
    [InlineData("/health/live")]
    [InlineData("/health/ready")]
    public async Task HealthEndpoints_ReturnOk_WithoutSignIn(string path)
    {
        using var browser = factory.NewBrowser();

        using var response = await browser.GetAsync(path);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task UnknownRoute_ReturnsProblemDetails()
    {
        using var browser = factory.NewBrowser();

        using var response = await browser.GetAsync("/api/v1/unknown/things", bearer: factory.Token(Someone.Principal()));

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await Problem.ReadAsync(response)).TraceId.ShouldNotBeNullOrEmpty();
    }

}
