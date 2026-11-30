using System.ComponentModel;
using System.Text.RegularExpressions;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Procurement;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Procurement.Domain.PurchaseOrders;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;
using SmartSpare.Modules.Procurement.Infrastructure.Queries;
using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Procurement.Features.ApprovalThresholds;

internal sealed record ListApprovalThresholdsQuery : IQuery<IReadOnlyList<ApprovalThresholdDto>>;

/// <summary>Sets a currency's threshold: creates it (no If-Match) or changes it (If-Match of the version read).</summary>
internal sealed record SetApprovalThresholdCommand(string CurrencyCode, ApprovalThresholdWrite Request, uint? Version) : ICommand<ApprovalThresholdDto>;

/// <summary>Removes a currency's threshold, so every order in it needs approval again.</summary>
internal sealed record RemoveApprovalThresholdCommand(string CurrencyCode, uint? Version) : ICommand<string>;

internal sealed class SetApprovalThresholdCommandValidator : AbstractValidator<SetApprovalThresholdCommand>
{
    public SetApprovalThresholdCommandValidator() => RuleFor(c => c.Request).SetValidator(new ApprovalThresholdWriteValidator());
}

/// <summary>
/// The approval thresholds per currency (STAGE_7_PLAN 14.12, PR 7o1a): read by every role, set by a holder of
/// <c>Procurement.ApprovalThreshold.Edit</c> with If-Match, audited in the database. No FX conversion: a currency without
/// a threshold always requires approval. A change never touches an order already submitted (its decision is stored).
/// </summary>
internal sealed partial class ApprovalThresholdHandler(ProcurementDbContext db, IUnitOfWork<ProcurementDbContext> unitOfWork)
    : IQueryHandler<ListApprovalThresholdsQuery, IReadOnlyList<ApprovalThresholdDto>>,
      ICommandHandler<SetApprovalThresholdCommand, ApprovalThresholdDto>,
      ICommandHandler<RemoveApprovalThresholdCommand, string>
{
    public async Task<Result<IReadOnlyList<ApprovalThresholdDto>>> Handle(ListApprovalThresholdsQuery query, CancellationToken cancellationToken) =>
        await Dtos(db.Set<ApprovalThreshold>().OrderBy(t => t.CurrencyCode)).ToListAsync(cancellationToken).ConfigureAwait(false);

    public async Task<Result<ApprovalThresholdDto>> Handle(SetApprovalThresholdCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var currency = Normalise(command.CurrencyCode);
        if (currency is null || !await ReferenceData.CurrencyExistsAsync(db, currency, cancellationToken).ConfigureAwait(false))
        {
            return ApprovalThreshold.UnknownCurrency;
        }

        var threshold = await db.Set<ApprovalThreshold>().SingleOrDefaultAsync(t => t.CurrencyCode == currency, cancellationToken).ConfigureAwait(false);
        if (threshold is null)
        {
            var created = ApprovalThreshold.Create(currency, command.Request.Amount);
            if (created.IsFailure)
            {
                return created.Error;
            }

            db.Add(created.Value);
        }
        else
        {
            // Changing an existing threshold needs the version read, so a concurrent change is never overwritten.
            if (command.Version is not { } version)
            {
                return CatalogErrors.VersionRequired;
            }

            db.Entry(threshold).Property<uint>("xmin").OriginalValue = version;
            var changed = threshold.Change(command.Request.Amount);
            if (changed.IsFailure)
            {
                return changed.Error;
            }

            db.Entry(threshold).Property(t => t.UpdatedAt).IsModified = true;   // checks If-Match and gives a new version even if nothing changed
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await Dtos(db.Set<ApprovalThreshold>().Where(t => t.CurrencyCode == currency)).SingleAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<string>> Handle(RemoveApprovalThresholdCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var currency = Normalise(command.CurrencyCode);
        var threshold = currency is null
            ? null
            : await db.Set<ApprovalThreshold>().SingleOrDefaultAsync(t => t.CurrencyCode == currency, cancellationToken).ConfigureAwait(false);
        if (threshold is null)
        {
            return ApprovalThreshold.NotFound;
        }

        if (command.Version is not { } version)
        {
            return CatalogErrors.VersionRequired;
        }

        db.Entry(threshold).Property<uint>("xmin").OriginalValue = version;
        db.Remove(threshold);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return threshold.CurrencyCode;
    }

    /// <summary>The currency code in upper case, or <see langword="null"/> if it is not three letters.</summary>
    internal static string? Normalise(string? code)
    {
        var upper = code?.Trim().ToUpperInvariant();
        return upper is not null && CurrencyPattern().IsMatch(upper) ? upper : null;
    }

    /// <summary>Projects after filtering and ordering: EF cannot order or filter a positional record (CLAUDE.md).</summary>
    private static IQueryable<ApprovalThresholdDto> Dtos(IQueryable<ApprovalThreshold> thresholds) =>
        thresholds.AsNoTracking()
            .Select(t => new ApprovalThresholdDto(t.CurrencyCode, t.Amount, Versions.Format(EF.Property<uint>(t, "xmin"))));

    [GeneratedRegex("^[A-Z]{3}$")]
    private static partial Regex CurrencyPattern();
}

/// <summary>The approval threshold endpoints under <c>/api/v1/procurement/approval-thresholds</c> (PR 7o1a).</summary>
internal static class ApprovalThresholdEndpoints
{
    private const string Rules =
        " A purchase order whose total is above its currency's threshold needs approval by someone other than its author; at or "
        + "below it, submitting releases the order. There is no FX conversion: an order in a currency without a threshold always "
        + "needs approval. The decision is stored on the order at submission, so a later change never affects a submitted order. "
        + "Reading needs Procurement.PurchaseOrder.View (every role); setting or removing needs Procurement.ApprovalThreshold.Edit "
        + "(default: the Administrator), which the database checks too (SS301); every change is audited (STAGE_7_PLAN 14.12).";

    private static readonly ApprovalThresholdDto Example = new("EUR", 5000.00m, "9120");

    public static void Map(IEndpointRouteBuilder v1)
    {
        v1.MapGet("/approval-thresholds", async (
                IQueryHandler<ListApprovalThresholdsQuery, IReadOnlyList<ApprovalThresholdDto>> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new ListApprovalThresholdsQuery(), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Procurement.PurchaseOrder.View)
            .WithTags("Purchase orders")
            .WithName("ListApprovalThresholds")
            .WithSummary("Lists the approval thresholds per currency.")
            .WithDescription("Each with its version for If-Match, ordered by currency." + Rules)
            .Produces<IReadOnlyList<ApprovalThresholdDto>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithResponseExample(StatusCodes.Status200OK, new[] { Example });

        v1.MapPut("/approval-thresholds/{currency}", async (
                [Description("ISO 4217 currency code, e.g. EUR.")] string currency,
                ApprovalThresholdWrite request,
                [Description("The version read, as its ETag; required when the currency already has a threshold.")][FromHeader(Name = "If-Match")] string? ifMatch,
                ICommandHandler<SetApprovalThresholdCommand, ApprovalThresholdDto> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new SetApprovalThresholdCommand(currency, request, Versions.Parse(ifMatch)), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Procurement.ApprovalThreshold.Edit)
            .WithTags("Purchase orders")
            .WithName("SetApprovalThreshold")
            .WithSummary("Sets the approval threshold of a currency.")
            .WithDescription(
                "Creates the currency's threshold, or changes it with If-Match (missing: 400 Catalog.VersionRequired; stale: 409 "
                + "Database.ConcurrencyConflict). An unknown currency is 422 Procurement.UnknownCurrency; an amount that is not above "
                + "zero with at most two decimals is 400." + Rules)
            .Accepts<ApprovalThresholdWrite>("application/json")
            .Produces<ApprovalThresholdDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithRequestExample(new ApprovalThresholdWrite(7500.00m))
            .WithResponseExample(StatusCodes.Status200OK, Example with { Amount = 7500.00m, Version = "9121" })
            .WithResponseExample(StatusCodes.Status400BadRequest, OpenApiConventions.Problem(CatalogErrors.VersionRequired))
            .WithResponseExample(StatusCodes.Status422UnprocessableEntity, OpenApiConventions.Problem(ApprovalThreshold.UnknownCurrency));

        v1.MapDelete("/approval-thresholds/{currency}", async (
                [Description("ISO 4217 currency code, e.g. USD.")] string currency,
                [Description("The version read, as its ETag.")][FromHeader(Name = "If-Match")] string? ifMatch,
                ICommandHandler<RemoveApprovalThresholdCommand, string> handler, CancellationToken cancellationToken) =>
            {
                var result = await handler.Handle(new RemoveApprovalThresholdCommand(currency, Versions.Parse(ifMatch)), cancellationToken).ConfigureAwait(false);
                return result.IsSuccess ? Results.NoContent() : result.Error.ToProblem();
            })
            .RequireAuthorization(Permissions.Procurement.ApprovalThreshold.Edit)
            .WithTags("Purchase orders")
            .WithName("RemoveApprovalThreshold")
            .WithSummary("Removes the approval threshold of a currency.")
            .WithDescription(
                "Afterwards every order in the currency needs approval. Needs If-Match (missing: 400 Catalog.VersionRequired; stale: 409). "
                + "A currency without a threshold is 404 Procurement.ApprovalThresholdNotFound." + Rules)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithResponseExample(StatusCodes.Status400BadRequest, OpenApiConventions.Problem(CatalogErrors.VersionRequired))
            .WithResponseExample(StatusCodes.Status404NotFound, OpenApiConventions.Problem(ApprovalThreshold.NotFound));
    }
}
