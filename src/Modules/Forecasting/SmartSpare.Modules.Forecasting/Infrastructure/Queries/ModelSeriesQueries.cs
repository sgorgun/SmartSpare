using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Infrastructure.Runs;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Queries;

/// <summary>The series of a model version's class with the method each chose, searchable by part number or hub.</summary>
internal sealed record ListModelSeriesQuery(int Id, string? Search, int Take) : IQuery<IReadOnlyList<ModelSeriesChoice>>;

/// <summary>Reads the chosen method per series for the model screen (STAGE_8_PLAN 15.5, PR 8j).</summary>
internal sealed class ModelSeriesQueryHandler(ForecastingDbContext db) : IQueryHandler<ListModelSeriesQuery, IReadOnlyList<ModelSeriesChoice>>
{
    public async Task<Result<IReadOnlyList<ModelSeriesChoice>>> Handle(ListModelSeriesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await db.Set<MlModelVersion>().AsNoTracking().AnyAsync(v => v.Id == query.Id, cancellationToken).ConfigureAwait(false))
        {
            return ModelQueryHandler.NotFound;
        }

        var search = query.Search?.Trim();
        var rows = await (
                from s in db.Set<BacktestSeries>().AsNoTracking()
                join w in db.Set<WarehouseCopy>().AsNoTracking() on s.WarehouseId equals w.WarehouseId into hubs
                from w in hubs.DefaultIfEmpty()
                join p in db.Set<PartSnapshotCopy>().AsNoTracking() on s.GroupId equals p.PartId into parts
                from p in parts.DefaultIfEmpty()
                where s.ModelVersionId == query.Id
                      && (string.IsNullOrEmpty(search) || (p != null && EF.Functions.ILike(p.OemPartNumber, "%" + search + "%"))
                          || (w != null && EF.Functions.ILike(w.Code, search)))
                orderby s.WarehouseId, s.GroupId
                select new { Hub = w == null ? null : w.Code, s.GroupId, Oem = p == null ? null : p.OemPartNumber, s.DemandClassCode, s.SelectedMethod, s.FallbackMethod, s.ValidationRmsse })
            .Take(Math.Clamp(query.Take, 1, 200))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.Select(r => new ModelSeriesChoice(
            r.Hub, r.GroupId, r.Oem, r.DemandClassCode, ForecastComputation.Name(r.SelectedMethod),
            r.FallbackMethod is { } fallback ? ForecastComputation.Name(fallback) : null, r.ValidationRmsse)).ToList();
    }
}
