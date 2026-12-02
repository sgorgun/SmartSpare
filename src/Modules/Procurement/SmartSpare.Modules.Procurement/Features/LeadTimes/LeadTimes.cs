using System.ComponentModel;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Procurement;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.Jobs;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Procurement.Contracts;
using SmartSpare.Modules.Procurement.Domain.Suppliers;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;
using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Procurement.Features.LeadTimes;

/// <summary>
/// How lead times reach Forecasting (ADR 0030 decision 4, PR 7k3c2): a part's primary supplier and its lead time as
/// <see cref="PrimarySupplierChanged"/>, the default as <see cref="LeadTimeDefaultChanged"/>. Queued in the unit of work,
/// so the outbox row commits with the change.
/// </summary>
internal static class LeadTimePublication
{
    /// <summary>
    /// The snapshot of each part from the given part suppliers (all of each part's rows, as they stand after the change),
    /// with the primary's order terms and its price in effect on <paramref name="today"/> among <paramref name="prices"/>.
    /// </summary>
    public static IReadOnlyList<PrimarySupplierSnapshot> Snapshots(
        IEnumerable<long> partIds, IEnumerable<SupplierPart> supplierParts, IEnumerable<SupplierPrice> prices, DateOnly today)
    {
        var byPart = supplierParts.Where(sp => sp.IsPrimary && !sp.IsArchived).GroupBy(sp => sp.PartId).ToDictionary(g => g.Key, g => g.First());
        var priceList = prices as IReadOnlyCollection<SupplierPrice> ?? [.. prices];
        return [.. partIds.Distinct().Order().Select(partId => Snapshot(partId, byPart.GetValueOrDefault(partId), priceList, today))];
    }

    /// <summary>The price of a part supplier in effect on <paramref name="today"/>: the newest that has started, or none.</summary>
    public static SupplierPrice? InEffect(long supplierPartId, IEnumerable<SupplierPrice> prices, DateOnly today) =>
        prices.Where(p => p.SupplierPartId == supplierPartId && p.ValidFrom <= today).MaxBy(p => p.ValidFrom);

    public static void QueuePrimaries(IUnitOfWork unitOfWork, IReadOnlyList<PrimarySupplierSnapshot> parts)
    {
        ArgumentNullException.ThrowIfNull(unitOfWork);
        if (parts.Count > 0)
        {
            unitOfWork.AddIntegrationEvent(new PrimarySupplierChanged(parts));
        }
    }

    /// <summary>Whether a change of a part supplier changes what Forecasting knows: it was or is the primary.</summary>
    public static bool Matters(bool wasPrimary, SupplierPart after) => wasPrimary || after.IsPrimary;

    /// <summary>The snapshot of one part supplier's part after a change (one primary per part, so it is this one or none).</summary>
    public static PrimarySupplierSnapshot After(SupplierPart supplierPart, IEnumerable<SupplierPrice> prices, DateOnly today)
    {
        ArgumentNullException.ThrowIfNull(supplierPart);
        return Snapshot(supplierPart.PartId, supplierPart, [.. prices], today);
    }

    private static PrimarySupplierSnapshot Snapshot(long partId, SupplierPart? candidate, IReadOnlyCollection<SupplierPrice> prices, DateOnly today)
    {
        var (supplierId, leadTime) = LeadTimePolicy.PrimaryOf(candidate);
        if (supplierId is null || candidate is null)
        {
            return new PrimarySupplierSnapshot(partId, null, null);
        }

        var price = InEffect(candidate.Id, prices, today);
        return new PrimarySupplierSnapshot(partId, supplierId, leadTime, candidate.Moq, candidate.PackSize, price?.UnitPrice, price?.CurrencyCode);
    }
}

/// <summary>
/// Publishes the primary supplier of every part that has a part supplier, with its order terms and price in effect, and the
/// default (ADR 0030; terms from PR 8c2b): the initial fill of Forecasting's copies and a repair tool. Daily from Quartz in
/// the single host, so a future price that takes effect reaches the copy (STAGE_8_PLAN 2.1);
/// <c>--job procurement.lead-time-publish</c> in the services topology (a Container Apps cron job from stage 10, #85).
/// </summary>
internal sealed class LeadTimePublishJob(ProcurementDbContext db, IUnitOfWork<ProcurementDbContext> unitOfWork, TimeProvider clock) : IJob
{
    public const string JobName = "procurement.lead-time-publish";

    public string Name => JobName;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var supplierParts = await db.Set<SupplierPart>().AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        var prices = await db.Set<SupplierPrice>().AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        foreach (var chunk in LeadTimePublication.Snapshots(supplierParts.Select(sp => sp.PartId), supplierParts, prices, today).Chunk(500))
        {
            LeadTimePublication.QueuePrimaries(unitOfWork, chunk);
        }

