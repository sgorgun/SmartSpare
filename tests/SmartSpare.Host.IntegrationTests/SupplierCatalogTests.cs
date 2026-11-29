using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using Npgsql;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Procurement;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// Suppliers on the shared catalogue mechanism and their contact persons (PR 7k2, ADR 0030 decisions 5 to 7): only the
/// Administrator maintains suppliers by default, and the database checks the same permissions; archiving is refused with
/// the reasons of <c>procurement.supplier_archive_reasons</c>, in the API and the database; contacts are personal data,
/// never in the audit trail, and anonymising erases them for good. Single host and PostgreSQL 17.
/// </summary>
[Trait("Category", "Integration")]
[Collection(IdentityDatabaseGroup.Name)]
public sealed class SupplierCatalogTests(IdentityDatabaseFixture database) : IAsyncLifetime
{
    private static readonly TestUser Admin = TestUser.Create("supcat.admin", [AppRoles.Administrator]);
    private static readonly TestUser Planner = TestUser.Create("supcat.planner", [AppRoles.InventoryPlanner]);
    private static readonly TestUser Keeper = TestUser.Create("supcat.keeper", [AppRoles.WarehouseKeeper]);

    private readonly string _code = "T-" + new string([.. RandomNumberGenerator.GetBytes(6).Select(b => (char)('A' + (b % 26)))]);

    private readonly long _partId = -RandomNumberGenerator.GetInt32(100_000, 1_000_000);

