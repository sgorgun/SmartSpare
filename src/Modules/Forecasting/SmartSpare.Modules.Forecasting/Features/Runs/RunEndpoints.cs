using System.ComponentModel;
using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;
using SmartSpare.Modules.Forecasting.Infrastructure.Runs;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Forecasting.Features.Runs;

/// <summary>Requests a forecast run: a new pending run, or the active one (ADR 0035).</summary>
internal sealed record StartForecastRunCommand : ICommand<long>;

/// <summary>
/// Requests a forecast run (ADR 0035): <c>forecast.start_forecast_run</c> checks <c>Forecasting.Run.Start</c> again in the
/// database and returns the active run when one is pending or running, so a second request never starts a parallel run.
/// </summary>
internal sealed class StartForecastRunHandler(ForecastRunStore runs) : ICommandHandler<StartForecastRunCommand, long>
{
    public async Task<Result<long>> Handle(StartForecastRunCommand command, CancellationToken cancellationToken) =>
        await runs.StartAsync(cancellationToken).ConfigureAwait(false);
}

/// <summary>The forecast run endpoints under <c>/api/v1/forecasting/runs</c> (ADR 0035, PR 8g2b2).</summary>
internal static class RunEndpoints
{
    private const string Rules =
        " A run asks Inventory and Fleet for a planning snapshot (up to 10 minutes), then forecasts every hub and part with the "
        + "planning policy, so it is asynchronous: the request answers 202 with the run's address, and GET /runs/{id} reports its "
        + "state: Pending, Running, Succeeded or Failed (with the reason in plain language). At most one run is pending or running; "
        + "a request while one is active returns that run (202, the same address). A run whose worker stopped is resumed by the next "
        + "worker; a run interrupted three times fails. Starting needs Forecasting.Run.Start (planners, administrators), which the "
        + "database checks too (SS301); reading needs Forecasting.Forecast.View.";

    private static readonly ForecastRunDto Example = new(41, "Pending", "user", new DateTimeOffset(2026, 12, 7, 7, 30, 0, TimeSpan.Zero), null, null, 0, 12,
        new DateOnly(2026, 12, 7), null, null);

    public static void Map(IEndpointRouteBuilder v1)
    {
        v1.MapPost("/runs", async (
                ICommandHandler<StartForecastRunCommand, long> start, IQueryHandler<GetForecastRunQuery, ForecastRunDto> read, ForecastRunTrigger trigger,
                CancellationToken cancellationToken) =>
            {
                var started = await start.Handle(new StartForecastRunCommand(), cancellationToken).ConfigureAwait(false);
                if (started.IsFailure)
                {
                    return started.Error.ToProblem();
                }

                // After the request's transaction committed, so the worker sees the run.
                trigger.Signal();
                var run = await read.Handle(new GetForecastRunQuery(started.Value), cancellationToken).ConfigureAwait(false);
                return run.IsFailure
                    ? run.Error.ToProblem()
                    : Results.Accepted(string.Create(CultureInfo.InvariantCulture, $"/api/v1/forecasting/runs/{started.Value}"), run.Value);
            })
            .RequireAuthorization(Permissions.Forecasting.Run.Start)
            .WithName("StartForecastRun")
            .WithSummary("Requests a forecast run.")
            .WithDescription("Answers 202 Accepted with a Location header to GET /runs/{id}; no body is needed." + Rules)
            .Produces<ForecastRunDto>(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithResponseExample(StatusCodes.Status202Accepted, Example);

        v1.MapGet("/runs/{id:long}", async (
                [Description("Run id, from the Location header of POST /runs.")] long id,
                IQueryHandler<GetForecastRunQuery, ForecastRunDto> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new GetForecastRunQuery(id), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Forecasting.Forecast.View)
            .WithName("GetForecastRun")
            .WithSummary("Reads a forecast run's state.")
            .WithDescription("Pending, Running, Succeeded or Failed, with the timestamps, the attempts and, on failure, the reason. A run that does not exist is 404 Forecasting.RunNotFound." + Rules)
            .Produces<ForecastRunDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithResponseExample(StatusCodes.Status200OK, Example with { Status = "Succeeded", StartedAt = Example.RequestedAt.AddSeconds(2), FinishedAt = Example.RequestedAt.AddSeconds(9), Attempts = 1, SeriesCount = 7219 })
            .WithResponseExample(StatusCodes.Status404NotFound, OpenApiConventions.Problem(ForecastRunQueryHandler.NotFound));
    }
}
