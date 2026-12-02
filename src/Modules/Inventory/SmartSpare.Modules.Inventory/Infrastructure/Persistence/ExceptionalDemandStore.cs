using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence;

/// <summary>
/// The SQL behind flagging exceptional demand (US08, #104): whether a movement is a demand line and whether it is flagged,
/// and the two SECURITY DEFINER functions that check <c>Inventory.Demand.Flag</c> again in the database.
/// </summary>
internal sealed class ExceptionalDemandStore(InventoryDbContext db)
{
    /// <summary>Whether <paramref name="movementId"/> at <paramref name="occurredAt"/> exists, is a demand movement and is flagged.</summary>
    public async Task<(bool Exists, bool IsDemand, bool IsFlagged)> StateAsync(long movementId, DateTimeOffset occurredAt, CancellationToken cancellationToken)
    {
        var rows = await db.Database.SqlQueryRaw<DemandLineState>(
                """
                SELECT t.is_demand,
                       EXISTS (SELECT 1 FROM inventory.demand_exception e WHERE e.movement_id = m.id AND e.movement_occurred_at = m.occurred_at) AS is_flagged
                FROM inventory.stock_movement m JOIN ref.movement_type t ON t.code = m.movement_type_code
                WHERE m.id = @movement AND m.occurred_at = @occurred_at
                """,
                new NpgsqlParameter<long>("movement", movementId), new NpgsqlParameter<DateTimeOffset>("occurred_at", occurredAt))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Count == 0 ? (false, false, false) : (true, rows[0].IsDemand, rows[0].IsFlagged);
    }

    /// <summary><c>inventory.flag_exceptional_demand</c>: flags the line with the reason (manual detection).</summary>
    public Task FlagAsync(long movementId, DateTimeOffset occurredAt, string reason, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync(
            "SELECT inventory.flag_exceptional_demand(@movement, @occurred_at, @reason)",
            [
                new NpgsqlParameter<long>("movement", movementId),
                new NpgsqlParameter<DateTimeOffset>("occurred_at", occurredAt),
                new NpgsqlParameter<string>("reason", reason),
            ],
            cancellationToken);

    /// <summary><c>inventory.unflag_exceptional_demand</c>: removes the flag with the reason.</summary>
    public Task UnflagAsync(long movementId, DateTimeOffset occurredAt, string reason, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync(
            "SELECT inventory.unflag_exceptional_demand(@movement, @occurred_at, @reason)",
            [
                new NpgsqlParameter<long>("movement", movementId),
                new NpgsqlParameter<DateTimeOffset>("occurred_at", occurredAt),
                new NpgsqlParameter<string>("reason", reason),
            ],
            cancellationToken);

    internal sealed record DemandLineState(bool IsDemand, bool IsFlagged);
}
