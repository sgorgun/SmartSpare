using System.Threading.RateLimiting;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SmartSpare.ApiContracts;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Forecasting.Features.Predictions;

/// <summary>Forecasts a weekly history typed in by the user (STAGE_8_PLAN 15.11, PR 8g2d).</summary>
internal sealed record TrySeriesCommand(PredictionRequest Request) : ICommand<PredictionResult>;

internal sealed class TrySeriesCommandValidator : AbstractValidator<TrySeriesCommand>
{
    public TrySeriesCommandValidator() => RuleFor(c => c.Request).NotNull().SetValidator(new PredictionRequestValidator());
}

/// <summary>
/// "Try a series" (STAGE_8_PLAN 15.11 and 15.36): the series is classified and served as its class serves, which is the
/// class's best baseline unless the gate promoted the class's choice; the model's own forecast and the TSB + model mean are
/// returned beside it for comparison, so the model visibly takes new input without bypassing the gate. The hub and category
/// must be known to Forecasting's copies. The call is recorded through <c>forecast.record_prediction_try</c>, which checks
/// <c>Forecasting.Prediction.Try</c> again (the DB twin), and logged as structured input and output records (15.8).
/// </summary>
internal sealed partial class TrySeriesHandler(PredictionTryStore store, TimeProvider time, ILogger<TrySeriesHandler> logger)
    : ICommandHandler<TrySeriesCommand, PredictionResult>
{
    public const string NotPromoted = "not promoted by the gate — for comparison";
    public const string PromotedLabel = "promoted by the gate";

    public static readonly Error NoTraining = Error.Conflict(
        "Forecasting.NoTraining", "No training has stored its results yet, so there is no model or class baseline to forecast with. Run the training (forecasting.train) first.");

    public async Task<Result<PredictionResult>> Handle(TrySeriesCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var request = command.Request;
        var history = request.Weeks.Select(w => (double)w).ToList();
        var leadTime = (double?)request.LeadTimeWeeks;
        var nonZero = history.Count(w => w > 0);
        LogInputs(history.Count, nonZero, request.Hub, request.Category, leadTime);

        string? hub = null;
        if (!string.IsNullOrWhiteSpace(request.Hub) && (hub = await store.HubAsync(request.Hub.Trim(), cancellationToken).ConfigureAwait(false)) is null)
        {
            return Error.Validation("Forecasting.UnknownHub",
                $"Forecasting does not know a hub with the code '{request.Hub.Trim()}'. Use the code of an active hub, e.g. KLP, or leave the hub empty.");
        }

        string? category = null;
        if (!string.IsNullOrWhiteSpace(request.Category) && (category = await store.CategoryAsync(request.Category.Trim(), cancellationToken).ConfigureAwait(false)) is null)
        {
            return Error.Validation("Forecasting.UnknownCategory",
                $"Forecasting does not know a part category with the code '{request.Category.Trim()}'. Use the category code of a part in the catalogue, or leave it empty.");
        }

        if (await store.ServingAsync(cancellationToken).ConfigureAwait(false) is not { } serving)
        {
            return NoTraining;
        }

        var demandClass = SeriesTrial.Classify(history);
        var window = TrainingWindow.EndingBefore(time.GetUtcNow(), history.Count);
        var model = await store.ModelForecastAsync(serving.TrainingVersionId, history, demandClass, window, hub, category, cancellationToken).ConfigureAwait(false);
        var served = serving.ForTypedSeries(demandClass);
        if (model is null && MethodChoices.UsesModel(served.Method))
        {
            served = serving.Unseen(demandClass);   // never served as the model when the model file is unavailable (15.8)
        }

        var policy = await store.PolicyAsync(cancellationToken).ConfigureAwait(false);
        var trial = SeriesTrial.Forecast(
            history, demandClass, new TrialServing(served.Method, served.Choice, served.Sigma, served.Quantiles), model, leadTime,
            (double)policy.ServiceLevel, policy.ReviewWeeks);
        await store.RecordAsync(history.Count, demandClass, served.Method, model is not null, cancellationToken).ConfigureAwait(false);

        var result = Map(trial, window, serving.TrainingVersionId, hub, category, leadTime, policy.ServiceLevel, policy.ReviewWeeks);
        var classCode = DemandClassifier.Code(demandClass);
        var total = trial.Weeks.Sum(w => w.Forecast);
        LogOutputs(classCode, result.Method, trial.Promoted, model is not null, total);
        return result;
    }

    internal static PredictionResult Map(
        TrialForecast trial, TrainingWindow window, int modelVersionId, string? hub, string? category, double? leadTime, decimal serviceLevel, int reviewWeeks)
    {
        var weeks = trial.Weeks.Select(w => new PredictionWeek(
            w.Week, window.WeekStart(window.Weeks + w.Week - 1), Qty(w.Forecast), Qty(w.Lower), Qty(w.Upper))).ToList();
        var plan = trial.Plan is { } figures && leadTime is { } lead
            ? new PredictionPlan((decimal)lead, serviceLevel, reviewWeeks, Qty(figures.MeanWeeklyDemand), Qty(figures.SafetyStock), Qty(figures.ReorderPoint))
            : null;
        var modelPromoted = trial.Promoted && MethodChoices.UsesModel(trial.Method);
        var label = modelPromoted ? PromotedLabel : NotPromoted;
        var comparison = trial.Model is { } own && trial.TsbModelMean is { } mean
            ? new PredictionComparison(label, modelPromoted, modelVersionId, [.. own.Select(Qty)], [.. mean.Select(Qty)])
            : null;
        var limitations = new List<string>
        {
            "The model sees no peer demand for a typed-in series: the demand of other parts of the same hub and category is unknown to it.",
            "The brand is unknown, so the model treats the series as a part without a brand.",
        };
        if (hub is null)
        {
            limitations.Add("No hub was given, so the model treats the hub as unknown.");
        }

        if (category is null)
        {
            limitations.Add("No category was given, so the model treats the category as unknown.");
        }

        if (comparison is null)
        {
            limitations.Add("The model file is unavailable, so there is no model forecast to compare with; run the training again.");
        }

        var servedBy = trial.Promoted
            ? "the class's choice: the gate promoted it for this demand class"
            : "the class's best baseline: the gate has not promoted the model for this demand class";
        return new PredictionResult(trial.Class.ToString(), MethodName(trial.Method), servedBy, weeks, plan, comparison, limitations);
    }

    private static string MethodName(ForecastMethodKind method) =>
        Infrastructure.Runs.ForecastComputation.Name(Infrastructure.Ml.ModelTrainer.ToStored(method));

    private static decimal Qty(double value) => Math.Round((decimal)Math.Max(0, value), 3);

    // The structured records of STAGE_8_PLAN 15.8 for a try: what came in (no series values) and what was served.
    [LoggerMessage(EventId = 8201, Level = LogLevel.Information,
        Message = "Try a series inputs: {Weeks} weeks, {NonZeroWeeks} with demand, hub {Hub}, category {Category}, lead time {LeadTimeWeeks} weeks.")]
    private partial void LogInputs(int weeks, int nonZeroWeeks, string? hub, string? category, double? leadTimeWeeks);

    [LoggerMessage(EventId = 8202, Level = LogLevel.Information,
        Message = "Try a series outputs: class {DemandClass}, served by {Method} (promoted {Promoted}), model compared {ModelCompared}, 12-week total {Total:0.###}.")]
    private partial void LogOutputs(string demandClass, string method, bool promoted, bool modelCompared, double total);
}

