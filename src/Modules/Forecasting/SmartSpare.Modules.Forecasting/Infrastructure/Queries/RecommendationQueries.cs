using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Infrastructure.Runs;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Queries;

/// <summary>Why a recommendation proposes what it does.</summary>
internal sealed record GetRecommendationExplanationQuery(long Id) : IQuery<RecommendationExplanation>;

/// <summary>
/// The explanation of a recommendation (US09, NFR08, STAGE_8_PLAN 5.4, PR 8h), from Forecasting's own tables only: the local
/// <c>v_recommendation_explained</c> (drivers, shares, position, economics, the run's plan for the hub and part), the class's
/// validation scores and gate of the run's training, the run's forecast weeks, the 26 weeks of demand before them, and the
/// maintenance lines of the run's planning snapshot.
/// </summary>
internal sealed class RecommendationExplanationQueryHandler(ForecastingDbContext db) : IQueryHandler<GetRecommendationExplanationQuery, RecommendationExplanation>
{
    public static readonly Error NotFound = Error.NotFound("Forecasting.RecommendationNotFound", "The recommendation does not exist.");

    private const int HistoryWeeks = 26;

    public async Task<Result<RecommendationExplanation>> Handle(GetRecommendationExplanationQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var row = (await db.Database.SqlQueryRaw<ExplainedRow>("SELECT * FROM forecast.v_recommendation_explained WHERE id = @id", new NpgsqlParameter<long>("id", query.Id))
            .ToListAsync(cancellationToken).ConfigureAwait(false)).SingleOrDefault();
        if (row is null)
        {
            return NotFound;
        }

        var run = await db.Set<ForecastRun>().AsNoTracking().SingleAsync(r => r.Id == row.ForecastRunId, cancellationToken).ConfigureAwait(false);
        var method = await MethodAsync(row, cancellationToken).ConfigureAwait(false);
        var forecast = await db.Set<DemandForecast>().AsNoTracking()
            .Where(f => f.ForecastRunId == row.ForecastRunId && f.WarehouseId == row.WarehouseId && f.PartId == row.PartId)
            .OrderBy(f => f.WeekStart)
            .Select(f => new RecommendationForecastWeek(f.WeekStart, f.BaseQty ?? f.ForecastQty, f.MaintenanceQty ?? 0, f.ForecastQty, f.LowerQty, f.UpperQty))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var historyFrom = run.FirstWeek.AddDays(-7 * HistoryWeeks);
        var history = await db.Set<DemandWeekCopy>().AsNoTracking()
            .Where(w => w.WarehouseId == row.WarehouseId && w.PartId == row.PartId && w.WeekStart >= historyFrom && w.WeekStart < run.FirstWeek)
            .OrderBy(w => w.WeekStart)
            .Select(w => new RecommendationHistoryWeek(w.WeekStart, w.SaleQty + w.RepairQty))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var maintenance = run.PlanningSnapshotId is { } snapshot
            ? await db.Set<SnapshotMaintenanceInput>().AsNoTracking()
                .Where(m => m.SnapshotId == snapshot && m.WarehouseId == row.WarehouseId && m.PartId == row.PartId)
                .OrderBy(m => m.WeekStart).ThenBy(m => m.Source)
                .Select(m => new RecommendationMaintenanceLine(m.WeekStart, m.Source, m.Quantity, m.MachineCount))
                .ToListAsync(cancellationToken).ConfigureAwait(false)
            : [];
        return Explain(row, method, forecast, history, maintenance);
    }

    internal static RecommendationExplanation Explain(
        ExplainedRow row, RecommendationMethod method, IReadOnlyList<RecommendationForecastWeek> forecast,
        IReadOnlyList<RecommendationHistoryWeek> history, IReadOnlyList<RecommendationMaintenanceLine> maintenance)
    {
        ArgumentNullException.ThrowIfNull(row);
        RecommendationDriver[] drivers =
        [
            new("a", "Base demand over the review period", row.ABaseDemand, row.ASharePct),
            new("b", "Maintenance reserve over review period and lead time", row.BMaintenanceDemand, row.BSharePct),
            new("c", "Lead-time buffer: base demand during the lead time", row.CLeadTimeBuffer, row.CSharePct),
            new("d", "Safety stock", row.DSafetyStock, row.DSharePct),
        ];
        var policy = row.LeadTimeSource is { } source && row.Z is { } z
            ? new RecommendationPolicy(row.LeadTimeWeeks ?? 0, source, z, row.ReviewWeeks ?? 0, row.Sigma ?? 0, row.SafetyStockSource ?? "computed")
            : null;
        var origin = new RecommendationSource(row.DonorWarehouseCode, row.TransitHours, row.SupplierId, row.NoSupplier, row.Moq, row.PackSize, row.UnitPriceEur,
            row.EstimatedCostEur, row.AlternativeCostEur, row.SavingVsAlternativeEur);
        var decided = row.Status is "accepted" or "overridden";
        return new RecommendationExplanation(
            row.Id, Capitalised(row.Kind), Capitalised(row.Status), row.CreatedAt, row.ForecastRunId, row.ModelVersion, row.WarehouseCode, row.PartId,
            row.OemPartNumber, row.Description, row.BrandCode, drivers, row.TotalRequirement, row.AvailableQty, row.InTransitQty, row.NetPositionQty,
            row.ShortageQty, row.RecommendedQty, method, policy, forecast, history, maintenance, origin,
            row.FinalQty, row.DecisionReason, row.DecidedAt, row.TransferOrderId, row.PurchaseOrderId,
            decided && row.TransferOrderId is null && row.PurchaseOrderId is null, row.Version);
    }

