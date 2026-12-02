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
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Procurement.Domain.Suppliers;
using SmartSpare.Modules.Procurement.Features.LeadTimes;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;
using SmartSpare.Modules.Procurement.Infrastructure.Queries;
using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Procurement.Features.PartSuppliers;

internal static class PartSupplierErrors
{
    public static readonly Error SupplierNotFound = Error.NotFound("Procurement.SupplierNotFound", "The supplier does not exist.");

    public static readonly Error NotFound = Error.NotFound("Procurement.PartSupplierNotFound", "The supplier does not offer this part.");

    public static readonly Error Exists = Error.Conflict("Procurement.PartSupplierExists", "The supplier already offers this part; restore or change it instead.");

    public static readonly Error UnknownPart = Error.BusinessRule("Procurement.UnknownPart", "The part is not in the catalogue (or has not reached Procurement yet).");
}

internal sealed record ListSupplierPartsQuery(int SupplierId, bool Archived) : IQuery<IReadOnlyList<SupplierPartDto>>;

internal sealed record ListPartSuppliersQuery(long PartId) : IQuery<IReadOnlyList<SupplierPartDto>>;

internal sealed record OfferPartCommand(int SupplierId, SupplierPartCreate Request) : ICommand<SupplierPartDto>;

internal sealed class OfferPartCommandValidator : AbstractValidator<OfferPartCommand>
{
    public OfferPartCommandValidator() => RuleFor(c => c.Request).SetValidator(new SupplierPartCreateValidator());
}

internal sealed record ChangeSupplierPartCommand(long Id, SupplierPartChange Request, uint? Version) : ICommand<SupplierPartDto>;

internal sealed class ChangeSupplierPartCommandValidator : AbstractValidator<ChangeSupplierPartCommand>
{
    public ChangeSupplierPartCommandValidator() => RuleFor(c => c.Request).SetValidator(new SupplierPartChangeValidator());
}

internal enum SupplierPartAction
{
    MakePrimary,
    Archive,
    Restore,
}

internal sealed record SupplierPartActionCommand(long Id, SupplierPartAction Action, uint? Version) : ICommand<SupplierPartDto>;

