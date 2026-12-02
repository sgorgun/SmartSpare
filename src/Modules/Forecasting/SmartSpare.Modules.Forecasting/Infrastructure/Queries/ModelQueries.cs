using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Queries;

/// <summary>The model versions, newest first.</summary>
internal sealed record ListModelsQuery : IQuery<IReadOnlyList<ModelVersionSummary>>;

/// <summary>One model version with its backtest figures.</summary>
internal sealed record GetModelQuery(int Id) : IQuery<ModelVersionDetails>;

/// <summary>Reads the model versions and their benchmark rows (ADR 0034, STAGE_8_PLAN 4.4).</summary>
internal sealed class ModelQueryHandler(ForecastingDbContext db)
    : IQueryHandler<ListModelsQuery, IReadOnlyList<ModelVersionSummary>>, IQueryHandler<GetModelQuery, ModelVersionDetails>
{
    public static readonly Error NotFound = Error.NotFound("Forecasting.ModelNotFound", "The model version does not exist.");

    public async Task<Result<IReadOnlyList<ModelVersionSummary>>> Handle(ListModelsQuery query, CancellationToken cancellationToken)
    {
        var versions = await db.Set<MlModelVersion>().AsNoTracking().OrderByDescending(v => v.Id).Take(200)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return versions.Select(Summary).ToList();
    }

    public async Task<Result<ModelVersionDetails>> Handle(GetModelQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var version = await db.Set<MlModelVersion>().AsNoTracking().SingleOrDefaultAsync(v => v.Id == query.Id, cancellationToken).ConfigureAwait(false);
        if (version is null)
        {
            return NotFound;
        }

        var rows = await db.Set<BenchmarkResult>().AsNoTracking().Where(b => b.ModelVersionId == version.Id)
            .OrderBy(b => b.OriginSet).ThenBy(b => b.Rmsse)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var benchmarks = rows.Select(b => new ModelBenchmark(Name(b.Method), b.OriginSet, b.SeriesCount, b.Rmsse, b.Mase, b.Bias)).ToList();
        return new ModelVersionDetails(Summary(version), version.Hyperparameters, version.TrainingFrom, version.TrainingTo,
            version.HoldoutFrom, version.HoldoutTo, version.PinnedBy, version.PinnedAt, benchmarks);
    }

    private static ModelVersionSummary Summary(MlModelVersion v) => new(
        v.Id, v.VersionLabel, Name(v.Algorithm), v.DemandClassCode, v.Status.ToString().ToLowerInvariant(),
        v.Rmsse, v.Mase, v.TrainedAt, v.PromotedAt, v.IsPinned, v.ArtifactSha256?.Trim());

    /// <summary>The stored name of a method (<c>forecast.forecast_method</c>).</summary>
    private static string Name(ForecastMethod method) => method.ToString().ToLowerInvariant();
}
