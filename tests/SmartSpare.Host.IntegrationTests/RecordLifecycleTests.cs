using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Fleet;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.ApiContracts.Identity;
using SmartSpare.ApiContracts.Inventory;
using SmartSpare.ApiContracts.Procurement;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// The successful lifecycle steps no other test takes end to end, on the demo data: change, archive and restore records of
/// every catalogue and of the organisation, a CSV dry run of each catalogue export, a supplier contact's change, pinning a
/// model, "try a series" and overriding a recommendation. Each step checks its answer; each works on a record it created
/// or puts back what it changed. Their exchanges are the recorded typical examples of these operations (docs/api/examples).
/// </summary>
[Trait("Category", "Integration")]
[Collection(DemoDatabaseGroup.Name)]
public sealed class RecordLifecycleTests(DemoDatabaseFixture database) : IAsyncLifetime
{
    private static readonly TestUser Admin = TestUser.Create("lifecycle.superadmin", [AppRoles.Superadministrator]);

    private readonly HostFactory _host = new() { ConnectionString = database.ApiConnectionString };

    private readonly string _suffix = new([.. RandomNumberGenerator.GetBytes(6).Select(b => (char)('A' + (b % 26)))]);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync() => ValueTask.CompletedTask;

    public async ValueTask DisposeAsync() => await _host.DisposeAsync();

    [Fact]
    public async Task Brands_manufacturers_and_parts_are_changed_archived_and_restored()
    {
        var brand = await CreateAsync("/api/v1/inventory/brands", new BrandWrite($"X{_suffix}", $"Example brand {_suffix}", "DE"));
        await ArchiveAndRestoreAsync("/api/v1/inventory/brands", brand);

        var manufacturer = await CreateAsync("/api/v1/inventory/manufacturers", new ManufacturerWrite($"M_{_suffix}", $"Example maker {_suffix}", "DE", null));
        var changed = await ExpectAsync(HttpMethod.Put, $"/api/v1/inventory/manufacturers/{Id(manufacturer)}",
            new ManufacturerWrite($"M_{_suffix}", $"Example maker {_suffix} GmbH", "DE", null), Version(manufacturer), HttpStatusCode.OK);
        await ArchiveAndRestoreAsync("/api/v1/inventory/manufacturers", changed);

        var category = (await ExpectAsync(HttpMethod.Get, "/api/v1/inventory/part-categories", null, null, HttpStatusCode.OK)).AsArray()[0]!;
        var unit = (await ExpectAsync(HttpMethod.Get, "/api/v1/inventory/units-of-measure", null, null, HttpStatusCode.OK)).AsArray()[0]!;
        var part = await CreateAsync("/api/v1/inventory/parts", new PartWrite(
            $"EX-{_suffix}", $"Example part {_suffix}", (short)Id(brand), category["id"]!.GetValue<int>(), unit["id"]!.GetValue<short>(), null, 12.5m, false, null));
        await ArchiveAndRestoreAsync("/api/v1/inventory/parts", part);
    }

    [Fact]
    public async Task Customers_machine_models_and_service_works_are_archived_and_restored()
    {
        var hub = (await ExpectAsync(HttpMethod.Get, "/api/v1/inventory/warehouses/lookup?search=PNV", null, null, HttpStatusCode.OK)).AsArray()[0]!;
        var customer = await CreateAsync("/api/v1/fleet/customers", new CustomerWrite(
            $"CUST-9{RandomNumberGenerator.GetInt32(10_000, 100_000)}", $"Example Farm {_suffix} UAB", CustomerKinds.Company, (short)Id(hub), 120m));
        await ArchiveAndRestoreAsync("/api/v1/fleet/customers", customer);

        var brand = (await ExpectAsync(HttpMethod.Get, "/api/v1/inventory/brands/lookup?search=CLAAS", null, null, HttpStatusCode.OK)).AsArray()[0]!;
        var type = (await ExpectAsync(HttpMethod.Get, "/api/v1/fleet/machine-types", null, null, HttpStatusCode.OK)).AsArray()[0]!;
        var model = await CreateAsync("/api/v1/fleet/machine-models", new MachineModelWrite(
            $"EX-{_suffix}", $"Example model {_suffix}", (short)Id(brand), type["id"]!.GetValue<short>()));
        await ArchiveAndRestoreAsync("/api/v1/fleet/machine-models", model);

        var work = await CreateAsync("/api/v1/fleet/service-works", new ServiceWorkWrite($"EX-{_suffix}", $"Example inspection {_suffix}", 1.5m, null, null, []));
        await ArchiveAndRestoreAsync("/api/v1/fleet/service-works", work);
    }

