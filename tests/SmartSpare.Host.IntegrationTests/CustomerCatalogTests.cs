using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Npgsql;
using SmartSpare.ApiContracts;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Fleet;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// Customers on the shared catalogue mechanism (PR 7l1b; STAGE_7_PLAN 3.5 and 14.5): the name is personal data. Without
/// Fleet.Customer.ViewPersonalData it is masked in every response, the lookup and the CSV export, search ignores it and
/// no customer can be written; the audit trail, the history and every event leave it out, so anonymisation leaves
/// nothing behind. The Superadministrator has both personal-data permissions through "every permission". Single host,
/// PostgreSQL 17 and the T001 demo data.
/// </summary>
[Trait("Category", "Integration")]
[Collection(DemoDatabaseGroup.Name)]
public sealed class CustomerCatalogTests(DemoDatabaseFixture database) : IAsyncLifetime
{
    /// <summary>A role with View, Create, Edit and Archive but not ViewPersonalData (roles are data, ADR 0028).</summary>
    private const string EditorRole = "T_CUSTOMER_EDITOR";

    private static readonly TestUser Admin = TestUser.Create("cust.admin", [AppRoles.Administrator]);
    private static readonly TestUser Engineer = TestUser.Create("cust.engineer", [AppRoles.ServiceEngineer]);
    private static readonly TestUser Keeper = TestUser.Create("cust.keeper", [AppRoles.WarehouseKeeper]);
    private static readonly TestUser Editor = TestUser.Create("cust.editor", [EditorRole]);
    private static readonly TestUser Superadmin = TestUser.Create("cust.superadmin", [AppRoles.Superadministrator]);

    private readonly string _code = "CUST-" + RandomNumberGenerator.GetInt32(900_000, 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);

    private readonly string _name = "Testas Ūkininkas " + Convert.ToHexString(RandomNumberGenerator.GetBytes(3));

