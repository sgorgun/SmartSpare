using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Npgsql;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Fleet;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// Machine models on the shared catalogue mechanism (PR 7l2a; STAGE_7_PLAN 3.5): service engineers and administrators
/// maintain them, every role reads them; an archived brand cannot be chosen and a model that machines use cannot be
/// archived, in the API and the database. Single host, PostgreSQL 17 and the T001 demo data.
/// </summary>
[Trait("Category", "Integration")]
[Collection(DemoDatabaseGroup.Name)]
public sealed class MachineModelCatalogTests(DemoDatabaseFixture database) : IAsyncLifetime
{
    private const short ArchivedBrand = 32002;

    private static readonly TestUser Engineer = TestUser.Create("model.engineer", [AppRoles.ServiceEngineer]);
    private static readonly TestUser Keeper = TestUser.Create("model.keeper", [AppRoles.WarehouseKeeper]);

    private readonly string _code = "T-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(4));

    private HostFactory _host = null!;
    private short _brand;
    private short _type;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };
        _brand = await database.ScalarAsync<short>("SELECT id FROM catalog.brand WHERE code = 'CLAAS'");
        _type = await database.ScalarAsync<short>("SELECT min(id) FROM ref.machine_type");
        await ExecuteAsync(
            $"INSERT INTO fleet.brand_snapshot (brand_id, code, name, is_archived, source_occurred_at) VALUES ({ArchivedBrand}, 'TARCB', 'Archived', true, now()) ON CONFLICT DO NOTHING");
    }

    public async ValueTask DisposeAsync()
    {
        await ExecuteAsync($"DELETE FROM fleet.machine_model WHERE code = '{_code}'; DELETE FROM fleet.brand_snapshot WHERE brand_id = {ArchivedBrand};");
        await _host.DisposeAsync();
    }

    [Fact]
    public async Task A_service_engineer_maintains_machine_models_and_every_role_reads_them()
    {
        var created = await CreateAsync();
        created.Code.ShouldBe(_code);

        using var changed = await SendAsync(HttpMethod.Put, $"/api/v1/fleet/machine-models/{created.Id}", Write() with { Name = $"Renamed {_code}" }, Engineer, created.Version);
        changed.StatusCode.ShouldBe(HttpStatusCode.OK, await changed.Content.ReadAsStringAsync(Ct));
        var current = (await changed.Content.ReadFromJsonAsync<MachineModelDto>(Ct))!;

        using var read = await SendAsync(HttpMethod.Get, $"/api/v1/fleet/machine-models/{created.Id}", null, Keeper);
        read.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var create = await SendAsync(HttpMethod.Post, "/api/v1/fleet/machine-models", Write(), Keeper);
        create.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using var archive = await SendAsync(HttpMethod.Post, $"/api/v1/fleet/machine-models/{created.Id}/archive", null, Engineer, current.Version);
        archive.StatusCode.ShouldBe(HttpStatusCode.OK, await archive.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task An_archived_brand_cannot_be_chosen()
    {
        using var create = await SendAsync(HttpMethod.Post, "/api/v1/fleet/machine-models", Write() with { BrandId = ArchivedBrand }, Engineer);

        create.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, await create.Content.ReadAsStringAsync(Ct));
        (await Problem.ReadAsync(create)).Code.ShouldBe("SS500");
    }

    [Fact]
    public async Task A_model_that_machines_use_cannot_be_archived()
    {
        var used = await database.ScalarAsync<int>("SELECT model_id FROM fleet.machine WHERE status <> 'decommissioned' LIMIT 1");
        var version = await database.ScalarAsync<long>($"SELECT xmin::text::bigint FROM fleet.machine_model WHERE id = {used}");

        using var archive = await SendAsync(HttpMethod.Post, $"/api/v1/fleet/machine-models/{used}/archive", null, Engineer, version.ToString(System.Globalization.CultureInfo.InvariantCulture));

        archive.StatusCode.ShouldBe(HttpStatusCode.Conflict, await archive.Content.ReadAsStringAsync(Ct));
        (await Problem.ReadAsync(archive)).Code.ShouldBe("SS501");
        (await archive.Content.ReadAsStringAsync(Ct)).ShouldContain("machine(s) in use");
    }

    private MachineModelWrite Write() => new(_code, $"Model {_code}", _brand, _type);

    private async Task<MachineModelDto> CreateAsync()
    {
        using var created = await SendAsync(HttpMethod.Post, "/api/v1/fleet/machine-models", Write(), Engineer);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        return (await created.Content.ReadFromJsonAsync<MachineModelDto>(Ct))!;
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