/// <summary>
/// Part suppliers (PR 7k3a, ADR 0030 decision 3): what a supplier offers, with its conditions, today's price and the
/// part's primary supplier. A new or primary part supplier needs an active supplier and a part that is active in
/// Procurement's copy (SS500); making one primary demotes the previous one in the same transaction; archiving is refused
/// while open purchase-order lines order the part from the supplier (SS501). <c>trg_supplier_part_guard</c> repeats every
/// rule in the database.
/// </summary>
internal sealed class PartSupplierHandler(
    ProcurementDbContext db, IUnitOfWork<ProcurementDbContext> unitOfWork, SupplierPartFunctions functions, ICurrentUser user, TimeProvider clock)
    : IQueryHandler<ListSupplierPartsQuery, IReadOnlyList<SupplierPartDto>>,
      IQueryHandler<ListPartSuppliersQuery, IReadOnlyList<SupplierPartDto>>,
      ICommandHandler<OfferPartCommand, SupplierPartDto>,
      ICommandHandler<ChangeSupplierPartCommand, SupplierPartDto>,
      ICommandHandler<SupplierPartActionCommand, SupplierPartDto>
{
    public async Task<Result<IReadOnlyList<SupplierPartDto>>> Handle(ListSupplierPartsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await db.Set<Supplier>().AsNoTracking().AnyAsync(s => s.Id == query.SupplierId, cancellationToken).ConfigureAwait(false))
        {
            return PartSupplierErrors.SupplierNotFound;
        }

        var rows = await Dtos(sp => sp.SupplierId == query.SupplierId && sp.IsArchived == query.Archived).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.OrderBy(r => r.BrandCode, StringComparer.Ordinal).ThenBy(r => r.OemPartNumber, StringComparer.Ordinal).ThenBy(r => r.PartId).ToList();
    }

    public async Task<Result<IReadOnlyList<SupplierPartDto>>> Handle(ListPartSuppliersQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var rows = await Dtos(sp => sp.PartId == query.PartId).ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.OrderBy(r => r.IsArchived).ThenByDescending(r => r.IsPrimary).ThenBy(r => r.SupplierCode, StringComparer.Ordinal).ToList();
    }

    public async Task<Result<SupplierPartDto>> Handle(OfferPartCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var request = command.Request;
        var supplierArchived = await db.Set<Supplier>().AsNoTracking().Where(s => s.Id == command.SupplierId).Select(s => (bool?)s.IsArchived)
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (supplierArchived is null)
        {
            return PartSupplierErrors.SupplierNotFound;
        }

        if (supplierArchived.Value)
        {
            return CatalogErrors.Archived("supplier");
        }

        var partActive = await db.Set<PartSnapshot>().AsNoTracking().Where(p => p.PartId == request.PartId).Select(p => (bool?)p.IsActive)
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (partActive is null)
        {
            return PartSupplierErrors.UnknownPart;
        }

        if (!partActive.Value)
        {
            return CatalogErrors.Archived("part");
        }

        if (await db.Set<SupplierPart>().AsNoTracking().AnyAsync(sp => sp.SupplierId == command.SupplierId && sp.PartId == request.PartId, cancellationToken)
                .ConfigureAwait(false))
        {
            return PartSupplierErrors.Exists;
        }

        var created = SupplierPart.Create(command.SupplierId, request.PartId,
            new SupplyTerms(request.SupplierPartNumber, request.Moq, request.PackSize, request.LeadTimeDays));
        if (created.IsFailure)
        {
            return created.Error;
        }

        if (request.IsPrimary)
        {
            created.Value.MakePrimary();
            await functions.DemotePrimaryAsync(request.PartId, 0, cancellationToken).ConfigureAwait(false);
            LeadTimePublication.QueuePrimaries(unitOfWork, [LeadTimePublication.After(created.Value, [], DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime))]);
        }

        db.Add(created.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await DtoAsync(created.Value.Id, cancellationToken).ConfigureAwait(false);
    }

    public Task<Result<SupplierPartDto>> Handle(ChangeSupplierPartCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var request = command.Request;
        return ChangeAsync(command.Id, command.Version, sp => sp.Change(new SupplyTerms(request.SupplierPartNumber, request.Moq, request.PackSize, request.LeadTimeDays)),
            cancellationToken);
    }

    public Task<Result<SupplierPartDto>> Handle(SupplierPartActionCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.Id, command.Version, sp => command.Action switch
        {
            SupplierPartAction.MakePrimary => sp.MakePrimary(),
            SupplierPartAction.Archive => sp.Archive(clock.GetUtcNow(), user.UserId),
            _ => sp.Restore(),
        }, cancellationToken, command.Action);
    }

    private async Task<Result<SupplierPartDto>> ChangeAsync(
        long id, uint? version, Func<SupplierPart, Result<bool>> change, CancellationToken cancellationToken, SupplierPartAction? action = null)
    {
        if (version is null)
        {
            return CatalogErrors.VersionRequired;
        }

        var supplierPart = await db.Set<SupplierPart>().SingleOrDefaultAsync(sp => sp.Id == id, cancellationToken).ConfigureAwait(false);
        if (supplierPart is null)
        {
            return PartSupplierErrors.NotFound;
        }

        if (action == SupplierPartAction.Archive && !supplierPart.IsArchived
            && await functions.ArchiveReasonsAsync(id, cancellationToken).ConfigureAwait(false) is { Count: > 0 } reasons)
        {
            return CatalogErrors.ArchiveBlocked(reasons);
        }

        if (action == SupplierPartAction.MakePrimary && !supplierPart.IsPrimary)
        {
            var blocked = await PrimaryBlockedAsync(supplierPart, cancellationToken).ConfigureAwait(false);
            if (blocked is not null)
            {
                return blocked;
            }
        }

        db.Entry(supplierPart).Property<uint>("xmin").OriginalValue = version.Value;
        var wasPrimary = supplierPart.IsPrimary;
        var changed = change(supplierPart);
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        if (action == SupplierPartAction.MakePrimary && changed.Value)
        {
            await functions.DemotePrimaryAsync(supplierPart.PartId, supplierPart.Id, cancellationToken).ConfigureAwait(false);
        }

        if (changed.Value && LeadTimePublication.Matters(wasPrimary, supplierPart))
        {
            var prices = await db.Set<SupplierPrice>().AsNoTracking().Where(p => p.SupplierPartId == supplierPart.Id)
                .ToListAsync(cancellationToken).ConfigureAwait(false);
            LeadTimePublication.QueuePrimaries(unitOfWork, [LeadTimePublication.After(supplierPart, prices, DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime))]);
        }

        db.Entry(supplierPart).Property(sp => sp.UpdatedAt).IsModified = true;   // checks If-Match and gives a new version even if nothing changed
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await DtoAsync(id, cancellationToken).ConfigureAwait(false);
    }

    private async Task<Error?> PrimaryBlockedAsync(SupplierPart supplierPart, CancellationToken cancellationToken)
    {
        if (await db.Set<Supplier>().AsNoTracking().AnyAsync(s => s.Id == supplierPart.SupplierId && s.IsArchived, cancellationToken).ConfigureAwait(false))
        {
            return CatalogErrors.Archived("supplier");
        }

        return await db.Set<PartSnapshot>().AsNoTracking().AnyAsync(p => p.PartId == supplierPart.PartId && !p.IsActive, cancellationToken).ConfigureAwait(false)
            ? CatalogErrors.Archived("part")
            : null;
    }

    private async Task<SupplierPartDto> DtoAsync(long id, CancellationToken cancellationToken) =>
        await Dtos(sp => sp.Id == id).SingleAsync(cancellationToken).ConfigureAwait(false);

    private IQueryable<SupplierPartDto> Dtos(System.Linq.Expressions.Expression<Func<SupplierPart, bool>> filter)
    {
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        return from sp in db.Set<SupplierPart>().AsNoTracking().Where(filter)
               join s in db.Set<Supplier>() on sp.SupplierId equals s.Id
               join p in db.Set<PartSnapshot>() on sp.PartId equals p.PartId into parts
               from p in parts.DefaultIfEmpty()
               let price = db.Set<SupplierPrice>().Where(x => x.SupplierPartId == sp.Id && x.ValidFrom <= today).OrderByDescending(x => x.ValidFrom).FirstOrDefault()
               select new SupplierPartDto(
                   sp.Id, sp.SupplierId, s.Code, s.Name, sp.PartId, p == null ? null : p.BrandCode, p == null ? null : p.OemPartNumber,
                   p == null ? null : p.Description, sp.SupplierPartNumber, sp.Moq, sp.PackSize, sp.LeadTimeDays, sp.IsPrimary, sp.IsArchived,
                   price == null ? null : price.UnitPrice, price == null ? null : price.CurrencyCode, Versions.Format(EF.Property<uint>(sp, "xmin")));
    }
}

