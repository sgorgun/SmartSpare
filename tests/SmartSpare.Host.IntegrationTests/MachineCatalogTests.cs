using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Npgsql;
using SmartSpare.ApiContracts;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Fleet;
using SmartSpare.Host.IntegrationTests.Support;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// Machines on the shared catalogue mechanism (PR 7l2b; STAGE_7_PLAN 3.5; ADR 0025 amendment of 29 November 2026): the
/// name comes from the model and the year, the fleet label is optional, unique per customer and searched; an inactive
/// machine takes readings and stays on the due list, flagged; archiving decommissions, restoring makes active, and a
/// machine with open service orders cannot be decommissioned. Single host, PostgreSQL 17 and the T001 demo data.
/// </summary>
[Trait("Category", "Integration")]
[Collection(DemoDatabaseGroup.Name)]
public sealed class MachineCatalogTests(DemoDatabaseFixture database) : IAsyncLifetime
{
    private static readonly TestUser Engineer = TestUser.Create("machine.engineer", [AppRoles.ServiceEngineer]);

    private readonly string _vin = "TM" + Convert.ToHexString(RandomNumberGenerator.GetBytes(5));

    private readonly string _label = "Combine #" + RandomNumberGenerator.GetInt32(100, 1000);

    private HostFactory _host = null!;
    private int _model;
    private string _modelName = null!;
    private long _customer;
    private short _condition;
    private short _hub;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };
        _model = await database.ScalarAsync<int>("SELECT min(model_id) FROM fleet.maintenance_plan WHERE is_active");
        _modelName = await database.ScalarAsync<string>($"SELECT model_name FROM fleet.machine_model WHERE id = {_model}");
        _customer = await database.ScalarAsync<long>("SELECT min(id) FROM fleet.customer WHERE NOT is_archived");
        _condition = await database.ScalarAsync<short>("SELECT min(id) FROM ref.operating_condition");
        _hub = await database.ScalarAsync<short>("SELECT min(id) FROM inventory.warehouse WHERE NOT is_archived");
    }

    public async ValueTask DisposeAsync()
    {
        await ExecuteAsync(
            $"""
            DELETE FROM fleet.service_order_line WHERE service_order_id IN (SELECT so.id FROM fleet.service_order so JOIN fleet.machine m ON m.id = so.machine_id WHERE m.vin = '{_vin}');
            DELETE FROM fleet.service_order WHERE machine_id IN (SELECT id FROM fleet.machine WHERE vin = '{_vin}');
            DELETE FROM fleet.engine_hours_reading WHERE machine_id IN (SELECT id FROM fleet.machine WHERE vin = '{_vin}');
            DELETE FROM fleet.machine WHERE vin = '{_vin}';
            """);
        await _host.DisposeAsync();
    }

    [Fact]
    public async Task A_registered_machine_is_named_after_its_model_and_year_and_found_by_its_label()
    {
        var created = await CreateAsync();
        created.Name.ShouldBe($"{_modelName} (2021)");
        created.FleetLabel.ShouldBe(_label);
        created.Status.ShouldBe(MachineStatuses.Active);

        var list = await GetAsync<PagedResponse<MachineSummary>>($"/api/v1/fleet/machines?search={Uri.EscapeDataString(_label)}");
        list.Items.ShouldHaveSingleItem().DisplayName.ShouldBe(_label);
        var card = await GetAsync<MachineDetails>($"/api/v1/fleet/machines/{created.Id}");
        card.Record!.Version.ShouldBe(created.Version);

        using var twin = await SendAsync(HttpMethod.Post, "/api/v1/fleet/machines", Write() with { Code = _vin[..^1] + "Z" });
        twin.StatusCode.ShouldBe(HttpStatusCode.Conflict, "the fleet label is unique per customer");

        using var vin = await SendAsync(HttpMethod.Put, $"/api/v1/fleet/machines/{created.Id}", Write() with { Code = "OTHERVIN123" }, created.Version);
        (await Problem.ReadAsync(vin)).Code.ShouldBe("Catalog.CodeImmutable");
    }

    [Fact]
    public async Task An_inactive_machine_takes_readings_and_stays_on_the_due_list_flagged()
    {
        var created = await CreateAsync();
        using (var inactive = await SendAsync(HttpMethod.Put, $"/api/v1/fleet/machines/{created.Id}", Write() with { Status = MachineStatuses.Inactive }, created.Version))
        {
            inactive.StatusCode.ShouldBe(HttpStatusCode.OK, await inactive.Content.ReadAsStringAsync(Ct));
        }

        // 0 h a hundred days ago, then just past the shortest effective interval now: the plan is overdue.
        var interval = await database.ScalarAsync<decimal>(
            $"SELECT min(round(mp.interval_hours * oc.interval_factor, 1)) FROM fleet.maintenance_plan mp, ref.operating_condition oc WHERE mp.model_id = {_model} AND mp.is_active AND oc.id = {_condition}");
        using (var first = await SendAsync(HttpMethod.Post, $"/api/v1/fleet/machines/{created.Id}/readings", new RecordReadingRequest(0m, DateTimeOffset.UtcNow.AddDays(-100))))
        {
            first.StatusCode.ShouldBe(HttpStatusCode.Created, await first.Content.ReadAsStringAsync(Ct));
        }

        using var reading = await SendAsync(HttpMethod.Post, $"/api/v1/fleet/machines/{created.Id}/readings", new RecordReadingRequest(interval + 1));
        reading.StatusCode.ShouldBe(HttpStatusCode.Created, await reading.Content.ReadAsStringAsync(Ct));
        (await reading.Content.ReadFromJsonAsync<RecordReadingResponse>(Ct))!.DraftedOrders.ShouldNotBeEmpty("an inactive machine's reading drafts as usual");

        // Every page of the hub's due list: other tests keep adding machines to the shared hubs (STAGE_8_PLAN 12.1 F8).
        var rows = await DueRowsAsync(created.Id);
        rows.ShouldNotBeEmpty("an idle machine's maintenance is still computed");
        rows.ShouldAllBe(r => r.MachineInactive);
    }

    [Fact]
    public async Task Archiving_decommissions_restoring_activates_and_open_orders_block_it()
    {
        var created = await CreateAsync();

        using var archive = await SendAsync(HttpMethod.Post, $"/api/v1/fleet/machines/{created.Id}/archive", null, created.Version);
        archive.StatusCode.ShouldBe(HttpStatusCode.OK, await archive.Content.ReadAsStringAsync(Ct));
        var archived = (await archive.Content.ReadFromJsonAsync<MachineDto>(Ct))!;
        archived.Status.ShouldBe(MachineStatuses.Decommissioned);

        using var refused = await SendAsync(HttpMethod.Post, $"/api/v1/fleet/machines/{created.Id}/readings", new RecordReadingRequest(10m));
        (await Problem.ReadAsync(refused)).Code.ShouldBe("SS102");

        using var restore = await SendAsync(HttpMethod.Post, $"/api/v1/fleet/machines/{created.Id}/restore", null, archived.Version);
        var restored = (await restore.Content.ReadFromJsonAsync<MachineDto>(Ct))!;
        restored.Status.ShouldBe(MachineStatuses.Active);

        var busy = await database.ScalarAsync<long>("SELECT machine_id FROM fleet.service_order WHERE status IN ('draft', 'parts_reserved', 'in_progress') LIMIT 1");
        var version = await database.ScalarAsync<long>($"SELECT xmin::text::bigint FROM fleet.machine WHERE id = {busy}");
        using var blocked = await SendAsync(HttpMethod.Post, $"/api/v1/fleet/machines/{busy}/archive", null, version.ToString(System.Globalization.CultureInfo.InvariantCulture));
        blocked.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await blocked.Content.ReadAsStringAsync(Ct)).ShouldContain("open service order(s)");
    }

    private MachineWrite Write() => new(_vin, _model, _customer, _condition, _hub, 2021, null, MachineStatuses.Active, _label);

    private async Task<MachineDto> CreateAsync()
    {
        using var created = await SendAsync(HttpMethod.Post, "/api/v1/fleet/machines", Write());
        created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Ct));
        return (await created.Content.ReadFromJsonAsync<MachineDto>(Ct))!;
    }

    /// <summary>The due rows of one machine, read from every page of its hub's due list.</summary>
    private async Task<List<DueMaintenanceRow>> DueRowsAsync(long machineId)
    {
        var rows = new List<DueMaintenanceRow>();
        for (var page = 1; ; page++)
        {
            var due = await GetAsync<PagedResponse<DueMaintenanceRow>>($"/api/v1/fleet/maintenance/due?warehouseId={_hub}&horizonDays=365&page={page}&pageSize=100");
            rows.AddRange(due.Items.Where(r => r.MachineId == machineId));
            if (page * due.PageSize >= due.TotalCount || due.Items.Count == 0)
            {
                return rows;
            }
        }
    }

    private async Task<T> GetAsync<T>(string path)
    {
        using var response = await SendAsync(HttpMethod.Get, path, null);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body, string? version = null)
    {
        using var browser = _host.NewBrowser();
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative)) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _host.Token(Engineer.Principal()));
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