    /// <summary>The method's place in its class on validation, the gate of the class and the series' own score, from the run's training.</summary>
    private async Task<RecommendationMethod> MethodAsync(ExplainedRow row, CancellationToken cancellationToken)
    {
        if (row.ModelVersionId is not { } runVersion || row.DemandClassCode is not { } demandClass)
        {
            return new RecommendationMethod(row.Method, row.DemandClassCode, false, null, null, null, null, null, null);
        }

        var version = (await db.Database.SqlQueryRaw<int>(
                """
                SELECT v.id AS "Value"
                FROM forecast.ml_model_version v
                JOIN forecast.ml_model_version r ON r.id = @run
                WHERE v.algorithm = 'fasttree' AND v.demand_class_code = @class
                  AND split_part(substr(v.version_label, 2), '.', 1) = split_part(substr(r.version_label, 2), '.', 1)
                ORDER BY v.id LIMIT 1
                """,
                new NpgsqlParameter<int>("run", runVersion), new NpgsqlParameter<string>("class", demandClass))
            .ToListAsync(cancellationToken).ConfigureAwait(false)).SingleOrDefault();
        var scores = await db.Set<BenchmarkResult>().AsNoTracking().Where(b => b.ModelVersionId == version && b.OriginSet == "validation")
            .Select(b => new { b.Method, b.Rmsse }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var passed = await db.Set<PolicyGateRow>().AsNoTracking().Where(g => g.ModelVersionId == version).Select(g => g.Passed).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var groupId = row.GroupId ?? row.PartId;
        var seriesRmsse = await db.Set<BacktestSeries>().AsNoTracking()
            .Where(s => s.ModelVersionId == version && s.WarehouseId == row.WarehouseId && s.GroupId == groupId)
            .Select(s => s.ValidationRmsse).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);

        var named = scores.Select(s => (Name: ForecastComputation.Name(s.Method), s.Method, s.Rmsse)).OrderBy(s => s.Rmsse).ThenBy(s => s.Name, StringComparer.Ordinal).ToList();
        var own = named.FirstOrDefault(s => s.Name == row.Method);
        var runnerUp = named.FirstOrDefault(s => s.Name != row.Method);
        var benchmarks = ForecastMethods.BaBenchmarks.Select(ModelTrainer.ToStored).ToHashSet();
        var best = named.FirstOrDefault(s => benchmarks.Contains(s.Method));
        return new RecommendationMethod(
            row.Method, demandClass, passed == true, seriesRmsse,
            own.Name is null ? null : own.Rmsse, runnerUp.Name, runnerUp.Name is null ? null : runnerUp.Rmsse,
            best.Name, best.Name is null ? null : best.Rmsse);
    }

    private static string Capitalised(string value) => value.Length == 0 ? value : char.ToUpperInvariant(value[0]) + value[1..];

    /// <summary>A row of <c>forecast.v_recommendation_explained</c> (columns mapped by snake_case).</summary>
    internal sealed record ExplainedRow(
        long Id, long ForecastRunId, string Kind, string Status, DateTimeOffset CreatedAt,
        short WarehouseId, string? WarehouseCode, long PartId, string? OemPartNumber, string? Description, string? BrandCode,
        short? DonorWarehouseId, string? DonorWarehouseCode, int? SupplierId, bool NoSupplier,
        decimal ABaseDemand, decimal BMaintenanceDemand, decimal CLeadTimeBuffer, decimal DSafetyStock, decimal TotalRequirement,
        decimal AvailableQty, decimal InTransitQty, decimal NetPositionQty, decimal? ShortageQty, decimal RecommendedQty,
        decimal? ASharePct, decimal? BSharePct, decimal? CSharePct, decimal? DSharePct,
        decimal? TransitHours, decimal? Moq, decimal? PackSize, decimal? UnitPriceEur,
        decimal? EstimatedCostEur, decimal? AlternativeCostEur, decimal? SavingVsAlternativeEur,
        decimal? FinalQty, string? DecisionReason, Guid? DecidedBy, DateTimeOffset? DecidedAt,
        string? Method, string? DemandClassCode, decimal? Sigma, decimal? Z, short? ReviewWeeks, decimal? LeadTimeWeeks, string? LeadTimeSource,
        string? SafetyStockSource, long? GroupId, bool? Pooled, int? ModelVersionId, string? ModelVersion,
        string? Version, long? TransferOrderId, long? PurchaseOrderId);
}