    [Fact]
    public async Task Positions_employees_and_roles_are_archived_and_restored()
    {
        var position = await ExpectAsync(HttpMethod.Post, "/api/v1/identity/positions",
            new CreatePositionRequest($"EX_{_suffix}", $"Example position {_suffix}", null, [AppRoles.InventoryPlanner]), null, HttpStatusCode.Created);
        var employee = await ExpectAsync(HttpMethod.Post, "/api/v1/identity/employees",
            new CreateEmployeeRequest($"E9{RandomNumberGenerator.GetInt32(1000, 10_000)}", $"Example Employee {_suffix}", null, null, (short)Id(position), null),
            null, HttpStatusCode.Created);
        var archivedEmployee = await ExpectAsync(HttpMethod.Post, $"/api/v1/identity/employees/{employee["id"]}/archive", null, Version(employee), HttpStatusCode.OK);
        await ExpectAsync(HttpMethod.Post, $"/api/v1/identity/employees/{employee["id"]}/restore", null, Version(archivedEmployee), HttpStatusCode.OK);

        var other = await ExpectAsync(HttpMethod.Post, "/api/v1/identity/positions",
            new CreatePositionRequest($"EY_{_suffix}", $"Example position {_suffix} 2", null, [AppRoles.InventoryPlanner]), null, HttpStatusCode.Created);
        var archivedPosition = await ExpectAsync(HttpMethod.Post, $"/api/v1/identity/positions/{Id(other)}/archive", null, Version(other), HttpStatusCode.OK);
        await ExpectAsync(HttpMethod.Post, $"/api/v1/identity/positions/{Id(other)}/restore", null, Version(archivedPosition), HttpStatusCode.OK);

        var role = await ExpectAsync(HttpMethod.Post, "/api/v1/identity/roles",
            new CreateRoleRequest($"EXAMPLE_{_suffix}", $"Example role {_suffix}", null, [Permissions.Inventory.Part.View]), null, HttpStatusCode.Created);
        var archivedRole = await ExpectAsync(HttpMethod.Post, $"/api/v1/identity/roles/{Id(role)}/archive", null, Version(role), HttpStatusCode.OK);
        await ExpectAsync(HttpMethod.Post, $"/api/v1/identity/roles/{Id(role)}/restore", null, Version(archivedRole), HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("/api/v1/inventory/manufacturers")]
    [InlineData("/api/v1/inventory/warehouses")]
    [InlineData("/api/v1/fleet/machine-models")]
    [InlineData("/api/v1/fleet/machines")]
    [InlineData("/api/v1/procurement/suppliers")]
    public async Task A_catalogue_export_imports_back_unchanged_in_a_dry_run(string route)
    {
        using var export = await SendAsync(HttpMethod.Get, $"{route}/csv", null, null);
        export.StatusCode.ShouldBe(HttpStatusCode.OK);
        var csv = await export.Content.ReadAsByteArrayAsync(Ct);

        using var browser = _host.NewBrowser();
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"{route}/csv?dryRun=true", UriKind.Relative))
        {
            Content = new MultipartFormDataContent { { new ByteArrayContent(csv), "file", "export.csv" } },
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _host.Token(Admin.Principal()));
        using var import = await browser.Client.SendAsync(request, Ct);
        var result = await import.Content.ReadAsStringAsync(Ct);
        import.StatusCode.ShouldBe(HttpStatusCode.OK, result);
        JsonNode.Parse(result)!["errors"]!.AsArray().ShouldBeEmpty("an export imports back without errors");
    }

    [Fact]
    public async Task A_supplier_part_is_archived_and_restored_and_a_contact_is_changed()
    {
        var supplier = (await ExpectAsync(HttpMethod.Get, "/api/v1/procurement/suppliers/lookup", null, null, HttpStatusCode.OK)).AsArray()[0]!;
        var parts = (await ExpectAsync(HttpMethod.Get, $"/api/v1/procurement/suppliers/{Id(supplier)}/parts", null, null, HttpStatusCode.OK)).AsArray();
        var archived = false;
        foreach (var offer in parts.Where(p => !p!["isPrimary"]!.GetValue<bool>()))
        {
            using var archive = await SendAsync(HttpMethod.Post, $"/api/v1/procurement/supplier-parts/{offer!["id"]}/archive", null, Version(offer));
            if (archive.StatusCode != HttpStatusCode.OK)
            {
                continue;   // in use (open purchase-order lines): try the next one
            }

            var current = JsonNode.Parse(await archive.Content.ReadAsStringAsync(Ct))!;
            await ExpectAsync(HttpMethod.Post, $"/api/v1/procurement/supplier-parts/{offer["id"]}/restore", null, Version(current), HttpStatusCode.OK);
            archived = true;
            break;
        }

        archived.ShouldBeTrue("the demo supplier offers a part that is not primary and not on an open order");

        var contact = await ExpectAsync(HttpMethod.Post, $"/api/v1/procurement/suppliers/{Id(supplier)}/contacts",
            new SupplierContactWrite($"Example Contact {_suffix}", "Sales", null, null, null), null, HttpStatusCode.Created);
        await ExpectAsync(HttpMethod.Put, $"/api/v1/procurement/suppliers/{Id(supplier)}/contacts/{contact["id"]}",
            new SupplierContactWrite($"Example Contact {_suffix}", "Key account manager", null, null, null), Version(contact), HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_model_is_pinned_and_unpinned_and_a_series_is_tried()
    {
        var model = (await ExpectAsync(HttpMethod.Get, "/api/v1/forecasting/models", null, null, HttpStatusCode.OK)).AsArray()[0]!;
        await ExpectAsync(HttpMethod.Post, $"/api/v1/forecasting/models/{Id(model)}/pin", new ModelPinChange("Kept for the audit of December"), null, HttpStatusCode.NoContent);
        await ExpectAsync(HttpMethod.Post, $"/api/v1/forecasting/models/{Id(model)}/unpin", new ModelPinChange("The audit no longer needs it"), null, HttpStatusCode.NoContent);

        decimal[] weeks = [0, 2, 1, 0, 3, 0, 0, 1, 2, 0, 0, 4, 1, 0, 0, 2, 1, 0, 3, 1, 0, 0, 2, 1, 0, 1, 0, 2, 0, 1];
        var prediction = await ExpectAsync(HttpMethod.Post, "/api/v1/forecasting/predictions", new PredictionRequest(weeks, "PNV", null, 2m), null, HttpStatusCode.OK);
        prediction["weeks"]!.AsArray().ShouldNotBeEmpty();
    }

    [Fact]
    public async Task An_open_transfer_recommendation_is_overridden()
    {
        var open = (await ExpectAsync(HttpMethod.Get, "/api/v1/forecasting/recommendations?status=open&kind=transfer&take=100", null, null, HttpStatusCode.OK))
            .AsArray().First(r => r!["oemPartNumber"]?.GetValue<string>() != "CP-4821")!;
        var explanation = await ExpectAsync(HttpMethod.Get, $"/api/v1/forecasting/recommendations/{Id(open)}/explanation", null, null, HttpStatusCode.OK);
        var proposed = open["recommendedQuantity"]!.GetValue<decimal>();
        await ExpectAsync(HttpMethod.Post, $"/api/v1/forecasting/recommendations/{Id(open)}/override",
            new RecommendationOverride(proposed + 1, "One more for the open service order"), explanation["version"]!.ToString(), HttpStatusCode.OK);
    }

    private async Task<JsonNode> CreateAsync(string route, object body) => await ExpectAsync(HttpMethod.Post, route, body, null, HttpStatusCode.Created);

    private async Task ArchiveAndRestoreAsync(string route, JsonNode record)
    {
        var archived = await ExpectAsync(HttpMethod.Post, $"{route}/{Id(record)}/archive", null, Version(record), HttpStatusCode.OK);
        var restored = await ExpectAsync(HttpMethod.Post, $"{route}/{Id(record)}/restore", null, Version(archived), HttpStatusCode.OK);
        restored["isArchived"]?.GetValue<bool>().ShouldBeFalse();
    }

    private static long Id(JsonNode record) => long.Parse(record["id"]!.ToString(), System.Globalization.CultureInfo.InvariantCulture);

    private static string Version(JsonNode record) => record["version"]!.ToString();

    private async Task<JsonNode> ExpectAsync(HttpMethod method, string path, object? body, string? version, HttpStatusCode expected)
    {
        using var response = await SendAsync(method, path, body, version);
        var text = await response.Content.ReadAsStringAsync(Ct);
        response.StatusCode.ShouldBe(expected, $"{method} {path}: {text}");
        return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body, string? version)
    {
        using var browser = _host.NewBrowser();
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative))
        {
            Content = body is null ? null : JsonContent.Create(body, body.GetType()),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _host.Token(Admin.Principal()));
        if (version is not null)
        {
            request.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        }

        var response = await browser.Client.SendAsync(request, Ct);
        await response.Content.LoadIntoBufferAsync(Ct);
        return response;
    }
}
