using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartSpare.Infrastructure.Caching;
using SmartSpare.Infrastructure.Messaging.Outbox;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;
using SmartSpare.Modules.Inventory.Contracts;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Messaging;

/// <summary>
/// Keeps <c>forecast.warehouse_copy</c> and <c>forecast.route_copy</c> in step with Inventory's network (PR 8c2b, ADR 0034,
/// MODULE_MAPPING X17). Runs with the inbox row in Forecasting's transaction: <c>forecast.apply_warehouses</c> first (newest
/// event per warehouse wins), then <c>forecast.apply_routes</c> for each warehouse whose routes the event states (newer than
/// the routes copied); an event without routes leaves them as they are.
/// </summary>
[IntegrationEventConsumer(Name)]
internal sealed class WarehouseCopyConsumer(ForecastingDbContext db, ReadCache cache) : IIntegrationEventConsumer<WarehouseCatalogChanged>
{
    public const string Name = "forecasting.warehouse-copy";

    public async Task Handle(WarehouseCatalogChanged integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var warehouses = integrationEvent.Warehouses;
        if (warehouses.Count == 0)
        {
            return;
        }

        await db.Database.ExecuteSqlRawAsync(
            "SELECT forecast.apply_warehouses(@occurred_at, @ids, @codes, @names, @central, @archived)",
            [
                new NpgsqlParameter<DateTimeOffset>("occurred_at", integrationEvent.OccurredAt),
                new NpgsqlParameter<short[]>("ids", [.. warehouses.Select(w => w.WarehouseId)]),
                new NpgsqlParameter<string[]>("codes", [.. warehouses.Select(w => w.Code)]),
                new NpgsqlParameter<string[]>("names", [.. warehouses.Select(w => w.Name)]),
                new NpgsqlParameter<bool[]>("central", [.. warehouses.Select(w => w.IsCentralHub)]),
                new NpgsqlParameter<bool[]>("archived", [.. warehouses.Select(w => w.IsArchived)]),
            ],
            cancellationToken).ConfigureAwait(false);

        foreach (var warehouse in warehouses.Where(w => w.Routes is not null).OrderBy(w => w.WarehouseId))
        {
            var routes = warehouse.Routes!;
            await db.Database.ExecuteSqlRawAsync(
                "SELECT forecast.apply_routes(@occurred_at, @from, @to, @distance, @transit, @cost)",
                [
                    new NpgsqlParameter<DateTimeOffset>("occurred_at", integrationEvent.OccurredAt),
                    new NpgsqlParameter<short>("from", warehouse.WarehouseId),
                    new NpgsqlParameter<short[]>("to", [.. routes.Select(r => r.ToWarehouseId)]),
                    new NpgsqlParameter<decimal[]>("distance", [.. routes.Select(r => r.DistanceKm)]),
                    new NpgsqlParameter<decimal[]>("transit", [.. routes.Select(r => r.TransitHours)]),
                    new NpgsqlParameter<decimal[]>("cost", [.. routes.Select(r => r.TransportCostEur)]),
                ],
                cancellationToken).ConfigureAwait(false);
        }

        // The model screen's series lists show hub codes from this copy (ADR 0036: invalidation through the event).
        await cache.InvalidateAsync(ModelSeriesQueryHandler.CacheTag, cancellationToken).ConfigureAwait(false);
    }
}
