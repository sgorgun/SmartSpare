using SmartSpare.Infrastructure.MasterData;
using SmartSpare.Infrastructure.Messaging.Outbox;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Contracts;
using SmartSpare.Modules.Inventory.Contracts;
using SmartSpare.Modules.Inventory.Infrastructure.Persistence;
using SmartSpare.Modules.Inventory.Infrastructure.Queries;

namespace SmartSpare.Modules.Inventory.Features.Planning;

/// <summary>One stocked part of an active hub as the planning snapshot reads it (<see cref="StockSnapshotReader"/>).</summary>
internal sealed record StockSnapshotRow(
    short WarehouseId,
    long PartId,
    decimal Available,
    decimal InTransit,
    decimal SafetyStock,
    decimal? MaxStock,
    Guid? LevelsSetBy,
    DateTimeOffset? LevelsSetAt,
    string? LevelsSetByName);

/// <summary>
/// The answer to a planning snapshot (STAGE_8_PLAN 2.2, PR 8g1a2): one <see cref="StockPositionsCaptured"/> per active hub,
/// with every stocked part of the hub (none for a hub without stocked parts, so it still answers). A backtest snapshot asks
/// only for the maintenance projection of a past origin; today's stock says nothing about it, so it gets no answer.
/// </summary>
internal static class StockSnapshotAnswer
{
    /// <summary>The name shown for a planner the employee copy does not know (yet).</summary>
    public const string UnknownEmployee = "Unknown employee";

    public static IReadOnlyList<StockPositionsCaptured> Events(
        PlanningSnapshotRequested request, IReadOnlyList<short> activeHubs, IReadOnlyList<StockSnapshotRow> rows, DateTimeOffset capturedAt)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(activeHubs);
        ArgumentNullException.ThrowIfNull(rows);
        if (request.IsBacktest)
        {
            return [];
        }

        var byHub = rows.ToLookup(r => r.WarehouseId);
        return
        [
            .. activeHubs.Order().Select(hub => new StockPositionsCaptured(
                request.SnapshotId, hub, capturedAt, [.. byHub[hub].OrderBy(r => r.PartId).Select(Line)])),
        ];
    }

    private static StockPositionLine Line(StockSnapshotRow row)
    {
        var marked = row.LevelsSetBy is not null;
        string? name = null;
        if (marked)
        {
            name = row.LevelsSetByName is { } full ? RecordHistory.ShortName(full) : UnknownEmployee;
        }

        return new StockPositionLine(
            row.PartId, row.Available, row.InTransit, row.SafetyStock, row.MaxStock, marked, name, marked ? row.LevelsSetAt : null);
    }
}

/// <summary>
/// Answers <see cref="PlanningSnapshotRequested"/> (STAGE_8_PLAN 2.2, PR 8g1a2): reads the positions of every active hub and
/// writes one <see cref="StockPositionsCaptured"/> per hub to the outbox in the inbox's transaction. A redelivered request is
/// skipped by the inbox; a repeated answer replaces the hub's lines in Forecasting's snapshot, so it is harmless as well.
/// </summary>
[IntegrationEventConsumer(Name)]
internal sealed class CaptureStockPositionsConsumer(StockSnapshotReader reader, IUnitOfWork<InventoryDbContext> unitOfWork, TimeProvider time)
    : IIntegrationEventConsumer<PlanningSnapshotRequested>
{
    public const string Name = "inventory.planning-snapshot";

    public async Task Handle(PlanningSnapshotRequested integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        if (integrationEvent.IsBacktest)
        {
            return;
        }

        var hubs = await reader.ActiveHubsAsync(cancellationToken).ConfigureAwait(false);
        var rows = await reader.PositionsAsync(cancellationToken).ConfigureAwait(false);
        foreach (var answer in StockSnapshotAnswer.Events(integrationEvent, hubs, rows, time.GetUtcNow()))
        {
            unitOfWork.AddIntegrationEvent(answer);
        }
    }
}
