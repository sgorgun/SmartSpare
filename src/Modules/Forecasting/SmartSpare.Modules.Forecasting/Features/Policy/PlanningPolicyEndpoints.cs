using System.ComponentModel;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Domain.Planning;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;
using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Forecasting.Features.Policy;

/// <summary>Changes the planning policy with the version read (If-Match).</summary>
internal sealed record SetPlanningPolicyCommand(PlanningPolicyWrite Request, uint? Version) : ICommand<PlanningPolicyDto>;

internal sealed class SetPlanningPolicyCommandValidator : AbstractValidator<SetPlanningPolicyCommand>
{
    public SetPlanningPolicyCommandValidator() => RuleFor(c => c.Request).SetValidator(new PlanningPolicyWriteValidator());
}

/// <summary>
/// Changes the planning policy (STAGE_8_PLAN 5.1, PR 8g2a): needs <c>Forecasting.Policy.Edit</c>, which the database checks too
/// (<c>util.trg_require_write_permission</c>), and the version read, so a concurrent change is never overwritten; the audit
/// trigger records the change. The next forecast run uses it.
/// </summary>
internal sealed class SetPlanningPolicyHandler(ForecastingDbContext db, IUnitOfWork<ForecastingDbContext> unitOfWork)
    : ICommandHandler<SetPlanningPolicyCommand, PlanningPolicyDto>
{
    public async Task<Result<PlanningPolicyDto>> Handle(SetPlanningPolicyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (PlanningPolicy.CheckChange(command.Version) is { } refused)
        {
            return refused;
        }

        var policy = await db.Set<PlanningPolicy>().SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (policy is null)
        {
            return PlanningPolicy.Missing;
        }

        // The version read: a concurrent change fails the UPDATE (409).
        db.Entry(policy).Property<uint>("xmin").OriginalValue = command.Version!.Value;
        var changed = policy.Change(command.Request.ServiceLevel, command.Request.ReviewWeeks, command.Request.HorizonWeeks);
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        db.Entry(policy).Property(p => p.UpdatedAt).IsModified = true;   // checks If-Match and gives a new version even if nothing changed
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return (await PlanningPolicyQueryHandler.ReadAsync(db, cancellationToken).ConfigureAwait(false))!;
    }
}

/// <summary>The planning policy endpoints under <c>/api/v1/forecasting/policy</c> (PR 8g2a).</summary>
internal static class PlanningPolicyEndpoints
{
    private const string Rules =
        " The policy is one record for the dealer: the target service level (z follows from it: 0.950 gives 1.645), the review "
        + "period R between forecast runs and the forecast horizon. A forecast run sets safety stock SS = z x sigma x sqrt(L + R) "
        + "and the reorder point ROP = mean demand x L + SS with the policy it read (STAGE_8_PLAN 5.1). Reading needs "
        + "Forecasting.Forecast.View (every planning role); changing it needs Forecasting.Policy.Edit (default: the Administrator), "
        + "which the database checks too (SS301); every change is audited.";

    private static readonly PlanningPolicyDto Example = new(0.950m, 1.645m, 1, 12, new DateTimeOffset(2026, 12, 4, 8, 0, 0, TimeSpan.Zero), "9311");

    public static void Map(IEndpointRouteBuilder v1)
    {
        v1.MapGet("/policy", async (IQueryHandler<GetPlanningPolicyQuery, PlanningPolicyDto> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new GetPlanningPolicyQuery(), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Forecasting.Forecast.View)
            .WithName("GetPlanningPolicy")
            .WithSummary("Reads the planning policy.")
            .WithDescription("The service level with its z, the review period and the horizon, with the version for If-Match." + Rules)
            .Produces<PlanningPolicyDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithResponseExample(StatusCodes.Status200OK, Example);

        v1.MapPut("/policy", async (
                PlanningPolicyWrite request,
                [Description("The version read, as its ETag.")][FromHeader(Name = "If-Match")] string? ifMatch,
                ICommandHandler<SetPlanningPolicyCommand, PlanningPolicyDto> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new SetPlanningPolicyCommand(request, Versions.Parse(ifMatch)), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Forecasting.Policy.Edit)
            .WithName("SetPlanningPolicy")
            .WithSummary("Changes the planning policy.")
            .WithDescription(
                "Needs If-Match (missing: 400 Catalog.VersionRequired; stale: 409 Database.ConcurrencyConflict). A service level outside "
                + "0.800-0.999 or with more than three decimals, a review period outside 1-4 weeks or a horizon outside 4-12 weeks is 400. "
                + "The next forecast run uses the new policy; runs already made keep the one they used." + Rules)
            .Accepts<PlanningPolicyWrite>("application/json")
            .Produces<PlanningPolicyDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithRequestExample(new PlanningPolicyWrite(0.975m, 1, 12))
            .WithResponseExample(StatusCodes.Status200OK, Example with { ServiceLevel = 0.975m, Z = 1.960m, Version = "9312" })
            .WithResponseExample(StatusCodes.Status400BadRequest, OpenApiConventions.Problem(CatalogErrors.VersionRequired));
    }
}
