using System.Net;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using SmartSpare.Bff;
using SmartSpare.Host.IntegrationTests.Support;
using SmartSpare.Infrastructure.Http;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// The version-controlled OpenAPI documents (<c>docs/api/schemas/*.json</c>, docs/api/README.md) are exactly what the code
/// generates: the single host's document of each module and of the session endpoints, re-indented with two spaces. A change
/// to an endpoint, an example or a description that is not exported fails here. <c>tools/export-openapi.sh</c> sets
/// <see cref="UpdateVariable"/> and runs this test, which then writes the files instead of comparing them.
/// </summary>
public sealed class ApiSpecificationFileTests : IAsyncLifetime
{
    /// <summary>Set to <c>1</c> to write the generated documents into <c>docs/api/schemas</c> (the export command).</summary>
    public const string UpdateVariable = "SMARTSPARE_EXPORT_OPENAPI";

    private static readonly JsonSerializerOptions Indented = new()
    {
        WriteIndented = true,
        IndentSize = 2,
        // The documents are read by people and by diff tools: keep "<", ">", "&", "'" and non-ASCII text readable.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly FakeIdentityHostFactory _host = new();

    public static TheoryData<string> Documents =>
        [BffEndpoints.DocumentName, "identity", "inventory", "fleet", "procurement", "forecasting", "reporting"];

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Theory]
    [MemberData(nameof(Documents))]
    public async Task The_committed_document_is_the_one_the_code_generates(string name)
    {
        var generated = await GeneratedAsync(name);
        var file = Path.Combine(DemoDatabaseFixture.RepositoryRoot(), "docs", "api", "schemas", $"{name}.json");

        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            await File.WriteAllTextAsync(file, generated, Ct);
            return;
        }

        File.Exists(file).ShouldBeTrue($"docs/api/schemas/{name}.json is missing: run tools/export-openapi.sh and commit it");
        var committed = (await File.ReadAllTextAsync(file, Ct)).ReplaceLineEndings("\n");
        FirstDifference(committed, generated).ShouldBeNull(
            $"docs/api/schemas/{name}.json differs from the generated document: run tools/export-openapi.sh and commit the result");
    }

    private async Task<string> GeneratedAsync(string name)
    {
        using var browser = _host.NewBrowser();
        using var response = await browser.GetAsync(ApiDocumentation.PathOf(name));
        response.StatusCode.ShouldBe(HttpStatusCode.OK, $"{name} is anonymous");
        var node = JsonNode.Parse(await response.Content.ReadAsStringAsync(Ct))!;
        return node.ToJsonString(Indented).ReplaceLineEndings("\n") + "\n";
    }

    [Fact]
    public void The_documented_session_cookie_is_the_one_the_bff_sets() =>
        OpenApiConventions.SessionCookieName.ShouldBe(BffDefaults.CookieName, "the security scheme names the real cookie");

    /// <summary>The first line that differs, with its number, or <see langword="null"/> when the texts are equal.</summary>
    private static string? FirstDifference(string committed, string generated)
    {
        if (string.Equals(committed, generated, StringComparison.Ordinal))
        {
            return null;
        }

        var left = committed.Split('\n');
        var right = generated.Split('\n');
        for (var i = 0; i < Math.Max(left.Length, right.Length); i++)
        {
            var was = i < left.Length ? left[i] : "<end of file>";
            var now = i < right.Length ? right[i] : "<end of file>";
            if (!string.Equals(was, now, StringComparison.Ordinal))
            {
                return $"line {i + 1}: committed \"{was.Trim()}\", generated \"{now.Trim()}\"";
            }
        }

        return "line endings or a trailing newline";
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
}
