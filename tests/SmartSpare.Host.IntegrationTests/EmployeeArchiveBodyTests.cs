using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// #570: archiving an employee without the body that carries the leaving date answered 500. It is a 400 validation problem
/// naming the field, answered before the handler runs (so this host needs no database).
/// </summary>
public sealed class EmployeeArchiveBodyTests
{
    [Fact]
    public async Task Archiving_an_employee_without_the_leaving_date_answers_400()
    {
        await using var host = new FakeIdentityHostFactory();
        var admin = TestUser.Create("archive.admin", [AppRoles.Administrator]);
        using var browser = host.NewBrowser();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/v1/identity/employees/00000000-0000-4000-8000-000000000001/archive", UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", host.Token(admin.Principal()));
        request.Headers.TryAddWithoutValidation("If-Match", "\"5\"");

        using var response = await browser.Client.SendAsync(request, TestContext.Current.CancellationToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var problem = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        problem.RootElement.GetProperty("code").GetString().ShouldBe("Validation");
        problem.RootElement.GetProperty("errors").TryGetProperty("LeftOn", out _).ShouldBeTrue();
    }
}
