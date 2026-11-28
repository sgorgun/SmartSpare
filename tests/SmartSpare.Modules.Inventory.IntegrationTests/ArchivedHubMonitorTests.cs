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

    private static long? Observed(IMeterFactory meters)
    {
        long? value = null;
        using var listener = new MeterListener
        {
            InstrumentPublished = (instrument, l) =>
            {
                if (instrument.Meter.Name == ArchivedHubMonitor.MeterName && instrument.Name == "smartspare.inventory.archived_hubs_in_use")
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
