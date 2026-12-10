using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartSpare.Infrastructure.Caching;
using SmartSpare.Infrastructure.Messaging.Outbox;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;
using SmartSpare.Modules.Inventory.Contracts;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Messaging;

/// <summary>
/// Keeps <c>forecast.demand_key_copy</c> in step with the catalogue's demand keys (PR 8c2a, ADR 0034 decision 1, ADR 0027
/// decision 5). Runs with the inbox row in Forecasting's transaction; <c>forecast.apply_demand_keys</c>, the copy's only
/// write path, replaces the set only with a newer revision, so a redelivered or late event never undoes newer state.
/// </summary>
[IntegrationEventConsumer(Name)]
internal sealed class PartDemandKeysConsumer(ForecastingDbContext db) : IIntegrationEventConsumer<PartDemandKeysChanged>
{
    public const string Name = "forecasting.demand-key-copy";

    public Task Handle(PartDemandKeysChanged integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var keys = integrationEvent.Keys;
        return db.Database.ExecuteSqlRawAsync(
            "SELECT forecast.apply_demand_keys(@revision, @parts, @current, @groups, @factors)",
            [
                new NpgsqlParameter<long>("revision", integrationEvent.Revision),
                new NpgsqlParameter<long[]>("parts", [.. keys.Select(k => k.PartId)]),
                new NpgsqlParameter<long[]>("current", [.. keys.Select(k => k.CurrentPartId)]),
                new NpgsqlParameter<long[]>("groups", [.. keys.Select(k => k.GroupId)]),
                new NpgsqlParameter<decimal[]>("factors", [.. keys.Select(k => k.Factor)]),
            ],
            cancellationToken);
    }
}

/// <summary>
/// Keeps <c>forecast.part_snapshot</c> in step with Inventory's catalogue (PR 8c2a, MODULE_MAPPING X17): the brand id scopes
/// decisions, the codes and description explain them. <c>forecast.apply_parts</c>, the copy's only write path, keeps the
/// newer event per part; an older message without a brand id or category keeps the one already copied.
/// </summary>
[IntegrationEventConsumer(Name)]
internal sealed class PartCatalogCopyConsumer(ForecastingDbContext db, ReadCache cache) : IIntegrationEventConsumer<PartCatalogChanged>
{
    public const string Name = "forecasting.part-snapshot";

    public async Task Handle(PartCatalogChanged integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var parts = integrationEvent.Parts;
        if (parts.Count == 0)
        {
            return;
        }

        await db.Database.ExecuteSqlRawAsync(
                "SELECT forecast.apply_parts(@occurred_at, @ids, @brand_ids, @brands, @oems, @descriptions, @units, @active, @categories)",
                [
                    new NpgsqlParameter<DateTimeOffset>("occurred_at", integrationEvent.OccurredAt),
                    new NpgsqlParameter<long[]>("ids", [.. parts.Select(p => p.PartId)]),
                    new NpgsqlParameter<short?[]>("brand_ids", [.. parts.Select(p => p.BrandId)]),
                    new NpgsqlParameter<string[]>("brands", [.. parts.Select(p => p.BrandCode)]),
                    new NpgsqlParameter<string[]>("oems", [.. parts.Select(p => p.OemPartNumber)]),
                    new NpgsqlParameter<string[]>("descriptions", [.. parts.Select(p => p.Description)]),
                    new NpgsqlParameter<string[]>("units", [.. parts.Select(p => p.UnitOfMeasure)]),
                    new NpgsqlParameter<bool[]>("active", [.. parts.Select(p => p.IsActive)]),
                    new NpgsqlParameter<string?[]>("categories", [.. parts.Select(p => p.CategoryCode)]),
                ],
                cancellationToken).ConfigureAwait(false);

        // The model screen's series lists show part numbers from this copy (ADR 0036: invalidation through the event).
        await cache.InvalidateAsync(ModelSeriesQueryHandler.CacheTag, cancellationToken).ConfigureAwait(false);
    }
}
