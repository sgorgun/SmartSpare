using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Domain.Recommendations;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Infrastructure.Runs;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Queries;

/// <summary>The latest forecast runs, newest first.</summary>
internal sealed record ListForecastRunsQuery(int Take) : IQuery<IReadOnlyList<ForecastRunSummary>>;

/// <summary>Recommendations, newest first, with the number of all matches (#545, #657).</summary>
internal sealed record ListRecommendationsQuery(RecommendationFilter Filter, int Take) : IQuery<RecommendationList>;

/// <summary>The loaded recommendations and how many match the filter in all.</summary>
internal sealed record RecommendationList(IReadOnlyList<RecommendationSummary> Items, long Total);

/// <summary>One part at one hub: history and the latest run's forecast.</summary>
internal sealed record GetSeriesQuery(short WarehouseId, long PartId) : IQuery<SeriesView>;

/// <summary>Reads the forecasting overview's lists (STAGE_8_PLAN 9, PR 8j) from Forecasting's own tables.</summary>
internal sealed class OverviewQueryHandler(ForecastingDbContext db, DecisionScope scope, TimeProvider time)
    : IQueryHandler<ListForecastRunsQuery, IReadOnlyList<ForecastRunSummary>>,
      IQueryHandler<ListRecommendationsQuery, RecommendationList>,
      IQueryHandler<GetSeriesQuery, SeriesView>
{
    private const int HistoryWeeks = 52;

    public static readonly Error UnknownSeries = Error.NotFound(
        "Forecasting.SeriesNotFound", "Forecasting knows no demand and no forecast of this part at this hub.");

    public async Task<Result<IReadOnlyList<ForecastRunSummary>>> Handle(ListForecastRunsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var runs = await db.Set<ForecastRun>().AsNoTracking().OrderByDescending(r => r.Id).Take(Math.Clamp(query.Take, 1, 100))
            .Select(r => new
            {
                Run = r,
                AsOf = db.Set<PlanningSnapshot>().Where(s => s.Id == r.PlanningSnapshotId).Select(s => (DateTimeOffset?)s.AsOf).FirstOrDefault(),
                Recommendations = db.Set<Recommendation>().Count(x => x.ForecastRunId == r.Id),
            })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return runs.Select(x =>
        {
            var timings = x.Run.Timings is { } json ? JsonSerializer.Deserialize<RunTimings>(json) : null;
            return new ForecastRunSummary(
                x.Run.Id, x.Run.Status.ToString(), x.Run.TriggeredBy, x.Run.RequestedAt, x.Run.FinishedAt, x.Run.FirstWeek, x.Run.SeriesCount, x.AsOf,
                x.Recommendations, timings?.ReadMs, timings?.FeaturesMs, timings?.InferenceMs, timings?.PlanMs, timings?.WriteMs, x.Run.ErrorMessage);
        }).ToList();
    }

    public async Task<Result<RecommendationList>> Handle(ListRecommendationsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var rows = await db.Database.SqlQueryRaw<SummaryRow>(
                $"""
                SELECT r.id, r.kind, r.status, r.created_at, r.warehouse_id, r.warehouse_code, r.part_id, r.oem_part_number, r.description, r.brand_code,
                       r.a_base_demand, r.b_maintenance_demand, r.c_lead_time_buffer, r.d_safety_stock, r.net_position_qty, r.recommended_qty,
                       r.donor_warehouse_code, r.supplier_id, r.no_supplier, r.estimated_cost_eur, r.saving_vs_alternative_eur,
                       r.transfer_order_id, r.purchase_order_id, r.version, p.brand_id, count(*) OVER () AS total
                {RecommendationFilter.FromWhere}
                ORDER BY r.id DESC
                LIMIT @take
                """,
                [.. query.Filter.Parameters(), new NpgsqlParameter<int>("take", Math.Clamp(query.Take, 1, 500))])
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var items = new List<RecommendationSummary>(rows.Count);
        foreach (var row in rows)
        {
            var refusal = BatchAcceptance.Refusal(new BatchCandidate(
                row.Id, row.Version, row.Status, row.Kind, await scope.AllowsAsync(row.BrandId).ConfigureAwait(false), row.NoSupplier, row.SupplierId, row.EstimatedCostEur));
            items.Add(Summary(row, refusal));
        }

        return new RecommendationList(items, rows.Count == 0 ? 0 : rows[0].Total);
    }

    public async Task<Result<SeriesView>> Handle(GetSeriesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var plan = await db.Set<SeriesPlanRow>().AsNoTracking()
            .Where(p => p.WarehouseId == query.WarehouseId && p.PartId == query.PartId
                        && db.Set<ForecastRun>().Any(r => r.Id == p.ForecastRunId && r.Status == RunStatus.Succeeded))
            .OrderByDescending(p => p.ForecastRunId).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var hub = await db.Set<WarehouseCopy>().AsNoTracking().Where(w => w.WarehouseId == query.WarehouseId).Select(w => w.Code).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var part = await db.Set<PartSnapshotCopy>().AsNoTracking().Where(p => p.PartId == query.PartId)
            .Select(p => new { p.OemPartNumber, p.Description }).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        DateOnly until;
        IReadOnlyList<RecommendationForecastWeek> forecast = [];
        if (plan is not null)
        {
            until = await db.Set<ForecastRun>().AsNoTracking().Where(r => r.Id == plan.ForecastRunId).Select(r => r.FirstWeek).SingleAsync(cancellationToken).ConfigureAwait(false);
            forecast = await db.Set<DemandForecast>().AsNoTracking()
                .Where(f => f.ForecastRunId == plan.ForecastRunId && f.WarehouseId == query.WarehouseId && f.PartId == query.PartId)
                .OrderBy(f => f.WeekStart)
                .Select(f => new RecommendationForecastWeek(f.WeekStart, f.BaseQty ?? f.ForecastQty, f.MaintenanceQty ?? 0, f.ForecastQty, f.LowerQty, f.UpperQty))
                .ToListAsync(cancellationToken).ConfigureAwait(false);
        }
        else
        {
            // The end of the input a run started now would read: the unfinished week is no history yet.
            var window = TrainingWindow.EndingBefore(time.GetUtcNow());
            until = window.WeekStart(window.Weeks);
        }

        var from = until.AddDays(-7 * HistoryWeeks);
        var weeks = db.Set<DemandWeekCopy>().AsNoTracking().Where(w => w.WarehouseId == query.WarehouseId && w.PartId == query.PartId);
        var first = await weeks.MinAsync(w => (DateOnly?)w.WeekStart, cancellationToken).ConfigureAwait(false);
        var stored = await weeks.Where(w => w.WeekStart >= from && w.WeekStart < until)
            .Select(w => new DemandWeek(w.WeekStart, w.SaleQty + w.RepairQty, w.PlannedKitQty))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var history = DemandHistory.EveryWeek(stored, first, from, until)
            .Select(w => new SeriesHistoryWeek(w.WeekStart, w.Demand, w.PlannedKits)).ToList();
        if (plan is null && history.Count == 0)
        {
            return UnknownSeries;
        }

        return new SeriesView(
            query.WarehouseId, hub, query.PartId, part?.OemPartNumber, part?.Description, plan?.ForecastRunId, plan?.Method, plan?.DemandClassCode, plan?.Sigma,
            plan?.Pooled ?? false, plan?.GroupId, plan?.SafetyStockQty, plan?.ReorderPointQty, history, forecast);
    }

    internal static RecommendationSummary Summary(SummaryRow r, BatchRefusal? refusal) => new(
        r.Id, Capitalised(r.Kind), Capitalised(r.Status), r.CreatedAt, r.WarehouseId, r.WarehouseCode, r.PartId, r.OemPartNumber, r.Description, r.BrandCode,
        r.ABaseDemand, r.BMaintenanceDemand, r.CLeadTimeBuffer, r.DSafetyStock, r.NetPositionQty, r.RecommendedQty, r.DonorWarehouseCode, r.SupplierId,
        r.NoSupplier, r.EstimatedCostEur, r.SavingVsAlternativeEur,
        r.Status is "accepted" or "overridden" && r.TransferOrderId is null && r.PurchaseOrderId is null, r.Version, refusal?.ToString());

    private static string Capitalised(string value) => value.Length == 0 ? value : char.ToUpperInvariant(value[0]) + value[1..];

    /// <summary>A row of the list (columns of <c>forecast.v_recommendation_explained</c>, mapped by snake_case).</summary>
    internal sealed record SummaryRow(
        long Id, string Kind, string Status, DateTimeOffset CreatedAt, short WarehouseId, string? WarehouseCode, long PartId, string? OemPartNumber,
        string? Description, string? BrandCode, decimal ABaseDemand, decimal BMaintenanceDemand, decimal CLeadTimeBuffer, decimal DSafetyStock,
        decimal NetPositionQty, decimal RecommendedQty, string? DonorWarehouseCode, int? SupplierId, bool NoSupplier, decimal? EstimatedCostEur,
        decimal? SavingVsAlternativeEur, long? TransferOrderId, long? PurchaseOrderId, string Version, short? BrandId, long Total);
}
