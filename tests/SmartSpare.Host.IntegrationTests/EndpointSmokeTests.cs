using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.Host.IntegrationTests.Support;
using SmartSpare.Infrastructure.Http;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// The endpoint smoke test (STAGE_7_PLAN 12.1, after the contact list answered 500 for every caller since 7k2 and no test
/// called it): every GET operation of every generated OpenAPI document is called as the Superadministrator against the
/// T001 demo data, with path parameters taken from real rows, and must not answer 5xx. A 4xx (an unknown id, a missing
/// query parameter) is fine; a server error is not. A new path parameter the test cannot fill fails it, so a new
/// endpoint cannot be left out by accident. Single host and PostgreSQL 17.
/// </summary>
[Trait("Category", "Integration")]
[Collection(DemoDatabaseGroup.Name)]
public sealed partial class EndpointSmokeTests(DemoDatabaseFixture database) : IAsyncLifetime
{
    private static readonly string[] Modules = ["identity", "inventory", "fleet", "procurement", "forecasting", "reporting"];

    private static readonly TestUser Superadmin = TestUser.Create("smoke.superadmin", [AppRoles.Superadministrator]);

    /// <summary>The row a path parameter takes, by the collection segment before it (or its own name).</summary>
    private static readonly Dictionary<string, string> Samples = new(StringComparer.Ordinal)
    {
        ["customers"] = "SELECT min(id)::text FROM fleet.customer",
        ["models"] = "SELECT min(id)::text FROM forecast.ml_model_version",
        ["runs"] = "SELECT min(id)::text FROM forecast.forecast_run",
        ["recommendations"] = "SELECT min(id)::text FROM forecast.recommendation",   // PR 8h: .../{id}/explanation
        ["machine-models"] = "SELECT min(id)::text FROM fleet.machine_model",
        ["machines"] = "SELECT min(id)::text FROM fleet.machine",
        ["service-orders"] = "SELECT min(id)::text FROM fleet.service_order",
        ["service-works"] = "SELECT min(id)::text FROM fleet.service_work",
        ["roles"] = "SELECT min(id)::text FROM iam.role",
        ["positions"] = "SELECT min(id)::text FROM iam.position",
        ["employees"] = "SELECT min(id::text) FROM iam.employee",
        ["users"] = "SELECT min(id::text) FROM iam.app_user",
        ["adjustment-reasons"] = "SELECT min(id)::text FROM inventory.adjustment_reason",
        ["brands"] = "SELECT min(id)::text FROM catalog.brand",
        ["manufacturers"] = "SELECT min(id)::text FROM catalog.manufacturer",
        ["parts"] = "SELECT min(part_id)::text FROM inventory.warehouse_part",
        ["partId"] = "SELECT min(part_id)::text FROM inventory.warehouse_part",
        ["warehouseId"] = "SELECT min(warehouse_id)::text FROM inventory.warehouse_part",
        ["warehouses"] = "SELECT min(id)::text FROM inventory.warehouse",
        ["transfers"] = "SELECT min(id)::text FROM inventory.transfer_order",
        ["purchase-orders"] = "SELECT min(id)::text FROM procurement.purchase_order",   // PR 7o1b; also fills .../{id}/history (PR 7r1) and .../{id}/export.csv (#304)
        ["goods-receipts"] = "SELECT min(id)::text FROM procurement.goods_receipt",   // PR 7q1
        ["imports"] = "SELECT coalesce(min(id), 1)::text FROM raw.import_batch",
        ["suppliers"] = "SELECT min(id)::text FROM procurement.supplier",   // also fills .../suppliers/{id}/orderable-parts (PR 7r2)
        ["supplier-parts"] = "SELECT min(id)::text FROM procurement.supplier_part",

        // Required query parameters.
        ["partIds"] = "SELECT min(part_id)::text FROM inventory.warehouse_part",
        ["source"] = "partCatalog",
        ["supplierId"] = "SELECT min(id)::text FROM procurement.supplier",   // PR 7q1: receivable lines
    };

    private HostFactory _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task Every_documented_GET_answers_without_a_server_error()
    {
        var operations = new List<(string Template, string[] Required)>();
        foreach (var module in Modules)
        {
            using var browser = _host.NewBrowser();
            using var response = await browser.GetAsync(ApiDocumentation.PathOf(module));
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
            operations.AddRange(document.RootElement.GetProperty("paths").EnumerateObject()
                .Where(p => p.Value.TryGetProperty("get", out _))
                .Select(p => (p.Name, RequiredQuery(p.Value.GetProperty("get")))));
        }

        operations.Count.ShouldBeGreaterThan(50, "the documents list the versioned API");
        var failures = new List<string>();
        foreach (var (template, required) in operations.DistinctBy(o => o.Template, StringComparer.Ordinal).OrderBy(o => o.Template, StringComparer.Ordinal))
        {
            var path = await FillAsync(template);
            var query = new List<string>();
            foreach (var name in required)
            {
                Samples.ShouldContainKey(name, $"{template}: no sample for the required query parameter {name}; add it to EndpointSmokeTests.Samples");
                query.Add($"{name}={Uri.EscapeDataString(await SampleAsync(name))}");
            }

            path += query.Count > 0 ? "?" + string.Join('&', query) : string.Empty;
            using var response = await SendAsync(path);
            if ((int)response.StatusCode >= 500)
            {
                failures.Add($"GET {path} ({template}) answered {(int)response.StatusCode}");
            }
        }

        failures.ShouldBeEmpty("every documented GET answers without a server error");
    }

    /// <summary>The template with every <c>{parameter}</c> replaced by a real value from the demo data.</summary>
    private async Task<string> FillAsync(string template)
    {
        var path = template;
        foreach (Match parameter in Parameter().Matches(template))
        {
            var name = parameter.Groups["name"].Value;
            var segments = template[..parameter.Index].TrimEnd('/').Split('/');
            var key = Samples.ContainsKey(name) ? name : segments[^1];
            Samples.ShouldContainKey(key, $"{template}: no sample for {{{name}}}; add the collection '{key}' to EndpointSmokeTests.Samples");
            path = path.Replace(parameter.Value, Uri.EscapeDataString(await SampleAsync(key)), StringComparison.Ordinal);
        }

        return path;
    }

    /// <summary>The sample of a key: a literal, or the first value of its query (1 when the demo data has none).</summary>
    private async Task<string> SampleAsync(string key) =>
        Samples[key].StartsWith("SELECT ", StringComparison.Ordinal) ? await database.ScalarAsync<string>(Samples[key]) ?? "1" : Samples[key];

    /// <summary>The names of the operation's required query parameters.</summary>
    private static string[] RequiredQuery(JsonElement operation) =>
        operation.TryGetProperty("parameters", out var parameters)
            ? [.. parameters.EnumerateArray()
                .Where(p => p.GetProperty("in").GetString() == "query" && p.TryGetProperty("required", out var r) && r.GetBoolean())
                .Select(p => p.GetProperty("name").GetString()!)]
            : [];

    private async Task<HttpResponseMessage> SendAsync(string path)
    {
        using var browser = _host.NewBrowser();
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _host.Token(Superadmin.Principal()));
        var response = await browser.Client.SendAsync(request, Ct);
        await response.Content.LoadIntoBufferAsync(Ct);
        return response;
    }

    [GeneratedRegex(@"\{(?<name>[A-Za-z]+)(:[^}]*)?\}")]
    private static partial Regex Parameter();
}
