using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Procurement;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// Part suppliers and their prices through the API (PR 7k3a, ADR 0030 decisions 1 and 3): one active primary per part,
/// archiving refused while open purchase-order lines order the part, an append-only price history that never starts in
/// the past and whose future prices may be withdrawn. Single host and PostgreSQL 17.
/// </summary>
[Trait("Category", "Integration")]
[Collection(IdentityDatabaseGroup2.Name)]
public sealed class PartSupplierTests(IdentityDatabaseFixture database) : IAsyncLifetime
{
    private static readonly TestUser Admin = TestUser.Create("partsup.admin", [AppRoles.Administrator]);
    private static readonly TestUser Planner = TestUser.Create("partsup.planner", [AppRoles.InventoryPlanner]);

    private readonly string _tag = new([.. RandomNumberGenerator.GetBytes(6).Select(b => (char)('A' + (b % 26)))]);

    private readonly long _partId = 900_000_000L + RandomNumberGenerator.GetInt32(1_000_000, 9_000_000);

    private HostFactory _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.UtcNow);

    public async ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };
        await database.ExecuteAsync(
            """
            INSERT INTO procurement.part_snapshot (part_id, brand_code, oem_part_number, description, is_active, source_occurred_at)
            VALUES (@part, 'TST', 'P-' || @tag, 'Test part', true, now());
            INSERT INTO procurement.supplier (code, name, country_code, default_lead_time_days, currency_code) VALUES
                ('A-' || @tag, 'First ' || @tag, 'DE', 20, 'EUR'), ('B-' || @tag, 'Second ' || @tag, 'PL', 30, 'PLN');
            """,
            ("part", _partId), ("tag", _tag));
    }

    public async ValueTask DisposeAsync()
    {
        await database.ExecuteAsync(
            """
            DELETE FROM procurement.purchase_order_line WHERE part_id = @part;
            DELETE FROM procurement.purchase_order WHERE supplier_id IN (SELECT id FROM procurement.supplier WHERE code IN ('A-' || @tag, 'B-' || @tag));
            -- Prices in effect are never removed (ADR 0030), not even by the owner; the test's own rows go with the trigger
            -- switched off for this one transaction.
            ALTER TABLE procurement.supplier_price DISABLE TRIGGER trg_supplier_price_immutable;
            DELETE FROM procurement.supplier_price WHERE supplier_part_id IN (SELECT id FROM procurement.supplier_part WHERE part_id = @part);
            ALTER TABLE procurement.supplier_price ENABLE TRIGGER trg_supplier_price_immutable;
            DELETE FROM procurement.supplier_part WHERE part_id = @part;
            DELETE FROM procurement.supplier WHERE code IN ('A-' || @tag, 'B-' || @tag);
            DELETE FROM procurement.part_snapshot WHERE part_id = @part;
            """,
            ("part", _partId), ("tag", _tag));
        await _host.DisposeAsync();
        // The made-up part exists in no catalogue: every copy of it goes, Forecasting's supplier copy too (12.1 F6).
        await CopyLeakGuard.RemoveCopiesAsync(database.MigratorConnectionString, "part_id", [_partId], Ct);
    }

    [Fact]
    public async Task Making_a_second_supplier_primary_demotes_the_first()
    {
        var first = await OfferAsync("A", primary: true);
        var second = await OfferAsync("B", primary: false);
        first.IsPrimary.ShouldBeTrue();

        using var primary = await SendAsync(HttpMethod.Post, $"/api/v1/procurement/supplier-parts/{second.Id}/primary", null, Admin, second.Version);
        primary.StatusCode.ShouldBe(HttpStatusCode.OK, await primary.Content.ReadAsStringAsync(Ct));

        var suppliers = await GetAsync<List<SupplierPartDto>>($"/api/v1/procurement/parts/{_partId}/suppliers");
        suppliers.Where(s => s.IsPrimary).ShouldHaveSingleItem().Id.ShouldBe(second.Id);
        suppliers[0].Id.ShouldBe(second.Id, "the primary comes first");
    }

    [Fact]
    public async Task Archiving_is_refused_while_an_open_order_line_orders_the_part_and_an_archived_one_is_never_primary()
    {
        var offer = await OfferAsync("A", primary: true);
        await database.ExecuteAsync(
            """
            INSERT INTO procurement.purchase_order (supplier_id, warehouse_id, created_by, currency_code)
            SELECT s.id, (SELECT min(id) FROM inventory.warehouse), '00000000-0000-4000-8000-000000000002', 'EUR' FROM procurement.supplier s WHERE s.code = 'A-' || @tag;
            INSERT INTO procurement.purchase_order_line (purchase_order_id, part_id, quantity, unit_price)
            SELECT max(po.id), @part, 10, 5 FROM procurement.purchase_order po JOIN procurement.supplier s ON s.id = po.supplier_id AND s.code = 'A-' || @tag;
            """,
            ("part", _partId), ("tag", _tag));

        using (var refused = await SendAsync(HttpMethod.Post, $"/api/v1/procurement/supplier-parts/{offer.Id}/archive", null, Admin, offer.Version))
        {
            refused.StatusCode.ShouldBe(HttpStatusCode.Conflict, await refused.Content.ReadAsStringAsync(Ct));
            var problem = JsonDocument.Parse(await refused.Content.ReadAsStringAsync(Ct)).RootElement;
            problem.GetProperty("code").GetString().ShouldBe("SS501");
            problem.GetProperty("reasons").EnumerateArray().Select(r => r.GetString()).ShouldBe(["ordered on 1 open purchase order(s)"]);
        }

        await database.ExecuteAsync("DELETE FROM procurement.purchase_order_line WHERE part_id = @part", ("part", _partId));
        using var archived = await SendAsync(HttpMethod.Post, $"/api/v1/procurement/supplier-parts/{offer.Id}/archive", null, Admin, offer.Version);
        archived.StatusCode.ShouldBe(HttpStatusCode.OK, await archived.Content.ReadAsStringAsync(Ct));
        var current = (await archived.Content.ReadFromJsonAsync<SupplierPartDto>(Ct))!;
        (current.IsArchived, current.IsPrimary).ShouldBe((true, false));

        using var primary = await SendAsync(HttpMethod.Post, $"/api/v1/procurement/supplier-parts/{offer.Id}/primary", null, Admin, current.Version);
        primary.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, await primary.Content.ReadAsStringAsync(Ct));
        (await Problem.ReadAsync(primary)).Code.ShouldBe("SS500");
    }

    [Fact]
    public async Task Prices_are_an_append_only_history_that_never_starts_in_the_past()
    {
        var offer = await OfferAsync("B", primary: false);
        var path = $"/api/v1/procurement/supplier-parts/{offer.Id}/prices";

        using (var today = await SendAsync(HttpMethod.Post, path, new SupplierPriceCreate(Today, 18.40m, null), Admin))
        {
            today.StatusCode.ShouldBe(HttpStatusCode.Created, await today.Content.ReadAsStringAsync(Ct));
            var price = (await today.Content.ReadFromJsonAsync<SupplierPriceDto>(Ct))!;
            (price.CurrencyCode, price.State).ShouldBe(("PLN", PriceStates.Current));
        }

        using var past = await SendAsync(HttpMethod.Post, path, new SupplierPriceCreate(Today.AddDays(-1), 17m, null), Admin);
        past.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, await past.Content.ReadAsStringAsync(Ct));
        (await Problem.ReadAsync(past)).Code.ShouldBe("SS503");

        using var sameDay = await SendAsync(HttpMethod.Post, path, new SupplierPriceCreate(Today, 19m, null), Admin);
        sameDay.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        using var future = await SendAsync(HttpMethod.Post, path, new SupplierPriceCreate(Today.AddDays(30), 19.10m, "EUR"), Admin);
        future.StatusCode.ShouldBe(HttpStatusCode.Created, await future.Content.ReadAsStringAsync(Ct));
        var futurePrice = (await future.Content.ReadFromJsonAsync<SupplierPriceDto>(Ct))!;

        var history = await GetAsync<List<SupplierPriceDto>>(path);
        history.Select(p => p.State).ShouldBe([PriceStates.Future, PriceStates.Current]);
        (await GetAsync<List<SupplierPartDto>>($"/api/v1/procurement/parts/{_partId}/suppliers")).Single().PriceToday.ShouldBe(18.40m);

        using var inEffect = await SendAsync(HttpMethod.Post, $"{path}/{history[1].Id}/withdraw", null, Admin);
        inEffect.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        using var withdrawn = await SendAsync(HttpMethod.Post, $"{path}/{futurePrice.Id}/withdraw", null, Admin);
        withdrawn.StatusCode.ShouldBe(HttpStatusCode.NoContent, await withdrawn.Content.ReadAsStringAsync(Ct));
        (await GetAsync<List<SupplierPriceDto>>(path)).ShouldHaveSingleItem().State.ShouldBe(PriceStates.Current);
    }

    [Fact]
    public async Task Only_supplier_maintainers_change_part_suppliers_and_a_supplier_offers_a_part_once()
    {
        var offer = await OfferAsync("A", primary: false);

        using var again = await SendAsync(HttpMethod.Post, $"/api/v1/procurement/suppliers/{offer.SupplierId}/parts",
            new SupplierPartCreate(_partId, null, 1, 1, 10, false), Admin);
        again.StatusCode.ShouldBe(HttpStatusCode.Conflict, await again.Content.ReadAsStringAsync(Ct));
        using var planner = await SendAsync(HttpMethod.Post, $"/api/v1/procurement/supplier-parts/{offer.Id}/primary", null, Planner, offer.Version);
        planner.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var unknown = await SendAsync(HttpMethod.Post, $"/api/v1/procurement/suppliers/{offer.SupplierId}/parts",
            new SupplierPartCreate(_partId - 1, null, 1, 1, 10, false), Admin);
        (await Problem.ReadAsync(unknown)).Code.ShouldBe("Procurement.UnknownPart");
    }

    private async Task<SupplierPartDto> OfferAsync(string prefix, bool primary)
    {
        var suppliers = await GetAsync<ApiContracts.PagedResponse<SupplierDto>>($"/api/v1/procurement/suppliers?search={prefix}-{_tag}");
        var supplierId = suppliers.Items.Single(s => s.Code == $"{prefix}-{_tag}").Id;
        using var created = await SendAsync(HttpMethod.Post, $"/api/v1/procurement/suppliers/{supplierId}/parts",
            new SupplierPartCreate(_partId, $"SP-{prefix}", 10m, 5m, 28, primary), Admin);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        return (await created.Content.ReadFromJsonAsync<SupplierPartDto>(Ct))!;
    }

    private async Task<T> GetAsync<T>(string path)
    {
        using var response = await SendAsync(HttpMethod.Get, path, null, Admin);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body, TestUser user, string? version = null)
    {
        using var browser = _host.NewBrowser();
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative)) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _host.Token(user.Principal()));
        if (version is not null)
        {
            request.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{version}\""));
        }

        var response = await browser.Client.SendAsync(request, Ct);
        await response.Content.LoadIntoBufferAsync(Ct);
        return response;
    }
}
