using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// The integration tutorial (docs/api/guides/integration-tutorial.md) as a test: every step of the guide, with the same
/// user, paths, bodies and the fields the guide reads, against the demo data. If the API changes under the guide, this
/// fails. With <see cref="ExchangeRecorder.Variable"/> set it also writes the run's transcript (<c>tutorial.json</c>), from
/// which the guide's responses are copied.
/// </summary>
[Trait("Category", "Integration")]
[Collection(DemoDatabaseGroup.Name)]
public sealed class IntegrationTutorialTests(DemoDatabaseFixture database) : IAsyncLifetime
{
    /// <summary>The demo user the guide signs in as (README, "Sign in as a demo user"): a brand manager.</summary>
    public const string UserName = "tomas.radzevicius";

    /// <summary>The part the guide follows: the UC01 showcase part.</summary>
    public const string PartNumber = "CP-4821";

    private readonly HostFactory _host = new() { ConnectionString = database.ApiConnectionString };

    private readonly JsonArray _transcript = [];

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task The_tutorial_runs_from_sign_in_to_a_submitted_purchase_order()
    {
        using var browser = _host.NewBrowser();

        // Getting started, section 4: without a session every API call is refused with a ProblemDetails body.
        var refused = (await StepAsync("anonymous-call", () => browser.GetAsync($"/api/v1/inventory/parts?search={PartNumber}"), HttpStatusCode.Unauthorized))!;
        refused["code"]!.GetValue<string>().ShouldBe("SS-AUTH-003");

        // Step 1: an antiforgery token, then sign in with it.
        var anonymousToken = (await StepAsync("antiforgery", () => browser.GetAsync("/bff/antiforgery"), HttpStatusCode.OK))!["requestToken"]!.GetValue<string>();
        await StepAsync("login", () => browser.PostAsync("/bff/login", new { userName = UserName, password = DemoDatabaseFixture.Password, rememberMe = false }, anonymousToken), HttpStatusCode.NoContent);
        var me = (await StepAsync("me", () => browser.GetAsync("/bff/me"), HttpStatusCode.OK))!;
        me["isAuthenticated"]!.GetValue<bool>().ShouldBeTrue();
        me["permissions"]!.AsArray().Select(p => p!.GetValue<string>()).ShouldContain("Procurement.PurchaseOrder.Create");

        // Step 2: a new token, because the first one was bound to the anonymous session.
        var token = (await StepAsync("antiforgery-signed-in", () => browser.GetAsync("/bff/antiforgery"), HttpStatusCode.OK))!["requestToken"]!.GetValue<string>();

        // Step 3: find the part.
        var parts = (await StepAsync("find-part", () => browser.GetAsync($"/api/v1/inventory/parts?search={PartNumber}&pageSize=5"), HttpStatusCode.OK))!;
        parts["totalCount"]!.GetValue<int>().ShouldBeGreaterThanOrEqualTo(1);
        var part = parts["items"]!.AsArray().First(p => p!["oemPartNumber"]!.GetValue<string>() == PartNumber)!;
        var partId = part["id"]!.GetValue<long>();

        // Step 4: its stock per hub.
        var details = (await StepAsync("part-stock", () => browser.GetAsync($"/api/v1/inventory/parts/{partId}"), HttpStatusCode.OK))!;
        var stock = details["stock"]!.AsArray();
        stock.ShouldNotBeEmpty();
        stock.Select(s => s!["warehouseCode"]!.GetValue<string>()).ShouldContain("PNV");
        var hubId = stock.First(s => s!["warehouseCode"]!.GetValue<string>() == "PNV")!["warehouseId"]!.GetValue<short>();

        // Step 5: what the forecast run recommended for it, and why.
        var recommendations = (await StepAsync("recommendations", () => browser.GetAsync($"/api/v1/forecasting/recommendations?search={PartNumber}&hub=PNV&take=5"), HttpStatusCode.OK))!.AsArray();
        recommendations.ShouldNotBeEmpty("the demo run proposes something for CP-4821 at Panevėžys");
        var recommendationId = recommendations[0]!["id"]!.GetValue<long>();
        var explanation = (await StepAsync("explanation", () => browser.GetAsync($"/api/v1/forecasting/recommendations/{recommendationId}/explanation"), HttpStatusCode.OK))!;
        explanation.AsObject().ContainsKey("version").ShouldBeTrue("the explanation carries the version a decision sends as If-Match");

        // Step 6: who supplies the part, and on what terms.
        var suppliers = (await StepAsync("part-suppliers", () => browser.GetAsync($"/api/v1/procurement/parts/{partId}/suppliers"), HttpStatusCode.OK))!.AsArray();
        suppliers.ShouldNotBeEmpty("the demo data offers CP-4821 from at least one supplier");
        var supplier = suppliers.FirstOrDefault(s => s!["isPrimary"]!.GetValue<bool>()) ?? suppliers[0]!;
        var supplierId = supplier!["supplierId"]!.GetValue<int>();
        var orderable = (await StepAsync("orderable-parts", () => browser.GetAsync($"/api/v1/procurement/suppliers/{supplierId}/orderable-parts"), HttpStatusCode.OK))!.AsArray();
        var terms = orderable.First(p => p!["partId"]!.GetValue<long>() == partId)!;
        var quantity = Math.Max(terms["moq"]!.GetValue<decimal>(), terms["packSize"]!.GetValue<decimal>());

        // Step 7: create a draft purchase order with one line, then submit it.
        var created = (await StepAsync("create-order", () => browser.PostAsync(
            "/api/v1/procurement/purchase-orders",
            new { supplierId, warehouseId = hubId, isUrgent = false, urgentReason = (string?)null, lines = new[] { new { partId, quantity } } },
            token), HttpStatusCode.Created))!;
        created["order"]!["status"]!.GetValue<string>().ShouldBe("draft");
        var orderId = created["order"]!["id"]!.GetValue<long>();

        var submitted = (await StepAsync("submit-order", () => browser.PostAsync($"/api/v1/procurement/purchase-orders/{orderId}/submit", null, token), HttpStatusCode.OK))!;
        submitted["order"]!["status"]!.GetValue<string>().ShouldBeOneOf("approved", "pendingApproval");
        submitted["order"]!["approvalRequired"]!.GetValue<bool>().ShouldBe(submitted["order"]!["status"]!.GetValue<string>() == "pendingApproval");

        // Step 8: the edge case the guide shows: submitting again is refused, because the order is no longer a draft.
        var again = (await StepAsync("submit-again", () => browser.PostAsync($"/api/v1/procurement/purchase-orders/{orderId}/submit", null, token), HttpStatusCode.Conflict))!;
        again["code"]!.GetValue<string>().ShouldBe("SS300");

        await StepAsync("logout", () => browser.PostAsync("/bff/logout", null, token), HttpStatusCode.NoContent);

        if (ExchangeRecorder.Folder is { } folder)
        {
            Directory.CreateDirectory(folder);
            await File.WriteAllTextAsync(Path.Combine(folder, "tutorial.json"), _transcript.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), Ct);
        }
    }

    /// <summary>Runs one step, checks its status, records it and returns the JSON body (or <see langword="null"/>).</summary>
    private async Task<JsonNode?> StepAsync(string step, Func<Task<HttpResponseMessage>> send, HttpStatusCode expected)
    {
        using var response = await send();
        var text = await response.Content.ReadAsStringAsync(Ct);
        _transcript.Add(new JsonObject
        {
            ["step"] = step,
            ["method"] = response.RequestMessage!.Method.Method,
            ["path"] = response.RequestMessage.RequestUri!.PathAndQuery,
            ["status"] = (int)response.StatusCode,
            ["location"] = response.Headers.Location?.ToString(),
            ["body"] = text.Length == 0 ? null : TryParse(text),
        });
        response.StatusCode.ShouldBe(expected, $"step {step}: {text}");
        return text.Length == 0 ? null : JsonNode.Parse(text);
    }

    private static JsonNode? TryParse(string text)
    {
        try
        {
            return JsonNode.Parse(text);
        }
        catch (JsonException)
        {
            return JsonValue.Create(text);
        }
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
}
