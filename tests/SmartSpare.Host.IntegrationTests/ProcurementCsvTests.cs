using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.ApiContracts.Procurement;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// The CSVs of part suppliers and prices (PR 7k3b, ADR 0030): an import creates and changes part suppliers with an
/// authoritative primary, only adds prices (never changes one, never back-dates one), and a dry run keeps nothing.
/// Single host and PostgreSQL 17.
/// </summary>
[Trait("Category", "Integration")]
[Collection(IdentityDatabaseGroup2.Name)]
public sealed class ProcurementCsvTests(IdentityDatabaseFixture database) : IAsyncLifetime
{
    private static readonly TestUser Admin = TestUser.Create("proccsv.admin", [AppRoles.Administrator]);

    // CSV imports are limited per user (CatalogLimits.CsvImportsPerMinute); a test that needs more sends its setup as
    // another administrator, as two people would.
    private static readonly TestUser SetupAdmin = TestUser.Create("proccsv.setup", [AppRoles.Administrator]);

    private readonly string _tag = new([.. RandomNumberGenerator.GetBytes(6).Select(b => (char)('A' + (b % 26)))]);

    private readonly long _partId = 910_000_000L + RandomNumberGenerator.GetInt32(1_000_000, 9_000_000);

    private HostFactory _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string Today => DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private string Oem => $"P-{_tag}";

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
    public async Task Part_suppliers_are_imported_with_an_authoritative_primary()
    {
        var first = await ImportAsync("supplier-parts",
            $"supplier_code,brand_code,oem_part_number,moq,pack_size,lead_time_days,primary\nA-{_tag},TST,{Oem},10,5,28,true\nB-{_tag},TST,{Oem},4,2,14,false\n");
        (first.Applied, first.Created, first.Errors.Count).ShouldBe((true, 2, 0));

        var second = await ImportAsync("supplier-parts",
            $"supplier_code,brand_code,oem_part_number,moq,pack_size,lead_time_days,primary\nA-{_tag},TST,{Oem},10,5,28,false\nB-{_tag},TST,{Oem},4,2,21,true\n");
        (second.Updated, second.Errors.Count).ShouldBe((2, 0));

        var suppliers = await GetAsync<List<SupplierPartDto>>($"/api/v1/procurement/parts/{_partId}/suppliers");
        suppliers.Single(s => s.IsPrimary).SupplierCode.ShouldBe($"B-{_tag}");
        suppliers.Single(s => s.SupplierCode == $"B-{_tag}").LeadTimeDays.ShouldBe((short)21);

        var twoPrimaries = await ImportAsync("supplier-parts",
            $"supplier_code,brand_code,oem_part_number,moq,pack_size,lead_time_days,primary\nA-{_tag},TST,{Oem},10,5,28,true\nB-{_tag},TST,{Oem},4,2,21,true\n");
        twoPrimaries.Errors.ShouldHaveSingleItem().Code.ShouldBe("DUPLICATE");
        twoPrimaries.Applied.ShouldBeFalse("one error in two rows is above the 5 % gate");
    }

    [Fact]
    public async Task Prices_are_only_added_never_changed_or_back_dated_and_a_dry_run_keeps_nothing()
    {
        await ImportAsync("supplier-parts", $"supplier_code,brand_code,oem_part_number,moq,pack_size,lead_time_days,primary\nB-{_tag},TST,{Oem},4,2,14,true\n", user: SetupAdmin);
        const string header = "supplier_code,brand_code,oem_part_number,valid_from,unit_price";

        var preview = await ImportAsync("supplier-prices", $"{header}\nB-{_tag},TST,{Oem},{Today},18.40\n", dryRun: true);
        (preview.DryRun, preview.Applied, preview.Created).ShouldBe((true, false, 1));
        (await PricesAsync()).ShouldBeEmpty();

        var added = await ImportAsync("supplier-prices", $"{header}\nB-{_tag},TST,{Oem},{Today},18.40\n");
        (added.Applied, added.Created).ShouldBe((true, 1));
        (await PricesAsync()).ShouldHaveSingleItem().CurrencyCode.ShouldBe("PLN");

        var again = await ImportAsync("supplier-prices", $"{header}\nB-{_tag},TST,{Oem},{Today},18.40\n");
        again.Unchanged.ShouldBe(1);
        var changed = await ImportAsync("supplier-prices", $"{header}\nB-{_tag},TST,{Oem},{Today},19.00\n");
        changed.Errors.ShouldHaveSingleItem().Code.ShouldBe("RULE");
        var past = await ImportAsync("supplier-prices", $"{header}\nB-{_tag},TST,{Oem},2020-01-01,1.00\n");
        past.Errors.ShouldHaveSingleItem().Column.ShouldBe("valid_from");
    }

    [Fact]
    public async Task An_export_imports_back_unchanged()
    {
        await ImportAsync("supplier-parts", $"supplier_code,brand_code,oem_part_number,moq,pack_size,lead_time_days,primary,supplier_part_number\nA-{_tag},TST,{Oem},10,5,28,true,SP-1\n");
        await ImportAsync("supplier-prices", $"supplier_code,brand_code,oem_part_number,valid_from,unit_price,currency_code\nA-{_tag},TST,{Oem},{Today},7.50,EUR\n");

        foreach (var route in new[] { "supplier-parts", "supplier-prices" })
        {
            var export = await GetTextAsync($"/api/v1/procurement/{route}/csv");
            var mine = string.Join('\n', export.Split('\n').Where((l, i) => i == 0 || l.Contains(_tag, StringComparison.Ordinal)));
            var result = await ImportAsync(route, mine + "\n");
            (result.Created, result.Updated, result.Errors.Count).ShouldBe((0, 0, 0), route);
            result.Unchanged.ShouldBe(1, route);
        }
    }

    private async Task<List<SupplierPriceDto>> PricesAsync()
    {
        var offer = (await GetAsync<List<SupplierPartDto>>($"/api/v1/procurement/parts/{_partId}/suppliers")).Single();
        return await GetAsync<List<SupplierPriceDto>>($"/api/v1/procurement/supplier-parts/{offer.Id}/prices");
    }

    private async Task<CatalogImportResult> ImportAsync(string route, string csv, bool dryRun = false, TestUser? user = null)
    {
        using var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(Encoding.UTF8.GetBytes(csv));
        file.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        content.Add(file, "file", "import.csv");
        using var response = await SendAsync(HttpMethod.Post, $"/api/v1/procurement/{route}/csv?dryRun={(dryRun ? "true" : "false")}", content, user);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<CatalogImportResult>(Ct))!;
    }

    private async Task<T> GetAsync<T>(string path)
    {
        using var response = await SendAsync(HttpMethod.Get, path, null);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private async Task<string> GetTextAsync(string path)
    {
        using var response = await SendAsync(HttpMethod.Get, path, null);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        return (await response.Content.ReadAsStringAsync(Ct)).Replace("\r\n", "\n", StringComparison.Ordinal).TrimStart('﻿');
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, HttpContent? content, TestUser? user = null)
    {
        using var browser = _host.NewBrowser();
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative)) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _host.Token((user ?? Admin).Principal()));
        var response = await browser.Client.SendAsync(request, Ct);
        await response.Content.LoadIntoBufferAsync(Ct);
        return response;
    }
}
