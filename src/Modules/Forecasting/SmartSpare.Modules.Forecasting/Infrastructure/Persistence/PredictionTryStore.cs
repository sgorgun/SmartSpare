using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Domain.Planning;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;
using SmartSpare.Modules.Forecasting.Infrastructure.Runs;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

/// <summary>
/// The data access of "try a series" (8g2d): the hub and category codes Forecasting's copies know, the latest training's
/// serving decisions and model, the planning policy, and the record of each call through <c>forecast.record_prediction_try</c>
/// (the database twin of <c>Forecasting.Prediction.Try</c>). Nothing of the series is stored.
/// </summary>
internal sealed partial class PredictionTryStore(ForecastingDbContext db, IModelStore models, ILogger<PredictionTryStore> logger)
{
    /// <summary>The stored code of a hub Forecasting knows and has not archived (any letter case), or null.</summary>
    public async Task<string?> HubAsync(string code, CancellationToken cancellationToken) =>
        (await db.Database.SqlQueryRaw<string>(
                "SELECT code AS \"Value\" FROM forecast.warehouse_copy WHERE upper(code) = upper(@code) AND NOT is_archived ORDER BY warehouse_id LIMIT 1",
                new NpgsqlParameter<string>("code", code))
            .ToListAsync(cancellationToken).ConfigureAwait(false)).SingleOrDefault();

    /// <summary>The stored code of a category of a part Forecasting knows (any letter case), or null.</summary>
    public async Task<string?> CategoryAsync(string code, CancellationToken cancellationToken) =>
        (await db.Database.SqlQueryRaw<string>(
                "SELECT category_code AS \"Value\" FROM forecast.part_snapshot WHERE upper(category_code) = upper(@code) ORDER BY category_code LIMIT 1",
                new NpgsqlParameter<string>("code", code))
            .ToListAsync(cancellationToken).ConfigureAwait(false)).SingleOrDefault();

    public Task<RunServing?> ServingAsync(CancellationToken cancellationToken) => RunServing.LoadAsync(db, cancellationToken);

    public Task<PlanningPolicy> PolicyAsync(CancellationToken cancellationToken) =>
        db.Set<PlanningPolicy>().AsNoTracking().SingleAsync(cancellationToken);

    /// <summary>
    /// The model's 12-week forecast of the series, with the given hub and category, brand UNKNOWN (as for a part without
    /// one in training), no peer demand, and the season position of its weeks; null when the model file is missing or fails
    /// its hash check (logged, as in a run).
    /// </summary>
    public async Task<double[]?> ModelForecastAsync(
        int versionId, IReadOnlyList<double> history, DemandClass demandClass, TrainingWindow window, string? hub, string? category, CancellationToken cancellationToken)
    {
        byte[] content;
        try
        {
            content = await models.LoadAsync(versionId, cancellationToken).ConfigureAwait(false);
        }
        catch (ModelArtifactException unavailable)
        {
            LogModelUnavailable(unavailable, versionId);
            return null;
        }

        var settings = await ForecastComputation.ModelSettingsAsync(db, versionId, cancellationToken).ConfigureAwait(false);
        var calendar = settings.Features.HasFlag(FeatureGroups.Calendar)
            ? await TrainingData.LoadCalendarAsync(db, cancellationToken).ConfigureAwait(false)
            : null;
        var context = new SeriesContext(
            hub ?? Unknown, settings.Features.HasFlag(FeatureGroups.Category) ? category ?? Unknown : "ALL", Unknown, demandClass, window.FirstSeasonPosition,
            Peers: null, Calendar: calendar);
        var rows = FeatureBuilder.ForecastRows(0, history, context, history.Count, SeriesTrial.Horizon, BacktestDesign.Weekly.SeasonalPeriod);
        return [.. FastTreeModel.Predict(content, rows).Select(p => Math.Max(0, (double)p))];
    }

    /// <summary>Records the call for the signed-in user; the function refuses a user without Forecasting.Prediction.Try (SS301).</summary>
    public async Task<long> RecordAsync(int weeks, DemandClass demandClass, ForecastMethodKind method, bool modelCompared, CancellationToken cancellationToken) =>
        (await db.Database.SqlQueryRaw<long>(
                "SELECT forecast.record_prediction_try(@weeks, @class, @method::forecast.forecast_method, @compared) AS \"Value\"",
                new NpgsqlParameter<int>("weeks", weeks),
                new NpgsqlParameter<string>("class", DemandClassifier.Code(demandClass)),
                new NpgsqlParameter<string>("method", ForecastComputation.Name(ModelTrainer.ToStored(method))),
                new NpgsqlParameter<bool>("compared", modelCompared))
            .ToListAsync(cancellationToken).ConfigureAwait(false)).Single();

    /// <summary>What a training stores for a hub, category or brand it does not know.</summary>
    private const string Unknown = "UNKNOWN";

    [LoggerMessage(EventId = 8204, Level = LogLevel.Warning, Message = "Try a series: the model file of version {VersionId} is missing or fails its hash check; the series is served by its class's baseline without a comparison.")]
    private partial void LogModelUnavailable(Exception exception, int versionId);
}
