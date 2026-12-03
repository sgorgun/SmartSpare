using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using SmartSpare.Infrastructure.Messaging.Outbox;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.Modules.Inventory.Contracts;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Messaging;

/// <summary>
/// Stores Inventory's answer to a planning snapshot (STAGE_8_PLAN 2.2, PR 8g1a2) with <c>forecast.apply_stock_positions</c>,
/// the only write path of the stock input: it replaces the hub's lines of a snapshot that still waits and records the answer.
/// An answer for a snapshot that already finished (complete, or timed out) is a stale reading and is left out, logged.
/// </summary>
[IntegrationEventConsumer(Name)]
internal sealed partial class StockPositionsCapturedConsumer(ForecastingDbContext db, ILogger<StockPositionsCapturedConsumer> logger)
    : IIntegrationEventConsumer<StockPositionsCaptured>
{
    public const string Name = "forecasting.snapshot-stock";

    public async Task Handle(StockPositionsCaptured integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var lines = integrationEvent.Lines;
        var applied = await db.Database.SqlQueryRaw<bool>(
                """
                SELECT forecast.apply_stock_positions(@snapshot, @warehouse, @captured, @parts, @available, @in_transit, @safety, @max,
                                                      @marked, @set_by, @set_at) AS "Value"
                """,
                new NpgsqlParameter<long>("snapshot", integrationEvent.SnapshotId),
                new NpgsqlParameter<short>("warehouse", integrationEvent.WarehouseId),
                new NpgsqlParameter<DateTimeOffset>("captured", integrationEvent.CapturedAt),
                new NpgsqlParameter<long[]>("parts", [.. lines.Select(l => l.PartId)]),
                new NpgsqlParameter<decimal[]>("available", [.. lines.Select(l => l.Available)]),
                new NpgsqlParameter<decimal[]>("in_transit", [.. lines.Select(l => l.InTransit)]),
                new NpgsqlParameter<decimal[]>("safety", [.. lines.Select(l => l.SafetyStock)]),
                new NpgsqlParameter<decimal?[]>("max", [.. lines.Select(l => l.MaxStock)]),
                new NpgsqlParameter<bool[]>("marked", [.. lines.Select(l => l.LevelsSetByPlanner)]),
                new NpgsqlParameter<string?[]>("set_by", [.. lines.Select(l => l.LevelsSetBy)]),
                new NpgsqlParameter<DateTimeOffset?[]>("set_at", [.. lines.Select(l => l.LevelsSetAt)]))
            .SingleAsync(cancellationToken).ConfigureAwait(false);
        if (!applied)
        {
            LogLateAnswer(logger, integrationEvent.SnapshotId, integrationEvent.WarehouseId);
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Stock answer of hub {WarehouseId} for planning snapshot {SnapshotId} left out: the snapshot is unknown or no longer waits")]
    private static partial void LogLateAnswer(ILogger logger, long snapshotId, short warehouseId);
}
