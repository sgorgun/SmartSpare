using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Npgsql;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Fleet;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// Service works on the shared catalogue mechanism (PR 7m1; STAGE_7_PLAN 3.5): service engineers and administrators
/// maintain a work with its whole standard kit, every role reads them; an inactive part cannot join a kit and a model
/// with active works cannot be archived, in the API and the database; the CSV names models, brands and kit parts by code.
/// Single host, PostgreSQL 17 and the T001 demo data.
/// </summary>
[Trait("Category", "Integration")]
[Collection(DemoDatabaseGroup.Name)]
public sealed class ServiceWorkCatalogTests(DemoDatabaseFixture database) : IAsyncLifetime
{
    private const string Route = "/api/v1/fleet/service-works";
    private const long InactivePart = 999_032_003;

    private static readonly TestUser Engineer = TestUser.Create("work.engineer", [AppRoles.ServiceEngineer]);
    private static readonly TestUser Keeper = TestUser.Create("work.keeper", [AppRoles.WarehouseKeeper]);

    private readonly string _code = "T-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(4));

    private HostFactory _host = null!;
    private long _oilFilter;
    private long _engineOil;
    private long _fuelFilter;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };
        _oilFilter = await PartAsync("0011534571");
        _engineOil = await PartAsync("0001970050");
        _fuelFilter = await PartAsync("0011534580");
        await ExecuteAsync(
            $"""
            INSERT INTO fleet.part_snapshot (part_id, brand_code, oem_part_number, description, unit_of_measure, is_active, source_occurred_at)
            VALUES ({InactivePart}, 'CLAAS', 'T-INACTIVE', 'Inactive part', 'PCS', false, now()) ON CONFLICT DO NOTHING
            """);
    }

    public async ValueTask DisposeAsync()
    {
        await ExecuteAsync(
            $"""
            DELETE FROM fleet.service_work WHERE code LIKE '{_code}%';
            DELETE FROM fleet.machine_model WHERE code = '{_code}';
            DELETE FROM fleet.part_snapshot WHERE part_id = {InactivePart};
            """);
        await _host.DisposeAsync();
    }

    [Fact]
    public async Task A_service_engineer_maintains_a_work_with_its_kit_and_every_role_reads_it()
    {
        var created = await CreateAsync(Write());
        created.Code.ShouldBe(_code);
        created.Kit.ShouldBe([new ServiceWorkPartDto(Math.Min(_oilFilter, _engineOil), Qty(Math.Min(_oilFilter, _engineOil))),
                              new ServiceWorkPartDto(Math.Max(_oilFilter, _engineOil), Qty(Math.Max(_oilFilter, _engineOil)))], "ordered by part id");

        // The write carries the whole kit: the oil filter stays with a new quantity, the oil goes, the fuel filter joins.
        var kit = new[] { new ServiceWorkPartDto(_oilFilter, 2), new ServiceWorkPartDto(_fuelFilter, 1) };
        using var changed = await SendAsync(HttpMethod.Put, $"{Route}/{created.Id}", Write() with { NormHours = 2.25m, Kit = kit }, Engineer, created.Version);
        changed.StatusCode.ShouldBe(HttpStatusCode.OK, await changed.Content.ReadAsStringAsync(Ct));
        var current = (await changed.Content.ReadFromJsonAsync<ServiceWorkDto>(Ct))!;
        current.NormHours.ShouldBe(2.25m);
        current.Kit.OrderBy(l => l.PartId).ShouldBe(kit.OrderBy(l => l.PartId));

        using var read = await SendAsync(HttpMethod.Get, $"{Route}/{created.Id}", null, Keeper);
        read.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await read.Content.ReadFromJsonAsync<ServiceWorkDto>(Ct))!.Kit.Count.ShouldBe(2);
        using var create = await SendAsync(HttpMethod.Post, Route, Write() with { Code = _code + "K" }, Keeper);
        create.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using var archive = await SendAsync(HttpMethod.Post, $"{Route}/{created.Id}/archive", null, Engineer, current.Version);
        archive.StatusCode.ShouldBe(HttpStatusCode.OK, await archive.Content.ReadAsStringAsync(Ct));
    }

    [Fact]
    public async Task An_inactive_part_cannot_join_a_kit()
    {
        using var create = await SendAsync(HttpMethod.Post, Route, Write() with { Kit = [new ServiceWorkPartDto(InactivePart, 1)] }, Engineer);

        create.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, await create.Content.ReadAsStringAsync(Ct));
        (await Problem.ReadAsync(create)).Code.ShouldBe("SS500");
    }

    [Fact]
    public async Task A_model_with_an_active_work_cannot_be_archived()
    {
        var brand = await database.ScalarAsync<short>("SELECT id FROM catalog.brand WHERE code = 'CLAAS'");
        var type = await database.ScalarAsync<short>("SELECT min(id) FROM ref.machine_type");
        using var model = await SendAsync(HttpMethod.Post, "/api/v1/fleet/machine-models", new MachineModelWrite(_code, $"Model {_code}", brand, type), Engineer);
        model.StatusCode.ShouldBe(HttpStatusCode.Created, await model.Content.ReadAsStringAsync(Ct));
        var created = (await model.Content.ReadFromJsonAsync<MachineModelDto>(Ct))!;
        await CreateAsync(Write() with { ModelId = created.Id, BrandId = null });

        using var archive = await SendAsync(HttpMethod.Post, $"/api/v1/fleet/machine-models/{created.Id}/archive", null, Engineer, created.Version);

        archive.StatusCode.ShouldBe(HttpStatusCode.Conflict, await archive.Content.ReadAsStringAsync(Ct));
        (await Problem.ReadAsync(archive)).Code.ShouldBe("SS501");
        (await archive.Content.ReadAsStringAsync(Ct)).ShouldContain("active service work(s)");
    }

    [Fact]
    public async Task The_csv_names_brands_and_kit_parts_by_code_and_a_dry_run_reads_them_back()
    {
        using var export = await SendAsync(HttpMethod.Get, $"{Route}/csv", null, Keeper);
        export.StatusCode.ShouldBe(HttpStatusCode.OK);
        var csv = await export.Content.ReadAsStringAsync(Ct);
        csv.ShouldStartWith("code,name,norm_hours,model_code,brand_code,kit");
        var demo = csv.Split('\n').Select(l => l.TrimEnd('\r')).Single(l => l.StartsWith("CL-ENG-OIL,", StringComparison.Ordinal));
        demo.ShouldContain(",1.75,,CLAAS,", Case.Sensitive, "no model, the brand by its code");
        demo.ShouldContain("CLAAS/0011534571*1", Case.Sensitive);
        demo.ShouldContain("CLAAS/0001970050*18", Case.Sensitive);

        var file = $"code,name,norm_hours,model_code,brand_code,kit\n{_code},Imported work,1.5,,CLAAS,CLAAS/0011534571*1; CLAAS/0001970050*18\n"
                   + $"{_code}X,Broken work,1.5,,NOPE,CLAAS/UNKNOWN*1\n";
        var result = await ImportAsync(file);

        result.DryRun.ShouldBeTrue();
        result.Created.ShouldBe(1);
        result.Errors.Select(e => (e.Line, e.Column, e.Code)).ShouldBe([(3, "brand_code", "UNKNOWN_REF"), (3, "kit", "UNKNOWN_REF")]);
    }

    /// <summary>Owner decision of 30 November 2026 (ADR 0025 amendment): a converted work of an unknown plan kind is marked for review until it is saved.</summary>
    [Fact]
    public async Task A_converted_work_of_an_unknown_plan_kind_is_marked_until_someone_saves_it()
    {
        var plan = await database.ScalarAsync<int>(
            $"""
            INSERT INTO fleet.maintenance_plan (model_id, interval_hours, name)
            SELECT id, 7000 + (abs(hashtext('{_code}')) % 2000), 'Inspection {_code}' FROM fleet.machine_model WHERE code = 'CL-LEX-8700' RETURNING id
            """);
        await ExecuteAsync($"INSERT INTO fleet.maintenance_plan_part (maintenance_plan_id, part_id, quantity) VALUES ({plan}, {_oilFilter}, 1)");
        var id = await database.ScalarAsync<int>($"SELECT id FROM fleet.service_work WHERE code = 'PLAN-{plan}'");

        using var read = await SendAsync(HttpMethod.Get, $"{Route}/{id}", null, Engineer);
        var marked = (await read.Content.ReadFromJsonAsync<ServiceWorkDto>(Ct))!;
        (marked.NormHoursReview, marked.NormHours, marked.Name).ShouldBe((true, 1.00m, $"Inspection {_code}"));

        var confirm = new ServiceWorkWrite(marked.Code, marked.Name, marked.NormHours, marked.ModelId, marked.BrandId, marked.Kit);
        using var saved = await SendAsync(HttpMethod.Put, $"{Route}/{id}", confirm, Engineer, marked.Version);

        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
        (await saved.Content.ReadFromJsonAsync<ServiceWorkDto>(Ct))!.NormHoursReview.ShouldBeFalse("saving the same value confirms it");
        await ExecuteAsync($"DELETE FROM fleet.maintenance_plan WHERE id = {plan}; DELETE FROM fleet.service_work WHERE id = {id};");
    }

    private decimal Qty(long part) => part == _oilFilter ? 1 : 18;

    private ServiceWorkWrite Write() => new(_code, $"Work {_code}", 1.75m, null, null,
        [new ServiceWorkPartDto(_oilFilter, 1), new ServiceWorkPartDto(_engineOil, 18)]);

    private Task<long> PartAsync(string oem) =>
        database.ScalarAsync<long>($"SELECT part_id FROM fleet.part_snapshot WHERE brand_code = 'CLAAS' AND oem_part_number = '{oem}'");

    private async Task<ServiceWorkDto> CreateAsync(ServiceWorkWrite write)
    {
        using var created = await SendAsync(HttpMethod.Post, Route, write, Engineer);
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        return (await created.Content.ReadFromJsonAsync<ServiceWorkDto>(Ct))!;
    }

    private async Task<CatalogImportResult> ImportAsync(string csv)
    {
        using var browser = _host.NewBrowser();
        using var content = new MultipartFormDataContent
        {
            { new ByteArrayContent(Encoding.UTF8.GetBytes(csv)) { Headers = { ContentType = new MediaTypeHeaderValue("text/csv") } }, "file", "service-works.csv" },
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"{Route}/csv?dryRun=true", UriKind.Relative)) { Content = content };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _host.Token(Engineer.Principal()));
        using var response = await browser.Client.SendAsync(request, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<CatalogImportResult>(Ct))!;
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
