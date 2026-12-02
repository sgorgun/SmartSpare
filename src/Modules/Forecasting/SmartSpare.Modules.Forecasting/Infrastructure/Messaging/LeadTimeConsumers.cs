using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartSpare.Infrastructure.Messaging.Outbox;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.Modules.Procurement.Contracts;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Messaging;

/// <summary>
/// Keeps <c>forecast.primary_supplier_copy</c> in step with Procurement (ADR 0030 decision 4). Runs with the inbox row in
/// Forecasting's transaction; <c>forecast.apply_primary_suppliers</c>, the copy's only write path, keeps the newer event per part.
/// </summary>
[IntegrationEventConsumer(Name)]
internal sealed class PrimarySupplierChangedConsumer(ForecastingDbContext db) : IIntegrationEventConsumer<PrimarySupplierChanged>
{
    public const string Name = "forecasting.primary-supplier-copy";

    public Task Handle(PrimarySupplierChanged integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var parts = integrationEvent.Parts;
        return parts.Count == 0
            ? Task.CompletedTask
            : db.Database.ExecuteSqlRawAsync(
                "SELECT forecast.apply_primary_suppliers(@occurred_at, @parts, @suppliers, @lead_times, @moq, @pack_size, @unit_price, @currency)",
            [
                new NpgsqlParameter<long[]>("parts", [.. parts.Select(p => p.PartId)]),
                new NpgsqlParameter<int?[]>("suppliers", [.. parts.Select(p => p.SupplierId)]),
                new NpgsqlParameter<short?[]>("lead_times", [.. parts.Select(p => p.LeadTimeDays)]),
                new NpgsqlParameter<decimal?[]>("moq", [.. parts.Select(p => p.Moq)]),
                new NpgsqlParameter<decimal?[]>("pack_size", [.. parts.Select(p => p.PackSize)]),
                new NpgsqlParameter<decimal?[]>("unit_price", [.. parts.Select(p => p.UnitPrice)]),
                new NpgsqlParameter<string?[]>("currency", [.. parts.Select(p => p.CurrencyCode)]),
                new NpgsqlParameter<DateTimeOffset>("occurred_at", integrationEvent.OccurredAt),
            ],
            cancellationToken);
    }
}

/// <summary>Keeps <c>forecast.lead_time_default_copy</c> in step with Procurement's default lead time (ADR 0030 decision 4).</summary>
[IntegrationEventConsumer(Name)]
internal sealed class LeadTimeDefaultChangedConsumer(ForecastingDbContext db) : IIntegrationEventConsumer<LeadTimeDefaultChanged>
{
    public const string Name = "forecasting.lead-time-default-copy";

    public Task Handle(LeadTimeDefaultChanged integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        return db.Database.ExecuteSqlRawAsync("SELECT forecast.apply_lead_time_default(@occurred_at, @days)",
            [new NpgsqlParameter<short>("days", integrationEvent.DefaultLeadTimeDays), new NpgsqlParameter<DateTimeOffset>("occurred_at", integrationEvent.OccurredAt)],
            cancellationToken);
    }
}
