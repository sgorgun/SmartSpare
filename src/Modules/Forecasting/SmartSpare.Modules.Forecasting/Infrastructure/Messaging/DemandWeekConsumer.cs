using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartSpare.Infrastructure.Messaging.Outbox;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.Modules.Inventory.Contracts;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Messaging;

/// <summary>
/// Keeps <c>forecast.demand_week_copy</c> in step with Inventory's demand (PR 8c1, ADR 0034 decision 1). Runs with the inbox
/// row in Forecasting's transaction; <c>forecast.apply_demand_week</c>, the copy's only write path, replaces the hub x week
/// only with a newer revision, so a redelivered or late event never undoes newer state.
/// </summary>
[IntegrationEventConsumer(Name)]
internal sealed class DemandWeekChangedConsumer(ForecastingDbContext db) : IIntegrationEventConsumer<DemandWeekChanged>
{
    public const string Name = "forecasting.demand-week-copy";

    public Task Handle(DemandWeekChanged integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var lines = integrationEvent.Lines;
        return db.Database.ExecuteSqlRawAsync(
            "SELECT forecast.apply_demand_week(@warehouse, @week, @revision, @parts, @sale, @repair, @planned)",
            [
                new NpgsqlParameter<short>("warehouse", integrationEvent.WarehouseId),
                new NpgsqlParameter<DateOnly>("week", integrationEvent.WeekStart),
                new NpgsqlParameter<long>("revision", integrationEvent.Revision),
                new NpgsqlParameter<long[]>("parts", [.. lines.Select(l => l.PartId)]),
                new NpgsqlParameter<decimal[]>("sale", [.. lines.Select(l => l.SaleQty)]),
                new NpgsqlParameter<decimal[]>("repair", [.. lines.Select(l => l.RepairQty)]),
                new NpgsqlParameter<decimal[]>("planned", [.. lines.Select(l => l.PlannedKitQty)]),
            ],
            cancellationToken);
    }
}