    private HostFactory _host = null!;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        await database.ExecuteAsync(
            """
            DELETE FROM procurement.purchase_order WHERE supplier_id IN (SELECT id FROM procurement.supplier WHERE code = @code);
            DELETE FROM procurement.supplier_part WHERE supplier_id IN (SELECT id FROM procurement.supplier WHERE code = @code);
            DELETE FROM procurement.supplier_contact WHERE supplier_id IN (SELECT id FROM procurement.supplier WHERE code = @code);
            DELETE FROM procurement.part_snapshot WHERE part_id = @part;
            DELETE FROM procurement.supplier WHERE code = @code;
            """,
            ("code", _code), ("part", _partId));
        await _host.DisposeAsync();
    }

    [Fact]
    public async Task An_administrator_creates_changes_archives_and_restores_a_supplier()
    {
        var created = await CreateAsync();
        created.CurrencyCode.ShouldBe("PLN");

        using var changed = await SendAsync(HttpMethod.Put, $"/api/v1/procurement/suppliers/{created.Id}",
            Write() with { Name = $"Renamed {_code}", DefaultLeadTimeDays = 14 }, Admin, created.Version);
        changed.StatusCode.ShouldBe(HttpStatusCode.OK, await changed.Content.ReadAsStringAsync(Ct));
        var current = (await changed.Content.ReadFromJsonAsync<SupplierDto>(Ct))!;
        current.DefaultLeadTimeDays.ShouldBe((short)14);

        using (var archive = await SendAsync(HttpMethod.Post, $"/api/v1/procurement/suppliers/{current.Id}/archive", null, Admin, current.Version))
        {
            archive.StatusCode.ShouldBe(HttpStatusCode.OK, await archive.Content.ReadAsStringAsync(Ct));
            current = (await archive.Content.ReadFromJsonAsync<SupplierDto>(Ct))!;
        }

        current.IsArchived.ShouldBeTrue();
        using var restore = await SendAsync(HttpMethod.Post, $"/api/v1/procurement/suppliers/{current.Id}/restore", null, Admin, current.Version);
        restore.StatusCode.ShouldBe(HttpStatusCode.OK, await restore.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task Whoever_creates_purchase_orders_does_not_maintain_suppliers_but_reads_them()
    {
        var created = await CreateAsync();

        using var refused = await SendAsync(HttpMethod.Post, "/api/v1/procurement/suppliers", Write() with { Code = _code + "X" }, Planner);
        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var read = await SendAsync(HttpMethod.Get, $"/api/v1/procurement/suppliers/{created.Id}", null, Planner);
        read.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task An_unknown_currency_is_refused()
    {
        using var refused = await SendAsync(HttpMethod.Post, "/api/v1/procurement/suppliers", Write() with { CurrencyCode = "XQZ" }, Admin);

        refused.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, await refused.Content.ReadAsStringAsync(Ct));
        (await Problem.ReadAsync(refused)).Code.ShouldBe("Database.ForeignKeyViolation");
    }

    [Fact]
    public async Task Archiving_lists_every_reason_in_the_API_and_the_database_refuses_the_same()
    {
        var created = await CreateAsync();
        await database.ExecuteAsync(
            """
            INSERT INTO procurement.purchase_order (supplier_id, warehouse_id, created_by, currency_code)
            SELECT @id, min(w.id), '00000000-0000-4000-8000-000000000002', 'PLN' FROM inventory.warehouse w;
            INSERT INTO procurement.part_snapshot (part_id, brand_code, oem_part_number, description, is_active, source_occurred_at)
            VALUES (@part, 'TST', 'T-1', 'Test part', true, now());
            INSERT INTO procurement.supplier_part (supplier_id, part_id, supplier_part_number, moq, pack_size, lead_time_days, is_preferred)
            VALUES (@id, @part, 'T-1', 1, 1, 10, true);
            """,
            ("id", created.Id), ("part", _partId));

        using (var archive = await SendAsync(HttpMethod.Post, $"/api/v1/procurement/suppliers/{created.Id}/archive", null, Admin, created.Version))
        {
            archive.StatusCode.ShouldBe(HttpStatusCode.Conflict, await archive.Content.ReadAsStringAsync(Ct));
            var problem = JsonDocument.Parse(await archive.Content.ReadAsStringAsync(Ct)).RootElement;
            problem.GetProperty("code").GetString().ShouldBe("SS501");
            problem.GetProperty("reasons").EnumerateArray().Select(r => r.GetString()).ShouldBe(
                ["1 open purchase order(s)", "the primary supplier of 1 active part(s); choose another primary supplier first"]);
        }

        await using var connection = new NpgsqlConnection(database.ApiConnectionString);
        await connection.OpenAsync(Ct);
        // Even a session holding the archive permission is refused, for the same reasons (#232: no permission, no write).
        await using (var session = new NpgsqlCommand(
            "SELECT set_config('app.user_id', '00000000-0000-4000-8000-000000000002', false), set_config('app.user_permissions', 'Procurement.Supplier.Archive', false)", connection))
        {
            await session.ExecuteNonQueryAsync(Ct);
        }

        await using var direct = new NpgsqlCommand("UPDATE procurement.supplier SET is_archived = true, archived_at = now() WHERE id = @id", connection);
        direct.Parameters.AddWithValue("id", created.Id);
        var refused = await Should.ThrowAsync<PostgresException>(() => direct.ExecuteNonQueryAsync(Ct));
        refused.SqlState.ShouldBe("SS501");
        refused.MessageText.ShouldContain("1 open purchase order(s); the primary supplier of 1 active part(s)");
    }

    /// <summary>Plan 14.7: without Procurement.Supplier.ViewPersonalData a contact shows initials and nothing else.</summary>
    [Fact]
    public async Task A_contact_is_masked_without_the_personal_data_permission()
    {
        var supplier = await CreateAsync();
        using (var added = await SendAsync(HttpMethod.Post, $"/api/v1/procurement/suppliers/{supplier.Id}/contacts",
                   new SupplierContactWrite("Jana Testerova", "Buyer", "jana.testerova@supplier.example", "+420 600 000 000", "Prefers e-mail"), Admin))
        {
            added.StatusCode.ShouldBe(HttpStatusCode.Created, await added.Content.ReadAsStringAsync(Ct));
        }

        using (var adminRead = await SendAsync(HttpMethod.Get, $"/api/v1/procurement/suppliers/{supplier.Id}/contacts", null, Admin))
        {
            adminRead.StatusCode.ShouldBe(HttpStatusCode.OK, "the contact list answers (it failed with 500 before: an ordering EF could not translate)");
        }

        using var keeperRead = await SendAsync(HttpMethod.Get, $"/api/v1/procurement/suppliers/{supplier.Id}/contacts", null, Keeper);
        keeperRead.StatusCode.ShouldBe(HttpStatusCode.OK, await keeperRead.Content.ReadAsStringAsync(Ct));
        var masked = (await keeperRead.Content.ReadFromJsonAsync<List<SupplierContactDto>>(Ct))!.ShouldHaveSingleItem();
        (masked.FullName, masked.JobTitle, masked.Email, masked.Phone, masked.Note, masked.Masked).ShouldBe(("J. T.", null, null, null, null, true));

        using var plannerRead = await SendAsync(HttpMethod.Get, $"/api/v1/procurement/suppliers/{supplier.Id}/contacts", null, Planner);
        var full = (await plannerRead.Content.ReadFromJsonAsync<List<SupplierContactDto>>(Ct))!.ShouldHaveSingleItem();
        (full.FullName, full.Email, full.Masked).ShouldBe(("Jana Testerova", "jana.testerova@supplier.example", false), "a buyer contacts suppliers");
    }

    [Fact]
    public async Task A_contact_is_kept_out_of_the_audit_trail_and_anonymising_erases_it_for_good()
    {
        var supplier = await CreateAsync();
        using var added = await SendAsync(HttpMethod.Post, $"/api/v1/procurement/suppliers/{supplier.Id}/contacts",
            new SupplierContactWrite("Jana Testerova", "Buyer", "jana.testerova@supplier.example", "+420 600 000 000", "Prefers e-mail"), Admin);
        added.StatusCode.ShouldBe(HttpStatusCode.Created, await added.Content.ReadAsStringAsync(Ct));
        var contact = (await added.Content.ReadFromJsonAsync<SupplierContactDto>(Ct))!;

        using var anonymised = await SendAsync(HttpMethod.Post, $"/api/v1/procurement/suppliers/{supplier.Id}/contacts/{contact.Id}/anonymise", null, Admin);
        anonymised.StatusCode.ShouldBe(HttpStatusCode.OK, await anonymised.Content.ReadAsStringAsync(Ct));
        var erased = (await anonymised.Content.ReadFromJsonAsync<SupplierContactDto>(Ct))!;
        erased.FullName.ShouldBe("Anonymised Contact");
        (erased.JobTitle, erased.Email, erased.Phone, erased.Note).ShouldBe((null, null, null, null));
        erased.AnonymisedAt.ShouldNotBeNull();

        using var changed = await SendAsync(HttpMethod.Put, $"/api/v1/procurement/suppliers/{supplier.Id}/contacts/{contact.Id}",
            new SupplierContactWrite("Jana Testerova", null, null, null, null), Admin, erased.Version);
        changed.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, await changed.Content.ReadAsStringAsync(Ct));
        (await Problem.ReadAsync(changed)).Code.ShouldBe("Procurement.ContactAnonymised");

        await using var connection = new NpgsqlConnection(database.MigratorConnectionString);
        await connection.OpenAsync(Ct);
        await using var audit = new NpgsqlCommand(
            "SELECT count(*) FROM audit.audit_log WHERE table_name = 'procurement.supplier_contact' AND record_id = @id "
            + "AND (coalesce(new_values::text, '') || coalesce(old_values::text, '')) LIKE '%Testerova%'", connection);
        audit.Parameters.AddWithValue("id", contact.Id.ToString(System.Globalization.CultureInfo.InvariantCulture));
        ((long)(await audit.ExecuteScalarAsync(Ct))!).ShouldBe(0);
    }

    private SupplierWrite Write() => new(_code, $"Supplier {_code}", "PL", "orders@test-supplier.example", 21, "PLN");

    private async Task<SupplierDto> CreateAsync()
    {
        using var created = await SendAsync(HttpMethod.Post, "/api/v1/procurement/suppliers", Write(), Admin);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        return (await created.Content.ReadFromJsonAsync<SupplierDto>(Ct))!;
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