/// <summary>The endpoint <c>POST /api/v1/forecasting/predictions</c> (PR 8g2d).</summary>
internal static class TrySeriesEndpoint
{
    public const string RateLimitPolicy = "forecasting-try";

    private const string Rules =
        " The series is weekly demand, oldest week first, its last value being the last complete week before the current one "
        + "(Europe/Vilnius). It is classified (SBC) and served as its class serves: the class's best baseline, or the class's choice "
        + "only where the gate (ADR 0034 amendment 6) promoted it; the interval is that policy's 80 % interval. The ML model's own "
        + "forecast and the TSB + model mean come beside it under Comparison, labelled \"not promoted by the gate — for comparison\" "
        + "unless the gate promoted the model for the class. With a lead time, the safety stock and reorder point of the planning "
        + "policy follow. Limits: 1 to 260 weeks, at least one above zero, a body of at most 64 KB and 10 calls a minute per user "
        + "(429 beyond). Nothing of the series is stored; the call is recorded (who, when, how many weeks, the method served) and "
        + "kept 90 days. Needs Forecasting.Prediction.Try (planners, administrators), which the database checks too (SS301).";

    private static readonly PredictionRequest RequestExample = new([0, 2, 0, 0, 3, 0, 1, 0, 0, 4, 0, 2, 0, 0, 1, 0], "KLP", "FILTER", 2);

    private static readonly PredictionResult ResponseExample = new(
        "Intermittent", "tsb", "the class's best baseline: the gate has not promoted the model for this demand class",
        [.. Enumerable.Range(1, 12).Select(w => new PredictionWeek(w, new DateOnly(2026, 12, 7).AddDays(7 * (w - 1)), 0.81m, 0m, 2.6m))],
        new PredictionPlan(2m, 0.950m, 1, 0.81m, 2.12m, 3.74m),
        new PredictionComparison(TrySeriesHandler.NotPromoted, false, 41,
            [.. Enumerable.Repeat(0.94m, 12)], [.. Enumerable.Repeat(0.875m, 12)]),
        ["The model sees no peer demand for a typed-in series: the demand of other parts of the same hub and category is unknown to it.",
         "The brand is unknown, so the model treats the series as a part without a brand."]);

    public static IServiceCollection AddTrySeriesRateLimit(this IServiceCollection services) =>
        services.AddRateLimiter(options => options.AddPolicy(RateLimitPolicy, http => RateLimitPartition.GetFixedWindowLimiter(
            http.User.FindFirst(AppClaimTypes.Subject)?.Value ?? http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = PredictionLimits.PermitsPerMinute, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 })));

    public static void Map(IEndpointRouteBuilder v1)
    {
        v1.MapPost("/predictions", async (PredictionRequest request, ICommandHandler<TrySeriesCommand, PredictionResult> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new TrySeriesCommand(request), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Forecasting.Prediction.Try)
            .RequireRateLimiting(RateLimitPolicy)
            .WithMetadata(new RequestSizeLimitAttribute(PredictionLimits.MaxRequestBytes))
            .WithName("TrySeries")
            .WithSummary("Forecasts a weekly demand history typed in by the user (try a series).")
            .WithDescription(
                "Answers 200 with the 12-week forecast, how it was served, the model's forecast for comparison and what the forecast cannot "
                + "know about a typed-in series. 400 when the history breaks a limit or the hub or category is unknown (in plain language); "
                + "409 Forecasting.NoTraining before the first training; 413 above 64 KB; 429 above 10 calls a minute." + Rules)
            .Accepts<PredictionRequest>("application/json")
            .Produces<PredictionResult>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status413PayloadTooLarge)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithRequestExample(RequestExample)
            .WithResponseExample(StatusCodes.Status200OK, ResponseExample)
            .WithResponseExample(StatusCodes.Status409Conflict, OpenApiConventions.Problem(TrySeriesHandler.NoTraining));
    }
}
