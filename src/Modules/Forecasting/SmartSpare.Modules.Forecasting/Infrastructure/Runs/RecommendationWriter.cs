using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartSpare.Modules.Forecasting.Domain.Recommendations;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Runs;

/// <summary>What a run proposed: transfers, purchases, purchases without a supplier, and the open proposals it expired.</summary>
internal sealed record RecommendationCounts(int Transfers, int Purchases, int NoSupplier, int Expired)
{
    public static readonly RecommendationCounts None = new(0, 0, 0, 0);
}

/// <summary>
/// The recommendations of a forecast run (STAGE_8_PLAN 5.3, PR 8h), from Forecasting's own tables only: the run's plans give
/// each hub × part its drivers (a)–(d) (<c>series_plan</c>), the run's planning snapshot its stock available and in transit
/// and the planner's maximum, the route copy the transfers and the supplier copy the purchases. A hub with stock and no plan
/// has no requirement, so its whole stock is surplus. <see cref="RecommendationEngine"/> decides; this stores the proposals
/// and expires the open proposals of earlier runs for every hub × part this run planned
/// (<c>forecast.expire_superseded_recommendations</c>).
/// </summary>
internal sealed class RecommendationWriter(ForecastingDbContext db)
{
    public async Task<RecommendationCounts> WriteAsync(long runId, long snapshotId, CancellationToken cancellationToken)
    {
        var plans = await db.Set<SeriesPlanRow>().AsNoTracking().Where(p => p.ForecastRunId == runId)
            .Select(p => new { p.WarehouseId, p.PartId, p.BaseOverReview, p.MaintenanceOverCover, p.LeadTimeBuffer, p.SafetyStockQty })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var stock = await db.Set<SnapshotStockInput>().AsNoTracking().Where(s => s.SnapshotId == snapshotId)
            .Select(s => new { s.WarehouseId, s.PartId, s.AvailableQty, s.InTransitQty, s.MaxStockQty })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var drivers = plans.ToDictionary(p => (p.WarehouseId, p.PartId), p => new Drivers(p.BaseOverReview, p.MaintenanceOverCover, p.LeadTimeBuffer, p.SafetyStockQty));
        var stocks = stock.ToDictionary(s => (s.WarehouseId, s.PartId));

        // Only parts some hub plans for can be short; every hub with stock of such a part can give.
        var planned = plans.Select(p => p.PartId).ToHashSet();
        var positions = drivers.Keys.Concat(stocks.Keys).Distinct().Where(k => planned.Contains(k.PartId)).OrderBy(k => k.PartId).ThenBy(k => k.WarehouseId)
            .Select(k =>
            {
                var s = stocks.GetValueOrDefault(k);
                return new HubPosition(k.WarehouseId, k.PartId, Math.Max(0, s?.AvailableQty ?? 0), Math.Max(0, s?.InTransitQty ?? 0),
                    drivers.GetValueOrDefault(k) ?? Drivers.None, s?.MaxStockQty);
            })
            .ToList();
        var routes = await RoutesAsync(cancellationToken).ConfigureAwait(false);
        var suppliers = await SuppliersAsync([.. planned], cancellationToken).ConfigureAwait(false);
        var proposals = RecommendationEngine.Propose(positions, routes, suppliers);

        var expired = await ScalarAsync<int>("SELECT forecast.expire_superseded_recommendations(@run) AS \"Value\"", cancellationToken,
            new NpgsqlParameter<long>("run", runId)).ConfigureAwait(false);
        db.AddRange(proposals.Select(p => ToRow(runId, p)));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new RecommendationCounts(
            proposals.Count(p => p.Kind == ProposalKind.Transfer), proposals.Count(p => p.Kind == ProposalKind.Purchase && !p.NoSupplier),
            proposals.Count(p => p.NoSupplier), expired);
    }

    /// <summary>Removes the open proposals an interrupted attempt of the run stored, so the run is computed again from scratch.</summary>
    public Task ClearAsync(long runId, CancellationToken cancellationToken) =>
        ScalarAsync<int>("SELECT forecast.clear_run_recommendations(@run) AS \"Value\"", cancellationToken, new NpgsqlParameter<long>("run", runId));

    internal static Recommendation ToRow(long runId, Proposal proposal)
    {
        var position = proposal.Position;
        return new Recommendation
        {
            ForecastRunId = runId,
            Kind = proposal.Kind == ProposalKind.Transfer ? RecommendationKind.Transfer : RecommendationKind.Purchase,
            WarehouseId = position.WarehouseId,
            PartId = position.PartId,
            DonorWarehouseId = proposal.DonorWarehouseId,
            SupplierId = proposal.Supplier?.SupplierId,
            BaseDemandQty = position.Drivers.BaseDemand,
            MaintenanceDemandQty = position.Drivers.Maintenance,
            LeadTimeBufferQty = position.Drivers.LeadTimeBuffer,
            SafetyStockQty = position.Drivers.SafetyStock,
            AvailableQty = position.Available,
            InTransitQty = position.InTransit,
            NetPositionQty = position.Net,
            RecommendedQty = proposal.Quantity,
            EstimatedCostEur = proposal.EstimatedCostEur,
            AlternativeCostEur = proposal.AlternativeCostEur,
            Status = RecommendationStatus.Open,
            ShortageQty = proposal.ShortageQty,
            TransitHours = proposal.Route?.TransitHours,
            Moq = proposal.Supplier?.Moq,
            PackSize = proposal.Supplier?.PackSize,
            UnitPriceEur = proposal.Supplier?.UnitPriceEur,
            NoSupplier = proposal.NoSupplier,
        };
    }

    /// <summary>Routes between active hubs.</summary>
    private async Task<List<TransferRoute>> RoutesAsync(CancellationToken cancellationToken) =>
        await db.Set<RouteCopy>().AsNoTracking()
            .Where(r => db.Set<WarehouseCopy>().Any(w => w.WarehouseId == r.FromWarehouseId && !w.IsArchived)
                        && db.Set<WarehouseCopy>().Any(w => w.WarehouseId == r.ToWarehouseId && !w.IsArchived))
            .OrderBy(r => r.FromWarehouseId).ThenBy(r => r.ToWarehouseId)
            .Select(r => new TransferRoute(r.FromWarehouseId, r.ToWarehouseId, r.TransitHours, r.TransportCostEur))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    /// <summary>The primary supplier's terms per part; a price only when it is in EUR.</summary>
    private async Task<Dictionary<long, SupplierTerms>> SuppliersAsync(long[] partIds, CancellationToken cancellationToken) =>
        await db.Set<PrimarySupplierCopy>().AsNoTracking()
            .Where(s => partIds.Contains(s.PartId) && s.SupplierId != null)
            .ToDictionaryAsync(s => s.PartId, s => new SupplierTerms(s.SupplierId!.Value, s.Moq, s.PackSize, s.CurrencyCode == "EUR" ? s.UnitPrice : null), cancellationToken)
            .ConfigureAwait(false);

    private async Task<T> ScalarAsync<T>(string sql, CancellationToken cancellationToken, params NpgsqlParameter[] parameters) =>
        (await db.Database.SqlQueryRaw<T>(sql, parameters).ToListAsync(cancellationToken).ConfigureAwait(false)).Single();
}
