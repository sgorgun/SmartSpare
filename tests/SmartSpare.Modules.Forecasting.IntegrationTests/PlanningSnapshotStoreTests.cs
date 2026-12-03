using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Time.Testing;
using SmartSpare.Infrastructure.Messaging.Outbox;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Contracts;
using SmartSpare.Modules.Forecasting.Domain.Planning;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// The planning snapshot on PostgreSQL (STAGE_8_PLAN 2.2, PR 8g1a2): the request with its expected hubs and its event in one
/// transaction, completion when every hub answered, the timeout with the missing hubs named, and a late answer left out.
/// </summary>
[Trait("Category", "Integration")]
[Collection(ForecastingDatabaseGroup.Name)]
public sealed class PlanningSnapshotStoreTests(ForecastingDatabaseFixture database)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_snapshot_completes_when_every_active_hub_answered_and_keeps_the_positions()
    {
        await HubsAsync();
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.Zero));
        await using var context = database.CreateContext();
        var store = Store(context, time);

        var id = await store.RequestAsync(time.GetUtcNow(), 12, isBacktest: false, Ct);

        var snapshot = await context.Set<PlanningSnapshot>().AsNoTracking().SingleAsync(s => s.Id == id, Ct);
        snapshot.ExpectedHubs.ShouldContain((short)-41);
        snapshot.ExpectedHubs.ShouldNotContain((short)-43, "an archived hub is not asked");
        var type = IntegrationEventSerializer.TypeName(typeof(PlanningSnapshotRequested));
        var requests = await context.Set<OutboxMessage>().AsNoTracking().Where(m => m.Type == type).Select(m => m.Payload).ToListAsync(Ct);
        requests.Select(p => IntegrationEventSerializer.Deserialize(type, p)).OfType<PlanningSnapshotRequested>()
            .ShouldContain(r => r.SnapshotId == id && !r.IsBacktest && r.HorizonWeeks == 12, "the request is in the outbox with the snapshot's id");

        foreach (var hub in snapshot.ExpectedHubs.Where(h => h != -41))
        {
            (await AnswerAsync(id, hub)).ShouldBeTrue();
            (await MaintenanceAsync(id, hub)).ShouldBeTrue();
        }

        (await store.RefreshAsync(id, Ct)).Status.ShouldBe(SnapshotStatus.Awaiting);
        (await AnswerAsync(id, -41, marked: true)).ShouldBeTrue();
        (await AnswerAsync(id, -41, marked: true)).ShouldBeTrue("a repeated answer replaces the hub's lines");
        (await store.RefreshAsync(id, Ct)).Missing.ShouldBe([new MissingAnswer(-41, SnapshotSource.Maintenance)], "a run waits for Fleet too");
        (await MaintenanceAsync(id, -41)).ShouldBeTrue();
        time.Advance(TimeSpan.FromSeconds(3));

        (await store.RefreshAsync(id, Ct)).Status.ShouldBe(SnapshotStatus.Complete);
        var stored = await context.Set<PlanningSnapshot>().AsNoTracking().SingleAsync(s => s.Id == id, Ct);
        (stored.Status, stored.FinishedAt, stored.Missing).ShouldBe((PlanningSnapshotStatuses.Complete, (DateTimeOffset?)time.GetUtcNow(), (string?)null));
        var lines = await context.Set<SnapshotStockInput>().AsNoTracking().Where(l => l.SnapshotId == id && l.WarehouseId == -41).ToListAsync(Ct);
        lines.ShouldHaveSingleItem().ShouldSatisfyAllConditions(
            l => l.AvailableQty.ShouldBe(11),
            l => l.SafetyStockQty.ShouldBe(6),
            l => l.LevelsSetByPlanner.ShouldBeTrue(),
            l => l.LevelsSetBy.ShouldBe("Rasa K."));
        var maintenance = await context.Set<SnapshotMaintenanceInput>().AsNoTracking().Where(l => l.SnapshotId == id && l.WarehouseId == -41).ToListAsync(Ct);
        maintenance.ShouldHaveSingleItem().ShouldSatisfyAllConditions(
            l => (l.Quantity, l.UncalibratedQty, l.AttachRate).ShouldBe((3m, 6m, 0.5m)),
            l => l.WeekStart.ShouldBe(new DateOnly(2026, 12, 7)),
            l => l.MachineModelIds.ShouldBe([12, 14]));
    }

    [Fact]
    public async Task A_backtest_snapshot_waits_for_the_maintenance_answers_only()
    {
        await HubsAsync();
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 3, 11, 0, 0, TimeSpan.Zero));
        await using var context = database.CreateContext();
        var store = Store(context, time);
        var id = await store.RequestAsync(new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero), 12, isBacktest: true, Ct);
        foreach (var hub in (await context.Set<PlanningSnapshot>().AsNoTracking().SingleAsync(s => s.Id == id, Ct)).ExpectedHubs)
        {
            await MaintenanceAsync(id, hub);
        }

        (await store.RefreshAsync(id, Ct)).Status.ShouldBe(SnapshotStatus.Complete, "Inventory does not answer a backtest snapshot");
    }

    [Fact]
    public async Task A_snapshot_times_out_after_ten_minutes_naming_the_missing_hubs_and_a_late_answer_is_left_out()
    {
        await HubsAsync();
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero));
        await using var context = database.CreateContext();
        var store = Store(context, time);
        var id = await store.RequestAsync(time.GetUtcNow(), 12, isBacktest: false, Ct);
        var expected = (await context.Set<PlanningSnapshot>().AsNoTracking().SingleAsync(s => s.Id == id, Ct)).ExpectedHubs;
        foreach (var hub in expected.Where(h => h != -42))
        {
            await AnswerAsync(id, hub);
            await MaintenanceAsync(id, hub);
        }

        time.Advance(SnapshotCompleteness.Timeout - TimeSpan.FromSeconds(1));
        (await store.RefreshAsync(id, Ct)).Status.ShouldBe(SnapshotStatus.Awaiting);
        time.Advance(TimeSpan.FromSeconds(1));
        var progress = await store.RefreshAsync(id, Ct);

        progress.Status.ShouldBe(SnapshotStatus.TimedOut);
        progress.Missing.ShouldBe([new MissingAnswer(-42, SnapshotSource.Stock), new MissingAnswer(-42, SnapshotSource.Maintenance)]);
        (await context.Set<PlanningSnapshot>().AsNoTracking().SingleAsync(s => s.Id == id, Ct)).Missing.ShouldBe("T42 (stock), T42 (maintenance)");
        (await AnswerAsync(id, -42)).ShouldBeFalse("an answer after the timeout changes nothing");
        (await MaintenanceAsync(id, -42)).ShouldBeFalse();
        (await AnswerAsync(-1, -42)).ShouldBeFalse("nor does one for an unknown snapshot");
    }

    private static PlanningSnapshotStore Store(ForecastingDbContext context, TimeProvider time) =>
        new(context, new EfUnitOfWork<ForecastingDbContext>(context), time);

    private Task HubsAsync() =>
        database.ExecuteAsync(
            "SELECT forecast.apply_warehouses(now(), ARRAY[-41, -42, -43]::smallint[], ARRAY['T41', 'T42', 'T43'], ARRAY['Hub 41', 'Hub 42', 'Hub 43'], "
            + "ARRAY[false, false, false], ARRAY[false, false, true])");

    private Task<bool> MaintenanceAsync(long snapshot, short hub) =>
        database.ScalarAsync<bool>(string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"""
            SELECT forecast.apply_maintenance_demand({snapshot}, {hub}::smallint, now(), ARRAY[1042]::bigint[], ARRAY['2026-12-07']::date[],
                   ARRAY[3]::numeric[], ARRAY[6]::numeric[], ARRAY[0.5]::numeric[], ARRAY['projected'], ARRAY[2], ARRAY['12,14'])
            """));

    private Task<bool> AnswerAsync(long snapshot, short hub, bool marked = false) =>
        database.ScalarAsync<bool>(string.Create(
            System.Globalization.CultureInfo.InvariantCulture,
            $"""
            SELECT forecast.apply_stock_positions({snapshot}, {hub}::smallint, now(), ARRAY[1042]::bigint[], ARRAY[11]::numeric[], ARRAY[4]::numeric[],
                   ARRAY[6]::numeric[], ARRAY[30]::numeric[], ARRAY[{(marked ? "true" : "false")}], ARRAY[{(marked ? "'Rasa K.'" : "NULL")}]::text[],
                   ARRAY[{(marked ? "now()" : "NULL")}]::timestamptz[])
            """));
}