    private HostFactory _host = null!;
    private short _hub;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };
        _hub = await database.ScalarAsync<short>("SELECT min(id) FROM inventory.warehouse WHERE NOT is_archived");
        await ExecuteAsync(
            $"""
            INSERT INTO iam.role (code, name, description) VALUES ('{EditorRole}', 'Customer editor', 'Test role without the personal-data permission')
            ON CONFLICT (code) DO NOTHING;
            INSERT INTO iam.role_permission (role_id, permission)
            SELECT r.id, p FROM iam.role r, unnest(ARRAY['Fleet.Customer.View', 'Fleet.Customer.Create', 'Fleet.Customer.Edit', 'Fleet.Customer.Archive']) p
            WHERE r.code = '{EditorRole}' ON CONFLICT DO NOTHING;
            """);
    }

    public async ValueTask DisposeAsync()
    {
        await ExecuteAsync(
            $"""
            DELETE FROM fleet.machine WHERE vin LIKE 'TCUST%';
            DELETE FROM fleet.customer WHERE customer_code = '{_code}';
            DELETE FROM fleet.warehouse_snapshot WHERE warehouse_id = 32001;
            DELETE FROM iam.role_permission WHERE role_id IN (SELECT id FROM iam.role WHERE code = '{EditorRole}');
            DELETE FROM iam.role WHERE code = '{EditorRole}';
            """);
        await _host.DisposeAsync();
    }

    [Fact]
    public async Task A_service_engineer_maintains_customers_and_sees_their_names()
    {
        var created = await CreateAsync(Engineer);
        created.Name.ShouldBe(_name);
        created.NameMasked.ShouldBeFalse();
        created.Kind.ShouldBe(CustomerKinds.Individual);

        using var changed = await SendAsync(HttpMethod.Put, $"/api/v1/fleet/customers/{created.Id}", Write() with { FarmSizeHa = 99.5m }, Engineer, created.Version);
        changed.StatusCode.ShouldBe(HttpStatusCode.OK, await changed.Content.ReadAsStringAsync(Ct));
        var current = (await changed.Content.ReadFromJsonAsync<CustomerDto>(Ct))!;
        current.FarmSizeHa.ShouldBe(99.5m);

        using var code = await SendAsync(HttpMethod.Put, $"/api/v1/fleet/customers/{created.Id}", Write() with { Code = "CUST-000001" }, Admin, current.Version);
        code.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await Problem.ReadAsync(code)).Code.ShouldBe("Catalog.CodeImmutable");

        var found = await GetAsync<PagedResponse<CustomerDto>>($"/api/v1/fleet/customers?search={Uri.EscapeDataString(_name[..12])}", Engineer);
        found.Items.ShouldContain(c => c.Id == created.Id && c.Name == _name);
    }

    [Fact]
    public async Task Without_the_personal_data_permission_every_name_is_masked_and_cannot_be_searched()
    {
        var created = await CreateAsync(Admin);
        var masked = $"{_code} · T. Ū. {_name.Split(' ')[2][..1]}.";

        var detail = await GetAsync<CustomerDto>($"/api/v1/fleet/customers/{created.Id}", Keeper);
        detail.ShouldBe(created with { Name = masked, NameMasked = true });

        var byCode = await GetAsync<PagedResponse<CustomerDto>>($"/api/v1/fleet/customers?search={_code}&sort=name", Keeper);
        byCode.Items.ShouldHaveSingleItem().Name.ShouldBe(masked);
        (await GetAsync<PagedResponse<CustomerDto>>($"/api/v1/fleet/customers?search={Uri.EscapeDataString(_name)}", Keeper)).TotalCount
            .ShouldBe(0, "a masked name cannot be found out by searching for it");

        (await GetAsync<IReadOnlyList<CatalogLookupItem>>($"/api/v1/fleet/customers/lookup?search={_code}", Keeper))
            .ShouldHaveSingleItem().Name.ShouldBe(masked);

        using var export = await SendAsync(HttpMethod.Get, "/api/v1/fleet/customers/csv", null, Keeper);
        var csv = await export.Content.ReadAsStringAsync(Ct);
        csv.ShouldContain(_code);
        csv.ShouldNotContain(_name);
        csv.ShouldContain(masked);

        using var create = await SendAsync(HttpMethod.Post, "/api/v1/fleet/customers", Write(), Keeper);
        create.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    /// <summary>Plan 14.7: a company's name is not personal data; it is shown and searched as it is.</summary>
    [Fact]
    public async Task A_companys_name_is_not_masked_and_can_be_searched()
    {
        using var created = await SendAsync(HttpMethod.Post, "/api/v1/fleet/customers", Write() with { Kind = CustomerKinds.Company }, Admin);
        var company = (await created.Content.ReadFromJsonAsync<CustomerDto>(Ct))!;

        var detail = await GetAsync<CustomerDto>($"/api/v1/fleet/customers/{company.Id}", Keeper);
        detail.Name.ShouldBe(_name);
        detail.NameMasked.ShouldBeFalse();
        (await GetAsync<PagedResponse<CustomerDto>>($"/api/v1/fleet/customers?search={Uri.EscapeDataString(_name)}", Keeper)).Items
            .ShouldHaveSingleItem().Id.ShouldBe(company.Id);
    }

    /// <summary>Plan 14.7: the CSV names the regional hub by its code, which never changes.</summary>
    [Fact]
    public async Task The_csv_names_the_regional_hub_by_its_code()
    {
        var hubCode = await database.ScalarAsync<string>($"SELECT code FROM fleet.warehouse_snapshot WHERE warehouse_id = {_hub}");
        using var import = await ImportAsync($"code,name,kind,region_warehouse_code,farm_size_ha\n{_code},{_name},individual,{hubCode},12.5\n", Admin);
        import.StatusCode.ShouldBe(HttpStatusCode.OK, await import.Content.ReadAsStringAsync(Ct));
        (await import.Content.ReadFromJsonAsync<CatalogImportResult>(Ct))!.Created.ShouldBe(1);

        using var export = await SendAsync(HttpMethod.Get, "/api/v1/fleet/customers/csv", null, Admin);
        (await export.Content.ReadAsStringAsync(Ct)).ShouldContain($"{_code},{_name},individual,{hubCode},12.5");

        using var unknown = await ImportAsync($"code,name,kind,region_warehouse_code,farm_size_ha\nCUST-999998,X,company,NOPE,\n", Admin);
        (await unknown.Content.ReadFromJsonAsync<CatalogImportResult>(Ct))!.Errors.ShouldHaveSingleItem().Code.ShouldBe("UNKNOWN_REF");
    }

    [Fact]
    public async Task Writing_a_customer_needs_the_personal_data_permission_but_archiving_does_not()
    {
        var created = await CreateAsync(Admin);

        using var change = await SendAsync(HttpMethod.Put, $"/api/v1/fleet/customers/{created.Id}", Write(), Editor, created.Version);
        change.StatusCode.ShouldBe(HttpStatusCode.Forbidden, await change.Content.ReadAsStringAsync(Ct));
        (await Problem.ReadAsync(change)).Code.ShouldBe("Catalog.PersonalDataRequired");

        using var create = await SendAsync(HttpMethod.Post, "/api/v1/fleet/customers", Write(), Editor);
        (await Problem.ReadAsync(create)).Code.ShouldBe("Catalog.PersonalDataRequired");

        using var import = await ImportAsync($"code,name,kind,region_warehouse_code,farm_size_ha\n{_code},J. P.,individual,KLP,\n", Editor);
        import.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await Problem.ReadAsync(import)).Code.ShouldBe("Catalog.PersonalDataRequired");

        using var archive = await SendAsync(HttpMethod.Post, $"/api/v1/fleet/customers/{created.Id}/archive", null, Editor, created.Version);
        archive.StatusCode.ShouldBe(HttpStatusCode.OK, await archive.Content.ReadAsStringAsync(Ct));
        var archived = (await archive.Content.ReadFromJsonAsync<CustomerDto>(Ct))!;
        archived.IsArchived.ShouldBeTrue();
        archived.NameMasked.ShouldBeTrue();
        (await NameInDatabaseAsync(created.Id)).ShouldBe(_name, "archiving never touches the name");
    }

    [Fact]
    public async Task Anonymisation_erases_the_name_and_leaves_it_nowhere()
    {
        var created = await CreateAsync(Engineer);
        using (var changed = await SendAsync(HttpMethod.Put, $"/api/v1/fleet/customers/{created.Id}", Write() with { FarmSizeHa = 12.5m }, Engineer, created.Version))
        {
            changed.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        using (var refused = await SendAsync(HttpMethod.Post, $"/api/v1/fleet/customers/{created.Id}/anonymise", null, Engineer))
        {
            refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden, "only the Administrator anonymises by default");
        }

        using var anonymise = await SendAsync(HttpMethod.Post, $"/api/v1/fleet/customers/{created.Id}/anonymise", null, Admin);
        anonymise.StatusCode.ShouldBe(HttpStatusCode.OK, await anonymise.Content.ReadAsStringAsync(Ct));
        var anonymised = (await anonymise.Content.ReadFromJsonAsync<CustomerDto>(Ct))!;
        anonymised.Name.ShouldBe("Anonymised Customer");
        anonymised.AnonymisedAt.ShouldNotBeNull();

        using var again = await SendAsync(HttpMethod.Post, $"/api/v1/fleet/customers/{created.Id}/anonymise", null, Admin);
        again.StatusCode.ShouldBe(HttpStatusCode.OK, "anonymising twice changes nothing");

        using var change = await SendAsync(HttpMethod.Put, $"/api/v1/fleet/customers/{created.Id}", Write(), Admin, anonymised.Version);
        change.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await Problem.ReadAsync(change)).Code.ShouldBe("Fleet.CustomerAnonymised");

        var history = await GetAsync<PagedResponse<RecordHistoryEntry>>($"/api/v1/fleet/customers/{created.Id}/history", Admin);
        history.Items.Count.ShouldBeGreaterThanOrEqualTo(3, "created, changed and anonymised");
        history.Items.SelectMany(e => e.Changes).ShouldNotContain(c => c.From == _name || c.To == _name);
        (await database.ScalarAsync<long>(
            $"""
            SELECT (SELECT count(*) FROM audit.audit_log WHERE table_name = 'fleet.customer' AND record_id = '{created.Id}'
                      AND (old_values::text LIKE '%{_name}%' OR new_values::text LIKE '%{_name}%'))
                 + (SELECT count(*) FROM fleet.outbox_message WHERE payload::text LIKE '%{_name}%')
                 + (SELECT count(*) FROM inventory.outbox_message WHERE payload::text LIKE '%{_name}%')
                 + (SELECT count(*) FROM iam.outbox_message WHERE payload::text LIKE '%{_name}%')
            """)).ShouldBe(0L, "the name was never in the audit trail or an event");
        (await NameInDatabaseAsync(created.Id)).ShouldBe("Anonymised Customer");
    }

    [Fact]
    public async Task Only_a_private_farmers_data_is_anonymised()
    {
        using var created = await SendAsync(HttpMethod.Post, "/api/v1/fleet/customers", Write() with { Kind = CustomerKinds.Company }, Admin);
        var company = (await created.Content.ReadFromJsonAsync<CustomerDto>(Ct))!;

        using var anonymise = await SendAsync(HttpMethod.Post, $"/api/v1/fleet/customers/{company.Id}/anonymise", null, Admin);

        anonymise.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, await anonymise.Content.ReadAsStringAsync(Ct));
        (await Problem.ReadAsync(anonymise)).Code.ShouldBe("Fleet.CustomerNotIndividual");
        (await NameInDatabaseAsync(company.Id)).ShouldBe(_name);
    }

    [Fact]
    public async Task A_customer_with_active_machines_cannot_be_archived()
    {
        var created = await CreateAsync(Admin);
        await ExecuteAsync(
            $"""
            INSERT INTO fleet.machine (vin, model_id, customer_id, operating_condition_id, home_warehouse_id, manufacture_year)
            SELECT 'TCUST{created.Id % 10_000_000:D7}', (SELECT min(id) FROM fleet.machine_model), {created.Id},
                   (SELECT min(id) FROM ref.operating_condition), {_hub}, 2024
            """);

        using var archive = await SendAsync(HttpMethod.Post, $"/api/v1/fleet/customers/{created.Id}/archive", null, Admin, created.Version);

        archive.StatusCode.ShouldBe(HttpStatusCode.Conflict, await archive.Content.ReadAsStringAsync(Ct));
        var body = await archive.Content.ReadAsStringAsync(Ct);
        (await Problem.ReadAsync(archive)).Code.ShouldBe("SS501");
        body.ShouldContain("1 machine(s) in service");
    }

    [Fact]
    public async Task An_archived_regional_hub_cannot_be_chosen()
    {
        await ExecuteAsync(
            "INSERT INTO fleet.warehouse_snapshot (warehouse_id, code, name, is_central_hub, is_archived, source_occurred_at) VALUES (32001, 'TARC', 'Archived hub', false, true, now()) ON CONFLICT DO NOTHING");

        using var create = await SendAsync(HttpMethod.Post, "/api/v1/fleet/customers", Write() with { RegionWarehouseId = 32001 }, Admin);

        create.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, await create.Content.ReadAsStringAsync(Ct));
        (await Problem.ReadAsync(create)).Code.ShouldBe("SS500");
    }

    /// <summary>Plan 14.5: the Superadministrator holds every permission, the two personal-data ones included.</summary>
    [Fact]
    public async Task The_superadministrator_sees_names_and_anonymises_through_every_permission()
    {
        (await database.ScalarAsync<long>(
            """
            SELECT count(*) FROM iam.role_permission rp JOIN iam.role r ON r.id = rp.role_id
            WHERE r.code = 'SUPERADMINISTRATOR' AND rp.permission IN ('Fleet.Customer.ViewPersonalData', 'Fleet.Customer.Anonymise')
            """)).ShouldBe(2L);
        var created = await CreateAsync(Admin);

        (await GetAsync<CustomerDto>($"/api/v1/fleet/customers/{created.Id}", Superadmin)).Name.ShouldBe(_name);
        using var anonymise = await SendAsync(HttpMethod.Post, $"/api/v1/fleet/customers/{created.Id}/anonymise", null, Superadmin);
        anonymise.StatusCode.ShouldBe(HttpStatusCode.OK, await anonymise.Content.ReadAsStringAsync(Ct));
    }

    private CustomerWrite Write() => new(_code, _name, CustomerKinds.Individual, _hub, 420.5m);

    private async Task<CustomerDto> CreateAsync(TestUser user)
    {
        using var created = await SendAsync(HttpMethod.Post, "/api/v1/fleet/customers", Write(), user);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        return (await created.Content.ReadFromJsonAsync<CustomerDto>(Ct))!;
    }

    private async Task<string> NameInDatabaseAsync(long id) =>
        await database.ScalarAsync<string>($"SELECT name FROM fleet.customer WHERE id = {id}");

    private async Task<T> GetAsync<T>(string path, TestUser user)
    {
        using var response = await SendAsync(HttpMethod.Get, path, null, user);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private async Task<HttpResponseMessage> ImportAsync(string csv, TestUser user)
    {
        using var browser = _host.NewBrowser();
        using var form = new MultipartFormDataContent { { new StringContent(csv), "file", "customers.csv" } };
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri("/api/v1/fleet/customers/csv", UriKind.Relative)) { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _host.Token(user.Principal()));
        var response = await browser.Client.SendAsync(request, Ct);
        await response.Content.LoadIntoBufferAsync(Ct);
        return response;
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

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(database.MigratorConnectionString);
        await connection.OpenAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(Ct);
    }
}