        var policy = await db.Set<LeadTimePolicy>().AsNoTracking().SingleAsync(cancellationToken).ConfigureAwait(false);
        unitOfWork.AddIntegrationEvent(new LeadTimeDefaultChanged(policy.DefaultLeadTimeDays));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

internal sealed record GetLeadTimePolicyQuery : IQuery<LeadTimePolicyDto>;

internal sealed record ChangeLeadTimePolicyCommand(LeadTimePolicyWrite Request, uint? Version) : ICommand<LeadTimePolicyDto>;

internal sealed class ChangeLeadTimePolicyCommandValidator : AbstractValidator<ChangeLeadTimePolicyCommand>
{
    public ChangeLeadTimePolicyCommandValidator() => RuleFor(c => c.Request).SetValidator(new LeadTimePolicyWriteValidator());
}

/// <summary>The default lead time (ADR 0030 decision 4): read by every role, changed by a supplier maintainer with If-Match.</summary>
internal sealed class LeadTimePolicyHandler(ProcurementDbContext db, IUnitOfWork<ProcurementDbContext> unitOfWork)
    : IQueryHandler<GetLeadTimePolicyQuery, LeadTimePolicyDto>,
      ICommandHandler<ChangeLeadTimePolicyCommand, LeadTimePolicyDto>
{
    public async Task<Result<LeadTimePolicyDto>> Handle(GetLeadTimePolicyQuery query, CancellationToken cancellationToken) =>
        await DtoAsync(cancellationToken).ConfigureAwait(false);

    public async Task<Result<LeadTimePolicyDto>> Handle(ChangeLeadTimePolicyCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.Version is null)
        {
            return CatalogErrors.VersionRequired;
        }

        var policy = await db.Set<LeadTimePolicy>().SingleAsync(cancellationToken).ConfigureAwait(false);
        db.Entry(policy).Property<uint>("xmin").OriginalValue = command.Version.Value;
        var changed = policy.Change(command.Request.DefaultLeadTimeDays);
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        if (changed.Value)
        {
            unitOfWork.AddIntegrationEvent(new LeadTimeDefaultChanged(policy.DefaultLeadTimeDays));
        }

        db.Entry(policy).Property(p => p.UpdatedAt).IsModified = true;   // checks If-Match and gives a new version even if nothing changed
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await DtoAsync(cancellationToken).ConfigureAwait(false);
    }

    private Task<LeadTimePolicyDto> DtoAsync(CancellationToken cancellationToken) =>
        db.Set<LeadTimePolicy>().AsNoTracking().Select(p => new LeadTimePolicyDto(p.DefaultLeadTimeDays, Versions.Format(EF.Property<uint>(p, "xmin"))))
            .SingleAsync(cancellationToken);
}

/// <summary>The lead-time policy endpoints under <c>/api/v1/procurement/lead-time-policy</c> (PR 7k3c2).</summary>
internal static class LeadTimePolicyEndpoints
{
    private const string Rules =
        " The default lead time applies to a part without a primary supplier; forecasting uses the primary supplier's lead time, else this default "
        + "(ADR 0030). Every change reaches Forecasting as LeadTimeDefaultChanged. Permission Procurement.Supplier.View to read and "
        + "Procurement.Supplier.Edit to change (default: the Administrator); the database checks the same (SS301) and the range (1 to 365 days).";

    public static void Map(IEndpointRouteBuilder v1)
    {
        v1.MapGet("/lead-time-policy", async (IQueryHandler<GetLeadTimePolicyQuery, LeadTimePolicyDto> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new GetLeadTimePolicyQuery(), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Procurement.Supplier.View)
            .WithTags("Suppliers")
            .WithName("GetLeadTimePolicy")
            .WithSummary("Reads the default lead time.")
            .WithDescription("With its version for If-Match." + Rules)
            .Produces<LeadTimePolicyDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithResponseExample(StatusCodes.Status200OK, new LeadTimePolicyDto(30, "8811"));

        v1.MapPut("/lead-time-policy", async (
                LeadTimePolicyWrite request, [Description("The version read, as its ETag.")][FromHeader(Name = "If-Match")] string? ifMatch,
                ICommandHandler<ChangeLeadTimePolicyCommand, LeadTimePolicyDto> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new ChangeLeadTimePolicyCommand(request, Versions.Parse(ifMatch)), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Procurement.Supplier.Edit)
            .WithTags("Suppliers")
            .WithName("ChangeLeadTimePolicy")
            .WithSummary("Changes the default lead time.")
            .WithDescription("Needs If-Match (missing: 400 Catalog.VersionRequired; stale: 409)." + Rules)
            .Accepts<LeadTimePolicyWrite>("application/json")
            .Produces<LeadTimePolicyDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithRequestExample(new LeadTimePolicyWrite(21))
            .WithResponseExample(StatusCodes.Status200OK, new LeadTimePolicyDto(21, "8812"));
    }
}
