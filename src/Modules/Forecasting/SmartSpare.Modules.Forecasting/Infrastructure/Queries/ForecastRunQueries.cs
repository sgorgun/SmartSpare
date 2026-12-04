using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Queries;

/// <summary>One forecast run's state.</summary>
internal sealed record GetForecastRunQuery(long Id) : IQuery<ForecastRunDto>;

/// <summary>Reads a forecast run's state for <c>GET /api/v1/forecasting/runs/{id}</c> (ADR 0035).</summary>
internal sealed class ForecastRunQueryHandler(ForecastingDbContext db) : IQueryHandler<GetForecastRunQuery, ForecastRunDto>
{
    public static readonly Error NotFound = Error.NotFound("Forecasting.RunNotFound", "The forecast run does not exist.");

    public async Task<Result<ForecastRunDto>> Handle(GetForecastRunQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var run = await db.Set<ForecastRun>().AsNoTracking().Where(r => r.Id == query.Id).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return run is null ? NotFound : Dto(run);
    }

    internal static ForecastRunDto Dto(ForecastRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return new ForecastRunDto(run.Id, run.Status.ToString(), run.TriggeredBy, run.RequestedAt, run.Status == RunStatus.Pending ? null : run.StartedAt,
            run.FinishedAt, run.Attempts, run.HorizonWeeks, run.FirstWeek, run.SeriesCount, run.ErrorMessage);
    }
}
