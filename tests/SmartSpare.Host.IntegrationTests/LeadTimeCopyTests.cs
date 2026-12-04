using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Npgsql;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Procurement;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// Lead times reach Forecasting as copies (PR 7k3c2, ADR 0030 decision 4): making a part supplier primary, changing its
/// lead time and archiving it update <c>forecast.primary_supplier_copy</c>; changing the default lead time updates
/// <c>forecast.lead_time_default_copy</c>. Single host (in-process transport) and PostgreSQL 17.
/// </summary>
[Trait("Category", "Integration")]
[Collection(IdentityDatabaseGroup3.Name)]
public sealed class LeadTimeCopyTests(IdentityDatabaseFixture database) : IAsyncLifetime
{
    private static readonly TestUser Admin = TestUser.Create("leadtime.admin", [AppRoles.Administrator]);

    private readonly string _tag = new([.. RandomNumberGenerator.GetBytes(6).Select(b => (char)('A' + (b % 26)))]);

    private readonly long _partId = 920_000_000L + RandomNumberGenerator.GetInt32(1_000_000, 9_000_000);

    private HostFactory _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };
        await database.ExecuteAsync(
            """
            INSERT INTO procurement.part_snapshot (part_id, brand_code, oem_part_number, description, is_active, source_occurred_at)
            VALUES (@part, 'TST', 'L-' || @tag, 'Test part', true, now());
            INSERT INTO procurement.supplier (code, name, country_code, default_lead_time_days) VALUES ('L-' || @tag, 'Lead ' || @tag, 'DE', 20);
            """,
            ("part", _partId), ("tag", _tag));
    }

    public async ValueTask DisposeAsync()
    {
        await database.ExecuteAsync(
            """
            DELETE FROM procurement.supplier_part WHERE part_id = @part;
            DELETE FROM procurement.supplier WHERE code = 'L-' || @tag;
            DELETE FROM procurement.part_snapshot WHERE part_id = @part;
            DELETE FROM procurement.outbox_message WHERE processed_at IS NULL AND type LIKE '%PrimarySupplierChanged,%' AND payload::text LIKE '%' || @part || '%';
            DELETE FROM forecast.primary_supplier_copy WHERE part_id = @part;
            UPDATE procurement.lead_time_policy SET default_lead_time_days = 30;
            """,
            ("part", _partId), ("tag", _tag));
        await _host.DisposeAsync();
    }

    [Fact]
    public async Task The_primary_supplier_and_its_lead_time_follow_every_change()
    {
        var supplierId = await database.ScalarAsync<int>("SELECT id FROM procurement.supplier WHERE code = 'L-' || @tag", ("tag", _tag));
        using var offered = await SendAsync(HttpMethod.Post, $"/api/v1/procurement/suppliers/{supplierId}/parts", new SupplierPartCreate(_partId, null, 1, 1, 21, true));
        offered.StatusCode.ShouldBe(HttpStatusCode.Created, await offered.Content.ReadAsStringAsync(Ct));
        var offer = (await offered.Content.ReadFromJsonAsync<SupplierPartDto>(Ct))!;
        await EventuallyAsync(async () => await CopyAsync() == (supplierId, (short?)21));
        (await database.ScalarAsync<bool>(
                "SELECT moq = 1 AND pack_size = 1 AND unit_price IS NULL FROM forecast.primary_supplier_copy WHERE part_id = @part", ("part", _partId)))
            .ShouldBeTrue("the order terms travel with the primary (PR 8c2b); no price is in effect yet");

        using var changed = await SendAsync(HttpMethod.Put, $"/api/v1/procurement/supplier-parts/{offer.Id}", new SupplierPartChange(null, 1, 1, 35), offer.Version);
        changed.StatusCode.ShouldBe(HttpStatusCode.OK, await changed.Content.ReadAsStringAsync(Ct));
        offer = (await changed.Content.ReadFromJsonAsync<SupplierPartDto>(Ct))!;
        await EventuallyAsync(async () => await CopyAsync() == (supplierId, (short?)35));

        using var archived = await SendAsync(HttpMethod.Post, $"/api/v1/procurement/supplier-parts/{offer.Id}/archive", null, offer.Version);
        archived.StatusCode.ShouldBe(HttpStatusCode.OK, await archived.Content.ReadAsStringAsync(Ct));
        await EventuallyAsync(async () => await CopyAsync() == (null, null));
    }

    [Fact]
    public async Task The_default_lead_time_reaches_forecasting()
    {
        using var read = await SendAsync(HttpMethod.Get, "/api/v1/procurement/lead-time-policy", null);
        var policy = (await read.Content.ReadFromJsonAsync<LeadTimePolicyDto>(Ct))!;

        using var refused = await SendAsync(HttpMethod.Put, "/api/v1/procurement/lead-time-policy", new LeadTimePolicyWrite(400), policy.Version);
        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var changed = await SendAsync(HttpMethod.Put, "/api/v1/procurement/lead-time-policy", new LeadTimePolicyWrite(45), policy.Version);
        changed.StatusCode.ShouldBe(HttpStatusCode.OK, await changed.Content.ReadAsStringAsync(Ct));
        (await changed.Content.ReadFromJsonAsync<LeadTimePolicyDto>(Ct))!.DefaultLeadTimeDays.ShouldBe((short)45);

        await EventuallyAsync(async () =>
            await database.ScalarAsync<short?>("SELECT default_lead_time_days FROM forecast.lead_time_default_copy WHERE id = 1") == 45);
    }

    private async Task<(int? Supplier, short? LeadTime)> CopyAsync()
    {
        await using var connection = new NpgsqlConnection(database.MigratorConnectionString);
        await connection.OpenAsync(Ct);
        await using var read = new NpgsqlCommand("SELECT supplier_id, lead_time_days FROM forecast.primary_supplier_copy WHERE part_id = @part", connection);
        read.Parameters.AddWithValue("part", _partId);
        await using var reader = await read.ExecuteReaderAsync(Ct);
        return await reader.ReadAsync(Ct)
            ? (reader.IsDBNull(0) ? null : reader.GetInt32(0), reader.IsDBNull(1) ? null : reader.GetInt16(1))
            : (-1, null);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body, string? version = null)
    {
        using var browser = _host.NewBrowser();
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative)) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _host.Token(Admin.Principal()));
        if (version is not null)
        {
            request.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{version}\""));
        }

        var response = await browser.Client.SendAsync(request, Ct);
        await response.Content.LoadIntoBufferAsync(Ct);
        return response;
    }

    /// <summary>The single host delivers through the outbox dispatcher's polling interval; waits up to 30 s.</summary>
    private static async Task EventuallyAsync(Func<Task<bool>> condition)
    {
        for (var attempt = 0; attempt < 60; attempt++)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(500, Ct);
        }

        (await condition()).ShouldBeTrue("the event reached Forecasting's copy within 30 s");
    }
}
