using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using SmartSpare.ApiContracts;
using SmartSpare.Bff;
using SmartSpare.Host.IntegrationTests.Support;
using SmartSpare.Infrastructure.Http;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// Every operation that a document says needs a session (security scheme <c>session</c>) answers 401 with the
/// ProblemDetails code SS-AUTH-003 when it is called without one, before any parameter or body is read. It checks the
/// behaviour behind the documents' security requirements, and its exchanges are the recorded error example of operations
/// whose other tests only show success (docs/api/examples, <see cref="ExchangeRecorder"/>).
/// </summary>
public sealed class UnauthenticatedOperationTests : IAsyncLifetime
{
    private static readonly HashSet<string> Methods = new(StringComparer.Ordinal) { "get", "post", "put", "delete", "patch" };

    private readonly FakeIdentityHostFactory _host = new();

    public static TheoryData<string> Documents =>
        [BffEndpoints.DocumentName, "identity", "inventory", "fleet", "procurement", "forecasting", "reporting"];

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Theory]
    [MemberData(nameof(Documents))]
    public async Task Every_operation_that_needs_a_session_answers_401_without_one(string document)
    {
        using var browser = _host.NewBrowser();
        using var response = await browser.GetAsync(ApiDocumentation.PathOf(document));
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));

        var checkedOperations = 0;
        foreach (var path in json.RootElement.GetProperty("paths").EnumerateObject())
        {
            foreach (var operation in path.Value.EnumerateObject().Where(o => Methods.Contains(o.Name)))
            {
                if (!NeedsSession(operation.Value))
                {
                    continue;
                }

                var url = Url(path.Name, operation.Value);
                using var request = new HttpRequestMessage(new HttpMethod(operation.Name.ToUpperInvariant()), new Uri(url, UriKind.Relative));
                if (operation.Name is "post" or "put" or "patch")
                {
                    // The media type the operation accepts, so routing selects it (a CSV import accepts only multipart).
                    request.Content = Accepts(operation.Value, "multipart/form-data")
                        ? new MultipartFormDataContent { { new StringContent("code"), "file", "empty.csv" } }
                        : JsonContent.Create(new { });
                }

                // A client IP of its own per call: in the single host the shared CSV-import limit runs before authentication (#567).
                using var caller = _host.NewBrowser();
                using var answer = await caller.Client.SendAsync(request, Ct);
                answer.StatusCode.ShouldBe(HttpStatusCode.Unauthorized, $"{operation.Name.ToUpperInvariant()} {path.Name} without a session");
                (await Problem.ReadAsync(answer)).Code.ShouldBe(ProblemCodes.Unauthenticated);
                checkedOperations++;
            }
        }

        if (document != BffEndpoints.DocumentName)
        {
            checkedOperations.ShouldBeGreaterThan(0, "every module document has operations that need a session");
        }
    }

    private static bool Accepts(JsonElement operation, string mediaType) =>
        operation.TryGetProperty("requestBody", out var body) && body.GetProperty("content").TryGetProperty(mediaType, out _);

    private static bool NeedsSession(JsonElement operation) =>
        operation.TryGetProperty("security", out var security)
        && security.EnumerateArray().Any(requirement => requirement.TryGetProperty(OpenApiConventions.SessionScheme, out _));

    /// <summary>The path with each parameter filled by a value its route constraint accepts, and the required query parameters.</summary>
    private static string Url(string template, JsonElement operation)
    {
        var url = template;
        var query = new List<string>();
        foreach (var parameter in operation.TryGetProperty("parameters", out var parameters) ? parameters.EnumerateArray() : Enumerable.Empty<JsonElement>())
        {
            var name = parameter.GetProperty("name").GetString()!;
            var value = Sample(parameter.TryGetProperty("schema", out var schema) ? schema : default);
            switch (parameter.GetProperty("in").GetString())
            {
                case "path":
                    url = url.Replace($"{{{name}}}", value, StringComparison.Ordinal);
                    break;
                case "query" when parameter.TryGetProperty("required", out var required) && required.GetBoolean():
                    query.Add($"{name}={value}");
                    break;
            }
        }

        return query.Count == 0 ? url : $"{url}?{string.Join('&', query)}";
    }

    private static string Sample(JsonElement schema)
    {
        if (schema.ValueKind != JsonValueKind.Object)
        {
            return "1";
        }

        if (schema.TryGetProperty("format", out var format) && format.GetString() == "uuid")
        {
            return "00000000-0000-4000-8000-000000000001";
        }

        var type = schema.TryGetProperty("type", out var t) ? t.ToString() : "";
        return type.Contains("integer", StringComparison.Ordinal) || type.Contains("number", StringComparison.Ordinal) ? "1" : "EUR";
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
}
