using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

/// <summary>What a decision needs to know of a recommendation: its kind, state, version, place, source and the part's brand.</summary>
internal sealed record DecisionTarget(
    long Id, string Kind, string Status, string Version, short WarehouseId, long PartId, short? DonorWarehouseId, int? SupplierId,
    decimal RecommendedQty, bool NoSupplier, short? BrandId, decimal? EstimatedCostEur);

/// <summary>
/// The decisions on recommendations in the database (#14, STAGE_8_PLAN 6): <c>forecast.record_recommendation_decision</c>
/// (the DB twin of the decide endpoints, with the brand scope) and the consumers' <c>link_recommendation_document</c> and
/// <c>reopen_recommendation</c> (<c>db/sql/forecasting/0026</c>, <c>0027</c>).
/// </summary>
internal sealed class RecommendationDecisions(ForecastingDbContext db)
{
    public async Task<DecisionTarget?> FindAsync(long id, CancellationToken cancellationToken) =>
        (await db.Database.SqlQueryRaw<DecisionTarget>(
                """
                SELECT r.id, r.kind::text AS kind, r.status::text AS status, r.xmin::text AS version, r.warehouse_id, r.part_id,
                       r.donor_warehouse_id, r.supplier_id, r.recommended_qty, r.no_supplier, s.brand_id, r.estimated_cost_eur
                FROM forecast.recommendation r
                LEFT JOIN forecast.part_snapshot s ON s.part_id = r.part_id
                WHERE r.id = @id
                """,
                new NpgsqlParameter<long>("id", id))
            .ToListAsync(cancellationToken).ConfigureAwait(false)).SingleOrDefault();

    public Task RecordAsync(long id, string decision, decimal? finalQty, string? reason, bool inBatch, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync(
            "SELECT forecast.record_recommendation_decision(@id, @decision, @qty, @reason, @batch)",
            [
                new NpgsqlParameter<long>("id", id), new NpgsqlParameter<string>("decision", decision),
                new NpgsqlParameter("qty", (object?)finalQty ?? DBNull.Value) { NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Numeric },
                new NpgsqlParameter("reason", (object?)reason ?? DBNull.Value) { NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Text },
                new NpgsqlParameter<bool>("batch", inBatch),
            ],
            cancellationToken);

    public Task LinkAsync(long id, long? transferOrderId, long? purchaseOrderId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync(
            "SELECT forecast.link_recommendation_document(@id, @transfer, @purchase)",
            [
                new NpgsqlParameter<long>("id", id),
                new NpgsqlParameter("transfer", (object?)transferOrderId ?? DBNull.Value) { NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Bigint },
                new NpgsqlParameter("purchase", (object?)purchaseOrderId ?? DBNull.Value) { NpgsqlDbType = NpgsqlTypes.NpgsqlDbType.Bigint },
            ],
            cancellationToken);

    public Task ReopenAsync(long id, string reason, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync(
            "SELECT forecast.reopen_recommendation(@id, @reason)",
            [new NpgsqlParameter<long>("id", id), new NpgsqlParameter<string>("reason", reason)],
            cancellationToken);
}
