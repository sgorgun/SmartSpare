using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartSpare.Infrastructure.Messaging.Outbox;
using SmartSpare.Modules.Identity.Contracts;
using SmartSpare.Modules.Inventory.Contracts;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;

namespace SmartSpare.Modules.Procurement.Infrastructure.Messaging;

/// <summary>
/// Keeps <c>procurement.part_snapshot</c> in step with Inventory's parts (ADR 0030). Runs with the inbox row in
/// Procurement's transaction; <c>procurement.apply_parts</c>, the copy's only write path, keeps the newer event per part.
/// </summary>
[IntegrationEventConsumer(Name)]
internal sealed class PartCatalogChangedConsumer(ProcurementDbContext db) : IIntegrationEventConsumer<PartCatalogChanged>
{
    public const string Name = "procurement.part-snapshot";

    public Task Handle(PartCatalogChanged integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var parts = integrationEvent.Parts;
        return parts.Count == 0
            ? Task.CompletedTask
            : db.Database.ExecuteSqlRawAsync("SELECT procurement.apply_parts(@occurred_at, @ids, @brands, @oems, @descriptions, @active)",
            [
                new NpgsqlParameter<long[]>("ids", [.. parts.Select(p => p.PartId)]),
                new NpgsqlParameter<string[]>("brands", [.. parts.Select(p => p.BrandCode)]),
                new NpgsqlParameter<string[]>("oems", [.. parts.Select(p => p.OemPartNumber)]),
                new NpgsqlParameter<string[]>("descriptions", [.. parts.Select(p => p.Description)]),
                new NpgsqlParameter<bool[]>("active", [.. parts.Select(p => p.IsActive)]),
                new NpgsqlParameter<DateTimeOffset>("occurred_at", integrationEvent.OccurredAt),
            ],
            cancellationToken);
    }
}

/// <summary>
/// Keeps <c>procurement.employee_snapshot</c> in step with Identity's employees (ADR 0029 amendment 2).
/// <c>procurement.apply_employees</c>, the copy's only write path, keeps the newer event per employee.
/// </summary>
[IntegrationEventConsumer(Name)]
internal sealed class EmployeeDirectoryChangedConsumer(ProcurementDbContext db) : IIntegrationEventConsumer<EmployeeDirectoryChanged>
{
    public const string Name = "procurement.employee-snapshot";

    public Task Handle(EmployeeDirectoryChanged integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var employees = integrationEvent.Employees;
        return employees.Count == 0
            ? Task.CompletedTask
            : db.Database.ExecuteSqlRawAsync("SELECT procurement.apply_employees(@occurred_at, @ids, @codes, @names, @active, @accounts)",
            [
                new NpgsqlParameter<Guid[]>("ids", [.. employees.Select(e => e.EmployeeId)]),
                new NpgsqlParameter<string[]>("codes", [.. employees.Select(e => e.Code)]),
                new NpgsqlParameter<string[]>("names", [.. employees.Select(e => e.DisplayName)]),
                new NpgsqlParameter<bool[]>("active", [.. employees.Select(e => e.IsActive)]),
                new NpgsqlParameter<Guid?[]>("accounts", [.. employees.Select(e => e.AccountId)]),
                new NpgsqlParameter<DateTimeOffset>("occurred_at", integrationEvent.OccurredAt),
            ],
            cancellationToken);
    }
}

/// <summary>
/// Keeps <c>procurement.warehouse_snapshot</c> in step with Inventory's warehouses (ADR 0029, PR 7o1a), for the hub codes of
/// purchase orders and their archived-hub rule. <c>procurement.apply_warehouses</c>, the copy's only write path, keeps the
/// newer event per warehouse, so a late or replayed event never overwrites newer data.
/// </summary>
[IntegrationEventConsumer(Name)]
internal sealed class WarehouseCatalogChangedConsumer(ProcurementDbContext db) : IIntegrationEventConsumer<WarehouseCatalogChanged>
{
    public const string Name = "procurement.warehouse-snapshot";

    public Task Handle(WarehouseCatalogChanged integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var warehouses = integrationEvent.Warehouses;
        return warehouses.Count == 0
            ? Task.CompletedTask
            : db.Database.ExecuteSqlRawAsync("SELECT procurement.apply_warehouses(@occurred_at, @ids, @codes, @names, @archived)",
            [
                new NpgsqlParameter<short[]>("ids", [.. warehouses.Select(w => w.WarehouseId)]),
                new NpgsqlParameter<string[]>("codes", [.. warehouses.Select(w => w.Code)]),
                new NpgsqlParameter<string[]>("names", [.. warehouses.Select(w => w.Name)]),
                new NpgsqlParameter<bool[]>("archived", [.. warehouses.Select(w => w.IsArchived)]),
                new NpgsqlParameter<DateTimeOffset>("occurred_at", integrationEvent.OccurredAt),
            ],
            cancellationToken);
    }
}

/// <summary>
/// Keeps <c>procurement.brand_snapshot</c> in step with Inventory's brands (#53, ADR 0029), so purchase orders check the
/// brand scope by id. <c>procurement.apply_brands</c>, the copy's only write path, keeps the newer event per brand.
/// </summary>
[IntegrationEventConsumer(Name)]
internal sealed class BrandCatalogChangedConsumer(ProcurementDbContext db) : IIntegrationEventConsumer<BrandCatalogChanged>
{
    public const string Name = "procurement.brand-snapshot";

    public Task Handle(BrandCatalogChanged integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var brands = integrationEvent.Brands;
        return brands.Count == 0
            ? Task.CompletedTask
            : db.Database.ExecuteSqlRawAsync("SELECT procurement.apply_brands(@occurred_at, @ids, @codes, @names, @archived)",
            [
                new NpgsqlParameter<short[]>("ids", [.. brands.Select(b => b.BrandId)]),
                new NpgsqlParameter<string[]>("codes", [.. brands.Select(b => b.Code)]),
                new NpgsqlParameter<string[]>("names", [.. brands.Select(b => b.Name)]),
                new NpgsqlParameter<bool[]>("archived", [.. brands.Select(b => b.IsArchived)]),
                new NpgsqlParameter<DateTimeOffset>("occurred_at", integrationEvent.OccurredAt),
            ],
            cancellationToken);
    }
}
