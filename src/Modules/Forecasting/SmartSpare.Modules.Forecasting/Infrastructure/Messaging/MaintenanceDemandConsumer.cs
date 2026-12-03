using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using SmartSpare.Infrastructure.Messaging.Outbox;
using SmartSpare.Modules.Fleet.Contracts;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Messaging;

/// <summary>
/// Stores Fleet's answer to a planning snapshot (STAGE_8_PLAN 2.3, PR 8g1b1) with <c>forecast.apply_maintenance_demand</c>, the
/// only write path of the maintenance input: it replaces the hub's lines of a snapshot that still waits and records the answer.
/// An answer for a snapshot that already finished is a stale reading and is left out, logged.
/// </summary>
[IntegrationEventConsumer(Name)]
internal sealed partial class MaintenanceDemandCapturedConsumer(ForecastingDbContext db, ILogger<MaintenanceDemandCapturedConsumer> logger)
    : IIntegrationEventConsumer<MaintenanceDemandCaptured>
{
    public const string Name = "forecasting.snapshot-maintenance";

    public async Task Handle(MaintenanceDemandCaptured integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var lines = integrationEvent.Lines;
        var applied = await db.Database.SqlQueryRaw<bool>(
                """
                SELECT forecast.apply_maintenance_demand(@snapshot, @warehouse, @captured, @parts, @weeks, @quantity, @uncalibrated, @rate,
                                                         @source, @machines, @models) AS "Value"
                """,
                new NpgsqlParameter<long>("snapshot", integrationEvent.SnapshotId),
                new NpgsqlParameter<short>("warehouse", integrationEvent.WarehouseId),
                new NpgsqlParameter<DateTimeOffset>("captured", integrationEvent.CapturedAt),
                new NpgsqlParameter<long[]>("parts", [.. lines.Select(l => l.PartId)]),
                new NpgsqlParameter<DateOnly[]>("weeks", [.. lines.Select(l => l.WeekStart)]),
                new NpgsqlParameter<decimal[]>("quantity", [.. lines.Select(l => l.Quantity)]),
                new NpgsqlParameter<decimal[]>("uncalibrated", [.. lines.Select(l => l.UncalibratedQuantity)]),
                new NpgsqlParameter<decimal[]>("rate", [.. lines.Select(l => l.AttachRate)]),
                new NpgsqlParameter<string[]>("source", [.. lines.Select(l => l.Source)]),
                new NpgsqlParameter<int[]>("machines", [.. lines.Select(l => l.MachineCount)]),
                new NpgsqlParameter<string[]>("models", [.. lines.Select(l => string.Join(',', l.MachineModelIds.Select(m => m.ToString(CultureInfo.InvariantCulture))))]))
            .SingleAsync(cancellationToken).ConfigureAwait(false);
        if (!applied)
        {
            LogLateAnswer(logger, integrationEvent.SnapshotId, integrationEvent.WarehouseId);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Maintenance answer of hub {WarehouseId} for planning snapshot {SnapshotId} left out: the snapshot is unknown or no longer waits")]
    private static partial void LogLateAnswer(ILogger logger, long snapshotId, short warehouseId);
}
