using Microsoft.EntityFrameworkCore;
using Npgsql;
using NpgsqlTypes;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Modules.Forecasting.Domain.Recommendations;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Queries;

/// <summary>What the recommendations page filters by; the list and the batch preview match the same rows (#545, #657).</summary>
internal sealed record RecommendationFilter(
    string? Status, string? Kind, short? WarehouseId = null, short? BrandId = null, int? SupplierId = null, string? Hub = null, string? Search = null)
{
    /// <summary>The source and the condition: <c>r</c> is the explained recommendation, <c>p</c> the part copy (its brand).</summary>
    public const string FromWhere =
        """
        FROM forecast.v_recommendation_explained r
        LEFT JOIN forecast.part_snapshot p ON p.part_id = r.part_id
        WHERE (@status IS NULL OR r.status = @status) AND (@kind IS NULL OR r.kind = @kind)
          AND (@warehouse IS NULL OR r.warehouse_id = @warehouse) AND (@brand IS NULL OR p.brand_id = @brand)
          AND (@supplier IS NULL OR r.supplier_id = @supplier)
          AND (@hub IS NULL OR r.warehouse_code = upper(@hub))
          AND (@search IS NULL OR strpos(lower(r.oem_part_number), lower(@search)) > 0 OR strpos(lower(r.description), lower(@search)) > 0)
        """;

    public IEnumerable<NpgsqlParameter> Parameters() =>
    [
        Parameter("status", NpgsqlDbType.Text, Blank(Status)?.ToLowerInvariant()),
        Parameter("kind", NpgsqlDbType.Text, Blank(Kind)?.ToLowerInvariant()),
        Parameter("warehouse", NpgsqlDbType.Smallint, WarehouseId),
        Parameter("brand", NpgsqlDbType.Smallint, BrandId),
        Parameter("supplier", NpgsqlDbType.Integer, SupplierId),
        Parameter("hub", NpgsqlDbType.Text, Blank(Hub)),
        Parameter("search", NpgsqlDbType.Text, Blank(Search)),
    ];

    private static NpgsqlParameter Parameter(string name, NpgsqlDbType type, object? value) => new(name, value ?? DBNull.Value) { NpgsqlDbType = type };

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

/// <summary>What accepting every open recommendation a filter matches would do (#657).</summary>
internal sealed record PreviewBatchQuery(RecommendationFilter Filter) : IQuery<AcceptBatchPreview>;

/// <summary>
/// Reads the open recommendations a filter matches in one statement, so the counts, the total and the versions describe one
/// moment; <see cref="BatchAcceptance"/> decides what a batch accepts and why the rest is left out.
/// </summary>
internal sealed class PreviewBatchQueryHandler(ForecastingDbContext db, DecisionScope scope) : IQueryHandler<PreviewBatchQuery, AcceptBatchPreview>
{
    public static readonly Error TooMany = Error.Validation(
        "Forecasting.BatchTooLarge", $"More than {BatchLimits.MaxPreview} open recommendations match; narrow the filter, for example to one supplier.");

    public async Task<Result<AcceptBatchPreview>> Handle(PreviewBatchQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var rows = await db.Database.SqlQueryRaw<PreviewRow>(
                $"""
                SELECT r.id, r.version, r.status, r.kind, r.no_supplier, r.supplier_id, r.estimated_cost_eur, r.oem_part_number, r.warehouse_code, p.brand_id
                {RecommendationFilter.FromWhere}
                ORDER BY r.id
                LIMIT @take
                """,
                [.. (query.Filter with { Status = "open" }).Parameters(), new NpgsqlParameter<int>("take", BatchLimits.MaxPreview + 1)])
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        if (rows.Count > BatchLimits.MaxPreview)
        {
            return TooMany;
        }

        var candidates = new List<BatchCandidate>(rows.Count);
        foreach (var row in rows)
        {
            candidates.Add(new BatchCandidate(
                row.Id, row.Version, row.Status, row.Kind, await scope.AllowsAsync(row.BrandId).ConfigureAwait(false), row.NoSupplier, row.SupplierId, row.EstimatedCostEur));
        }

        var selection = BatchAcceptance.Select(candidates);
        var byId = rows.ToDictionary(r => r.Id);
        return new AcceptBatchPreview(
            selection.Accepted.Count, selection.Suppliers, selection.TotalEur,
            selection.Accepted.Select(c => new BatchPurchase(c.Id, c.Version, byId[c.Id].OemPartNumber, byId[c.Id].WarehouseCode)).ToList(),
            selection.LeftOut.Select(l => new LeftOutRecommendation(l.Candidate.Id, byId[l.Candidate.Id].OemPartNumber, byId[l.Candidate.Id].WarehouseCode, l.Reason.ToString())).ToList());
    }

    /// <summary>A matching recommendation (columns of <c>forecast.v_recommendation_explained</c>, mapped by snake_case).</summary>
    internal sealed record PreviewRow(
        long Id, string Version, string Status, string Kind, bool NoSupplier, int? SupplierId, decimal? EstimatedCostEur, string? OemPartNumber,
        string? WarehouseCode, short? BrandId);
}
