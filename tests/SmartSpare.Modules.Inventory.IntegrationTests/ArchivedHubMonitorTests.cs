using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SmartSpare.Modules.Inventory.Infrastructure.Monitoring;
using SmartSpare.Modules.Inventory.Infrastructure.Persistence;

namespace SmartSpare.Modules.Inventory;

/// <summary>
/// How the event-lag window of ADR 0029 is observed: the monitor counts <c>inventory.v_archived_hub_in_use</c> and
/// publishes it as the gauge <c>smartspare.inventory.archived_hubs_in_use</c>, which Grafana alerts on above zero.
/// </summary>
[Trait("Category", "Integration")]
[Collection(InventoryDatabaseGroup.Name)]
public sealed class ArchivedHubMonitorTests(InventoryDatabaseFixture database)
{
    [Fact]
    public async Task An_archived_hub_with_an_open_Fleet_record_shows_in_the_gauge()
    {
        var ct = TestContext.Current.CancellationToken;
        var services = new ServiceCollection().AddMetrics().AddScoped(_ => database.CreateContext()).BuildServiceProvider();
        await using var _ = services;
        using var monitor = new ArchivedHubMonitor(
            services.GetRequiredService<IServiceScopeFactory>(), services.GetRequiredService<IMeterFactory>(), TimeProvider.System,
            NullLogger<ArchivedHubMonitor>.Instance);

        await monitor.RefreshAsync(ct);
        var before = monitor.Count.ShouldNotBeNull();

        await database.ScalarAsync<int>(
            """
            WITH w AS (
                INSERT INTO inventory.warehouse (code, name, city, is_archived, archived_at) VALUES ('MONTEST', 'Monitor test hub', 'Test', true, now())
                RETURNING id)
            INSERT INTO inventory.fleet_hub_reference (record_kind, record_id, warehouse_id, is_open, source_occurred_at)
            SELECT 'machine', -9001, id, true, now() FROM w
            RETURNING 1
            """);
        await monitor.RefreshAsync(ct);

        monitor.Count.ShouldBe(before + 1);
        Observed(services.GetRequiredService<IMeterFactory>()).ShouldBe(before + 1);
    }

    [Fact]
    public async Task A_release_parked_for_an_archived_hub_shows_in_its_own_gauge()
    {
        // ADR 0029 amendment 4: the refusal is recorded, not raised, and counted for the alert ss-refused-expected-receipt.
        var ct = TestContext.Current.CancellationToken;
        var services = new ServiceCollection().AddMetrics().AddScoped(_ => database.CreateContext()).BuildServiceProvider();
        await using var _ = services;
        using var monitor = new ArchivedHubMonitor(
            services.GetRequiredService<IServiceScopeFactory>(), services.GetRequiredService<IMeterFactory>(), TimeProvider.System,
            NullLogger<ArchivedHubMonitor>.Instance);
        await monitor.RefreshAsync(ct);
        var before = monitor.Refused.ShouldNotBeNull();

        var applied = await database.ScalarAsync<bool>(
            """
            WITH w AS (
                INSERT INTO inventory.warehouse (code, name, city, is_archived, archived_at) VALUES ('REFTEST', 'Refusal test hub', 'Test', true, now())
                RETURNING id)
            SELECT inventory.apply_purchase_order_released(now(), -9002, 'PO-2099-009002', 1, w.id, current_date, 1,
                       ARRAY[-9002]::bigint[], ARRAY[(SELECT min(id) FROM catalog.part)], ARRAY[1]::numeric[])
            FROM w
            """);
        await monitor.RefreshAsync(ct);

        applied.ShouldBeFalse("nothing is expected at an archived hub");
        monitor.Refused.ShouldBe(before + 1);
        Observed(services.GetRequiredService<IMeterFactory>(), "smartspare.inventory.refused_expected_receipts").ShouldBe(before + 1);
    }

    private static long? Observed(IMeterFactory meters, string name = "smartspare.inventory.archived_hubs_in_use")
    {
        long? value = null;
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, l) =>
            {
                if (instrument.Meter.Name == ArchivedHubMonitor.MeterName && instrument.Name == name)
                {
                    l.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<long>((_, measurement, _, _) => value = measurement);
        listener.Start();
        listener.RecordObservableInstruments();
        GC.KeepAlive(meters);
        return value;
    }
}
