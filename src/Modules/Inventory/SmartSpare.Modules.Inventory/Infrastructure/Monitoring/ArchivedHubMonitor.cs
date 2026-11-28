using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmartSpare.Modules.Inventory.Infrastructure.Persistence;

namespace SmartSpare.Modules.Inventory.Infrastructure.Monitoring;

/// <summary>
/// How the accepted event-lag window of ADR 0029 is observed: the number of rows of <c>inventory.v_archived_hub_in_use</c>
/// (archived warehouses that still have open Fleet service orders or active machines), refreshed every
/// <see cref="Interval"/> and published as the gauge <c>smartspare.inventory.archived_hubs_in_use</c> on the
/// <see cref="MeterName"/> meter. Grafana alerts when it is above zero (rule <c>ss-archived-hub-in-use</c>).
/// </summary>
internal sealed partial class ArchivedHubMonitor : BackgroundService
{
    /// <summary>The Inventory module's meter; ServiceDefaults exports it (<c>ServiceDefaultsExtensions.InventoryMeter</c>).</summary>
    public const string MeterName = "SmartSpare.Inventory";

    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _time;
    private readonly ILogger<ArchivedHubMonitor> _logger;
    private readonly Meter _meter;
    private long? _count;

    public ArchivedHubMonitor(IServiceScopeFactory scopes, IMeterFactory meterFactory, TimeProvider time, ILogger<ArchivedHubMonitor> logger)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);
        _scopes = scopes;
        _time = time;
        _logger = logger;
        _meter = meterFactory.Create(MeterName);
        _meter.CreateObservableGauge(
            "smartspare.inventory.archived_hubs_in_use",
            () => _count is { } count ? [new Measurement<long>(count)] : Array.Empty<Measurement<long>>(),
            unit: "{warehouse}",
            description: "Archived warehouses that still have open Fleet service orders or active machines (ADR 0029); expected 0.");
    }

    /// <summary>The last count; null before the first refresh or after a failed one.</summary>
    public long? Count => _count;

    /// <summary>Reads the view once; the background loop calls it every <see cref="Interval"/>.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<InventoryDbContext>();
            _count = await db.Database.SqlQueryRaw<long>("SELECT count(*) AS \"Value\" FROM inventory.v_archived_hub_in_use")
                .SingleAsync(cancellationToken).ConfigureAwait(false);
            if (_count > 0)
            {
                LogInUse(_count.Value);
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _count = null;
            LogFailed(ex);
        }
    }

    public override void Dispose()
    {
        _meter.Dispose();
        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, _time);
        do
        {
            await RefreshAsync(stoppingToken).ConfigureAwait(false);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "{Count} archived warehouse(s) still have open Fleet records (inventory.v_archived_hub_in_use, ADR 0029)")]
    private partial void LogInUse(long count);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not read inventory.v_archived_hub_in_use")]
    private partial void LogFailed(Exception exception);
}
