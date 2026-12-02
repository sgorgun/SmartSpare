using System.ComponentModel;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Inventory;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Modules.Inventory.Domain.Stock;
using SmartSpare.Modules.Inventory.Infrastructure.Persistence;
using SmartSpare.Modules.Inventory.Infrastructure.Queries;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Inventory.Features.Demand;

/// <summary>Flags a demand line as exceptional (US08, #104).</summary>
internal sealed record FlagExceptionalDemandCommand(ExceptionalDemandChange Request) : ICommand;

/// <summary>Removes the exceptional-demand flag of a line (US08, #104).</summary>
internal sealed record UnflagExceptionalDemandCommand(ExceptionalDemandChange Request) : ICommand;

internal sealed class FlagExceptionalDemandCommandValidator : AbstractValidator<FlagExceptionalDemandCommand>
{
    public FlagExceptionalDemandCommandValidator() => RuleFor(c => c.Request).SetValidator(new ExceptionalDemandChangeValidator());
}

internal sealed class UnflagExceptionalDemandCommandValidator : AbstractValidator<UnflagExceptionalDemandCommand>
{
    public UnflagExceptionalDemandCommandValidator() => RuleFor(c => c.Request).SetValidator(new ExceptionalDemandChangeValidator());
}

/// <summary>
/// Flags and unflags exceptional demand (US08, #104). The rules (<see cref="ExceptionalDemandRules"/>) give the readable error
/// first; <c>inventory.flag_exceptional_demand</c> and <c>inventory.unflag_exceptional_demand</c> check the permission again and
/// write the reason into the audit trail. Either changes the week of the line, so <c>inventory.demand-publish</c> sends it to
/// Forecasting again with the line left out or back in.
/// </summary>
internal sealed class ExceptionalDemandHandler(ExceptionalDemandStore store)
    : ICommandHandler<FlagExceptionalDemandCommand>, ICommandHandler<UnflagExceptionalDemandCommand>
{
    public async Task<Result> Handle(FlagExceptionalDemandCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var request = command.Request;
        var reason = ExceptionalDemandRules.Reason(request.Reason);
        if (reason.IsFailure)
        {
            return reason.Error;
        }

        var (exists, isDemand, isFlagged) = await store.StateAsync(request.MovementId, request.OccurredAt, cancellationToken).ConfigureAwait(false);
        var allowed = ExceptionalDemandRules.CanFlag(exists, isDemand, isFlagged);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        await store.FlagAsync(request.MovementId, request.OccurredAt, reason.Value, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    public async Task<Result> Handle(UnflagExceptionalDemandCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var request = command.Request;
        var reason = ExceptionalDemandRules.Reason(request.Reason);
        if (reason.IsFailure)
        {
            return reason.Error;
        }

        var (exists, _, isFlagged) = await store.StateAsync(request.MovementId, request.OccurredAt, cancellationToken).ConfigureAwait(false);
        var allowed = ExceptionalDemandRules.CanUnflag(exists, isFlagged);
        if (allowed.IsFailure)
        {
            return allowed;
        }

        await store.UnflagAsync(request.MovementId, request.OccurredAt, reason.Value, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }
}

internal static class ExceptionalDemandEndpoints
{
    private const string Rules =
        " A flagged line is left out of Forecasting's demand series (the week is published again within 15 minutes) and of the "
        + "marts; unflagging brings it back. Flag and unflag need the user's reason (5 to 300 characters), which goes into the audit "
        + "trail. Permission Inventory.Demand.Flag, checked again in the database.";

    private static readonly ExceptionalDemandCandidate CandidateExample = new(
        48211, new DateTimeOffset(2026, 10, 14, 9, 30, 0, TimeSpan.Zero), 1, "VLN", 1042, "RE504836", "Engine oil filter", "ISSUE_SALE",
        120m, 4.2m, 6.1m, 19.0m);

    private static readonly ExceptionalDemandFlag FlagExample = new(
        48211, new DateTimeOffset(2026, 10, 14, 9, 30, 0, TimeSpan.Zero), "VLN", 1042, "RE504836", "Engine oil filter", 120m,
        "One-off export order", "manual", new DateTimeOffset(2026, 10, 20, 8, 0, 0, TimeSpan.Zero));

    public static void Map(IEndpointRouteBuilder v1)
    {
        v1.MapGet("/exceptional-demand/candidates", async (
                [Description("Only this hub; all hubs when left out.")] short? warehouseId,
                [Description("At most this many lines, 1 to 500 (default 100).")] int? limit,
                IQueryHandler<ListExceptionalDemandCandidatesQuery, IReadOnlyList<ExceptionalDemandCandidate>> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new ListExceptionalDemandCandidatesQuery(warehouseId, Limit(limit)), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Inventory.Demand.Flag)
            .WithTags("Exceptional demand")
            .WithName("ListExceptionalDemandCandidates")
            .WithSummary("Lists the demand lines that look exceptional.")
            .WithDescription(
                "Demand lines of the last 24 months above the mean + 3σ of their part's demand lines (at least 8 lines), not yet flagged, "
                + "highest z-score first (US08)." + Rules)
            .Produces<IReadOnlyList<ExceptionalDemandCandidate>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithResponseExample(StatusCodes.Status200OK, new[] { CandidateExample });

        v1.MapGet("/exceptional-demand", async (
                [Description("Only this hub; all hubs when left out.")] short? warehouseId,
                [Description("At most this many lines, 1 to 500 (default 100).")] int? limit,
                IQueryHandler<ListExceptionalDemandFlagsQuery, IReadOnlyList<ExceptionalDemandFlag>> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new ListExceptionalDemandFlagsQuery(warehouseId, Limit(limit)), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Inventory.Demand.Flag)
            .WithTags("Exceptional demand")
            .WithName("ListExceptionalDemandFlags")
            .WithSummary("Lists the demand lines flagged as exceptional.")
            .WithDescription("Newest flag first, with the reason and how it was detected." + Rules)
            .Produces<IReadOnlyList<ExceptionalDemandFlag>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithResponseExample(StatusCodes.Status200OK, new[] { FlagExample });

        v1.MapPost("/exceptional-demand/flag", async (ExceptionalDemandChange request, ICommandHandler<FlagExceptionalDemandCommand> handler, CancellationToken cancellationToken) =>
            {
                var result = await handler.Handle(new FlagExceptionalDemandCommand(request), cancellationToken).ConfigureAwait(false);
                return result.IsSuccess ? Results.NoContent() : result.Error.ToProblem();
            })
            .RequireAuthorization(Permissions.Inventory.Demand.Flag)
            .WithTags("Exceptional demand")
            .WithName("FlagExceptionalDemand")
            .WithSummary("Flags a demand line as exceptional.")
            .WithDescription(
                "The line is named by its movement id and time, as the candidates return them. Only a demand movement can be flagged "
                + "(422 Inventory.NotDemand); an unknown line is 404 Inventory.DemandLineNotFound, a flagged one 409 Inventory.DemandAlreadyFlagged." + Rules)
            .Accepts<ExceptionalDemandChange>("application/json")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithRequestExample(new ExceptionalDemandChange(48211, CandidateExample.OccurredAt, "One-off export order"))
            .WithResponseExample(StatusCodes.Status404NotFound, OpenApiConventions.Problem(ExceptionalDemandRules.NotFound))
            .WithResponseExample(StatusCodes.Status409Conflict, OpenApiConventions.Problem(ExceptionalDemandRules.AlreadyFlagged))
            .WithResponseExample(StatusCodes.Status422UnprocessableEntity, OpenApiConventions.Problem(ExceptionalDemandRules.NotDemand));

        v1.MapPost("/exceptional-demand/unflag", async (ExceptionalDemandChange request, ICommandHandler<UnflagExceptionalDemandCommand> handler, CancellationToken cancellationToken) =>
            {
                var result = await handler.Handle(new UnflagExceptionalDemandCommand(request), cancellationToken).ConfigureAwait(false);
                return result.IsSuccess ? Results.NoContent() : result.Error.ToProblem();
            })
            .RequireAuthorization(Permissions.Inventory.Demand.Flag)
            .WithTags("Exceptional demand")
            .WithName("UnflagExceptionalDemand")
            .WithSummary("Removes the exceptional-demand flag of a line.")
            .WithDescription("A line that is not flagged is 404 Inventory.DemandNotFlagged; an unknown line 404 Inventory.DemandLineNotFound." + Rules)
            .Accepts<ExceptionalDemandChange>("application/json")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithRequestExample(new ExceptionalDemandChange(48211, CandidateExample.OccurredAt, "Order turned out to be regular"))
            .WithResponseExample(StatusCodes.Status404NotFound, OpenApiConventions.Problem(ExceptionalDemandRules.NotFlagged));
    }

    private static int Limit(int? limit) => Math.Clamp(limit ?? ExceptionalDemandLimits.DefaultLimit, 1, ExceptionalDemandLimits.MaxLimit);
}