/// <summary>The part supplier endpoints under <c>/api/v1/procurement</c> (PR 7k3a).</summary>
internal static class PartSupplierEndpoints
{
    private static readonly SupplierPartDto Example = new(
        11, 1, "CLAAS-PL", "CLAAS Parts Logistics", 1201, "CLAAS", "0011-2233", "Oil filter", "CPL-0011-2233", 10m, 5m, 28, true, false, 18.40m, "EUR", "9120");

    private const string Rules =
        " A new or primary part supplier needs an active supplier and a part active in the catalogue (422 SS500; a part Procurement has not received yet is "
        + "422 Procurement.UnknownPart). One active primary supplier per part: making one primary demotes the previous one. An archived part supplier is "
        + "never primary and is offered no more (purchase-order lines refuse it, SS500); archiving is refused while open purchase-order lines order the part "
        + "from the supplier (409 SS501 with reasons). Permission Procurement.Supplier.View to read and Procurement.Supplier.Edit to change "
        + "(default: the Administrator); the database checks the same rules and permission (SS301).";

    public static void Map(IEndpointRouteBuilder v1)
    {
        v1.MapGet("/suppliers/{id:int}/parts", async (
                [Description("Supplier id.")] int id, [Description("true lists the archived part suppliers instead.")] bool? archived,
                IQueryHandler<ListSupplierPartsQuery, IReadOnlyList<SupplierPartDto>> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new ListSupplierPartsQuery(id, archived ?? false), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Procurement.Supplier.View)
            .WithTags("Suppliers")
            .WithName("ListSupplierParts")
            .WithSummary("Lists the parts a supplier offers.")
            .WithDescription("By brand and OEM number, with today's price." + Rules)
            .Produces<IReadOnlyList<SupplierPartDto>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithResponseExample(StatusCodes.Status200OK, new[] { Example })
            .WithResponseExample(StatusCodes.Status404NotFound, OpenApiConventions.Problem(PartSupplierErrors.SupplierNotFound));

        v1.MapGet("/parts/{partId:long}/suppliers", async (
                [Description("Inventory part id.")] long partId,
                IQueryHandler<ListPartSuppliersQuery, IReadOnlyList<SupplierPartDto>> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new ListPartSuppliersQuery(partId), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Procurement.Supplier.View)
            .WithTags("Suppliers")
            .WithName("ListPartSuppliers")
            .WithSummary("Lists the suppliers of a part.")
            .WithDescription("Active ones first, the primary first among them; empty when nobody offers the part." + Rules)
            .Produces<IReadOnlyList<SupplierPartDto>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithResponseExample(StatusCodes.Status200OK, new[] { Example });

        v1.MapPost("/suppliers/{id:int}/parts", async (
                [Description("Supplier id.")] int id, SupplierPartCreate request,
                ICommandHandler<OfferPartCommand, SupplierPartDto> handler, CancellationToken cancellationToken) =>
            {
                var result = await handler.Handle(new OfferPartCommand(id, request), cancellationToken).ConfigureAwait(false);
                return result.IsSuccess ? Results.Created($"/api/v1/procurement/supplier-parts/{result.Value.Id}", result.Value) : result.Error.ToProblem();
            })
            .RequireAuthorization(Permissions.Procurement.Supplier.Edit)
            .WithTags("Suppliers")
            .WithName("OfferPart")
            .WithSummary("Adds a part a supplier offers.")
            .WithDescription("A supplier offers a part once (409 Procurement.PartSupplierExists; restore an archived one instead)." + Rules)
            .Accepts<SupplierPartCreate>("application/json")
            .Produces<SupplierPartDto>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithRequestExample(new SupplierPartCreate(1201, "CPL-0011-2233", 10m, 5m, 28, true))
            .WithResponseExample(StatusCodes.Status201Created, Example)
            .WithResponseExample(StatusCodes.Status409Conflict, OpenApiConventions.Problem(PartSupplierErrors.Exists))
            .WithResponseExample(StatusCodes.Status422UnprocessableEntity, OpenApiConventions.Problem(CatalogErrors.Archived("part")));

        v1.MapPut("/supplier-parts/{id:long}", async (
                [Description("Part supplier id.")] long id, SupplierPartChange request,
                [Description("The version read, as its ETag.")][FromHeader(Name = "If-Match")] string? ifMatch,
                ICommandHandler<ChangeSupplierPartCommand, SupplierPartDto> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new ChangeSupplierPartCommand(id, request, Versions.Parse(ifMatch)), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Procurement.Supplier.Edit)
            .WithTags("Suppliers")
            .WithName("ChangeSupplierPart")
            .WithSummary("Changes a part supplier's part number, quantities and lead time.")
            .WithDescription("Needs If-Match (missing: 400 Catalog.VersionRequired; stale: 409). The supplier and part never change." + Rules)
            .Accepts<SupplierPartChange>("application/json")
            .Produces<SupplierPartDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithRequestExample(new SupplierPartChange("CPL-0011-2233", 20m, 5m, 21))
            .WithResponseExample(StatusCodes.Status200OK, Example);

        MapAction(v1, "primary", SupplierPartAction.MakePrimary, "MakePrimarySupplier", "Makes the part supplier the part's primary supplier.",
            "The previous primary of the part is demoted in the same transaction.");
        MapAction(v1, "archive", SupplierPartAction.Archive, "ArchiveSupplierPart", "Archives a part supplier.",
            "An archived part supplier stays on purchase orders and history, and is no longer primary.");
        MapAction(v1, "restore", SupplierPartAction.Restore, "RestoreSupplierPart", "Restores an archived part supplier.", "It does not become primary again by itself.");
    }

    private static void MapAction(IEndpointRouteBuilder v1, string action, SupplierPartAction kind, string name, string summary, string description) =>
        v1.MapPost($"/supplier-parts/{{id:long}}/{action}", async (
                [Description("Part supplier id.")] long id,
                [Description("The version read, as its ETag.")][FromHeader(Name = "If-Match")] string? ifMatch,
                ICommandHandler<SupplierPartActionCommand, SupplierPartDto> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new SupplierPartActionCommand(id, kind, Versions.Parse(ifMatch)), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Procurement.Supplier.Edit)
            .WithTags("Suppliers")
            .WithName(name)
            .WithSummary(summary)
            .WithDescription($"Needs If-Match. {description}" + Rules)
            .Produces<SupplierPartDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithResponseExample(StatusCodes.Status200OK, kind == SupplierPartAction.Archive ? Example with { IsArchived = true, IsPrimary = false } : Example)
            .WithResponseExample(StatusCodes.Status409Conflict, OpenApiConventions.Problem(CatalogErrors.ArchiveBlocked(["ordered on 1 open purchase order(s)"])))
            .WithResponseExample(StatusCodes.Status422UnprocessableEntity, OpenApiConventions.Problem(SupplierPart.ArchivedNeverPrimary));
}
