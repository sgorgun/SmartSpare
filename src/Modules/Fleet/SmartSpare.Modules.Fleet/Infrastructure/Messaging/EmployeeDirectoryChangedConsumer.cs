using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartSpare.Infrastructure.Messaging.Outbox;
using SmartSpare.Modules.Fleet.Infrastructure.Persistence;
using SmartSpare.Modules.Identity.Contracts;

namespace SmartSpare.Modules.Fleet.Infrastructure.Messaging;

/// <summary>
/// Keeps <c>fleet.employee_snapshot</c> in step with Identity's employees (ADR 0029 amendment 2, PR 7l1a). Runs in Fleet's
/// transaction with the inbox row; <c>fleet.apply_employees</c>, the copy's only write path, keeps the newer event per
/// employee, so a late or replayed event never overwrites newer data.
/// </summary>
[IntegrationEventConsumer(Name)]
internal sealed class EmployeeDirectoryChangedConsumer(FleetDbContext db) : IIntegrationEventConsumer<EmployeeDirectoryChanged>
{
    public const string Name = "fleet.employee-snapshot";

    public Task Handle(EmployeeDirectoryChanged integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var employees = integrationEvent.Employees;
        return employees.Count == 0
            ? Task.CompletedTask
            : db.Database.ExecuteSqlRawAsync("SELECT fleet.apply_employees(@occurred_at, @ids, @codes, @names, @active, @accounts)",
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
