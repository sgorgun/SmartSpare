using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Queries;

/// <summary>The model versions, newest first.</summary>
internal sealed record ListModelsQuery : IQuery<IReadOnlyList<ModelVersionSummary>>;

/// <summary>One model version with its backtest figures.</summary>
internal sealed record GetModelQuery(int Id) : IQuery<ModelVersionDetails>;

/// <summary>
/// Reads the model versions, their benchmark rows and the methods their series chose (ADR 0034, STAGE_8_PLAN 4.4 and 15.16);
/// the shares are counted by <see cref="MethodChoices"/>.
/// </summary>
internal sealed class ModelQueryHandler(ForecastingDbContext db)
    : IQueryHandler<ListModelsQuery, IReadOnlyList<ModelVersionSummary>>, IQueryHandler<GetModelQuery, ModelVersionDetails>
{
    public static readonly Error NotFound = Error.NotFound("Forecasting.ModelNotFound", "The model version does not exist.");

    private static readonly Dictionary<ForecastMethod, ForecastMethodKind> Kinds =
        Enum.GetValues<ForecastMethodKind>().ToDictionary(ModelTrainer.ToStored);

    public async Task<Result<IReadOnlyList<ModelVersionSummary>>> Handle(ListModelsQuery query, CancellationToken cancellationToken)
    {
        var versions = await db.Set<MlModelVersion>().AsNoTracking().OrderByDescending(v => v.Id).Take(200)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var ids = versions.Select(v => v.Id).ToList();
        var choices = await ChoicesAsync(db.Set<BacktestSeries>().Where(s => ids.Contains(s.ModelVersionId)), cancellationToken).ConfigureAwait(false);
        return versions.Select(v => Summary(v, choices.GetValueOrDefault(v.Id) ?? [])).ToList();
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
        var choices = (await ChoicesAsync(db.Set<BacktestSeries>().Where(s => s.ModelVersionId == version.Id), cancellationToken).ConfigureAwait(false))
            .GetValueOrDefault(version.Id) ?? [];
        var methods = MethodChoices.Counts(choices).Where(c => c.Class is not null)
            .Select(c => new ModelMethodChoice(Name(ModelTrainer.ToStored(c.Method)), c.Series, c.ByClassFallback, Round(c.Share), MethodChoices.UsesModel(c.Method)))
            .ToList();
        var importance = await db.Set<FeatureImportanceRow>().AsNoTracking().Where(f => f.ModelVersionId == version.Id).OrderBy(f => f.Rank)
            .Select(f => new ModelFeatureImportance(f.Feature, f.Rank, f.RmseIncrease, f.RmseIncreaseStd))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var record = version.DataSha256 is null && version.GitCommit is null && version.Seed is null
            ? null
            : new ModelReproducibility(version.GitCommit, version.DataSha256?.Trim(), version.Seed);
        var gate = await db.Set<PolicyGateRow>().AsNoTracking().Where(g => g.ModelVersionId == version.Id).Select(g => g.Passed)
            .FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return new ModelVersionDetails(Summary(version, choices), version.Hyperparameters, version.TrainingFrom, version.TrainingTo,
            version.HoldoutFrom, version.HoldoutTo, version.PinnedBy, version.PinnedAt, benchmarks, methods, record, importance, gate);
    }

    /// <summary>The methods the series of each version chose, by version.</summary>
    private static async Task<Dictionary<int, List<MethodChoice>>> ChoicesAsync(IQueryable<BacktestSeries> series, CancellationToken cancellationToken)
    {
        var rows = await series.AsNoTracking().OrderBy(s => s.ModelVersionId).ThenBy(s => s.WarehouseId).ThenBy(s => s.GroupId)
            .Select(s => new { s.ModelVersionId, s.DemandClassCode, s.SelectedMethod, s.ByClassFallback })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.GroupBy(r => r.ModelVersionId).ToDictionary(
            g => g.Key,
            g => g.Select(r => new MethodChoice(DemandClassifier.Parse(r.DemandClassCode), Kinds[r.SelectedMethod], r.ByClassFallback)).ToList());
    }

    private static ModelVersionSummary Summary(MlModelVersion v, IReadOnlyList<MethodChoice> choices)
    {
        var share = MethodChoices.Shares(choices).FirstOrDefault(s => s.Class is not null);
        return new(
            v.Id, v.VersionLabel, Name(v.Algorithm), v.DemandClassCode, v.Status.ToString().ToLowerInvariant(),
            v.Rmsse, v.Mase, v.TrainedAt, v.PromotedAt, v.IsPinned, v.ArtifactSha256?.Trim(),
            share?.Series, share is null ? null : Round(share.Share), share?.SmallSample ?? false);
    }

    private static decimal Round(double value) => Math.Round((decimal)value, 4);

    /// <summary>The stored name of a method (<c>forecast.forecast_method</c>).</summary>
    private static string Name(ForecastMethod method) => method switch
    {
        ForecastMethod.TsbFasttree => "tsb_fasttree",
        _ => method.ToString().ToLowerInvariant(),
    };
}
