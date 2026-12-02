using System.ComponentModel;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Procurement;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Procurement.Domain.Suppliers;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;
using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Procurement.Features.SupplierPrices;

internal static class PriceErrors
{
    public static readonly Error PartSupplierNotFound = Error.NotFound("Procurement.PartSupplierNotFound", "The supplier does not offer this part.");

    public static readonly Error NotFound = Error.NotFound("Procurement.PriceNotFound", "The part supplier has no such price.");

    public static readonly Error SameDay = Error.Conflict("Procurement.PriceExists", "A price already starts on this day; withdraw it (if it has not started) or choose another day.");
}

internal sealed record ListPricesQuery(long SupplierPartId) : IQuery<IReadOnlyList<SupplierPriceDto>>;

internal sealed record AddPriceCommand(long SupplierPartId, SupplierPriceCreate Request) : ICommand<SupplierPriceDto>;

internal sealed class AddPriceCommandValidator : AbstractValidator<AddPriceCommand>
{
    public AddPriceCommandValidator() => RuleFor(c => c.Request).SetValidator(new SupplierPriceCreateValidator());
}

internal sealed record WithdrawPriceCommand(long SupplierPartId, long PriceId) : ICommand<bool>;

/// <summary>
/// The price history of a part supplier (PR 7k3a, ADR 0030 decision 1): append-only. A new price starts today or later
/// (SS503), never twice on the same day (409), never on an archived part supplier (SS500); a price that has not started
/// may be withdrawn, any other never changes (SS503). The triggers on <c>procurement.supplier_price</c> repeat each rule.
/// Purchase-order lines keep the price they were created with (ADR 0030 amendment).
/// </summary>
internal sealed class SupplierPriceHandler(ProcurementDbContext db, IUnitOfWork<ProcurementDbContext> unitOfWork, ICurrentUser user, TimeProvider clock)
    : IQueryHandler<ListPricesQuery, IReadOnlyList<SupplierPriceDto>>,
      ICommandHandler<AddPriceCommand, SupplierPriceDto>,
      ICommandHandler<WithdrawPriceCommand, bool>
{
    private DateOnly Today => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);

    public async Task<Result<IReadOnlyList<SupplierPriceDto>>> Handle(ListPricesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await db.Set<SupplierPart>().AsNoTracking().AnyAsync(sp => sp.Id == query.SupplierPartId, cancellationToken).ConfigureAwait(false))
        {
            return PriceErrors.PartSupplierNotFound;
        }

        var prices = await db.Set<SupplierPrice>().AsNoTracking().Where(p => p.SupplierPartId == query.SupplierPartId)
            .OrderByDescending(p => p.ValidFrom).ToListAsync(cancellationToken).ConfigureAwait(false);
        return Dtos(prices);
    }

    public async Task<Result<SupplierPriceDto>> Handle(AddPriceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var target = await (from sp in db.Set<SupplierPart>().AsNoTracking()
                            join s in db.Set<Supplier>() on sp.SupplierId equals s.Id
                            where sp.Id == command.SupplierPartId
                            select new { sp.IsArchived, s.CurrencyCode }).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (target is null)
        {
            return PriceErrors.PartSupplierNotFound;
        }

        if (target.IsArchived)
        {
            return CatalogErrors.Archived("part supplier");
        }

        var request = command.Request;
        var price = NewPrice.Create(request.ValidFrom, Today, request.UnitPrice, request.CurrencyCode, target.CurrencyCode);
        if (price.IsFailure)
        {
            return price.Error;
        }

        if (await db.Set<SupplierPrice>().AsNoTracking().AnyAsync(p => p.SupplierPartId == command.SupplierPartId && p.ValidFrom == request.ValidFrom, cancellationToken)
                .ConfigureAwait(false))
        {
            return PriceErrors.SameDay;
        }

        var row = new SupplierPrice
        {
            SupplierPartId = command.SupplierPartId,
            ValidFrom = price.Value.ValidFrom,
            UnitPrice = price.Value.UnitPrice,
            CurrencyCode = price.Value.CurrencyCode,
            CreatedBy = user.UserId,
        };
        db.Add(row);

        // A price that takes effect today changes the primary's terms Forecasting copies (PR 8c2b); a future one reaches it
        // through the daily procurement.lead-time-publish.
        var offer = await db.Set<SupplierPart>().AsNoTracking().SingleAsync(sp => sp.Id == command.SupplierPartId, cancellationToken).ConfigureAwait(false);
        if (offer.IsPrimary && row.ValidFrom <= Today)
        {
            var prices = await db.Set<SupplierPrice>().AsNoTracking().Where(p => p.SupplierPartId == offer.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
            LeadTimes.LeadTimePublication.QueuePrimaries(unitOfWork, [LeadTimes.LeadTimePublication.After(offer, [.. prices, row], Today)]);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var history = await db.Set<SupplierPrice>().AsNoTracking().Where(p => p.SupplierPartId == command.SupplierPartId).ToListAsync(cancellationToken).ConfigureAwait(false);
        return Dtos(history).Single(p => p.Id == row.Id);
    }

    public async Task<Result<bool>> Handle(WithdrawPriceCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var price = await db.Set<SupplierPrice>().SingleOrDefaultAsync(p => p.Id == command.PriceId && p.SupplierPartId == command.SupplierPartId, cancellationToken)
            .ConfigureAwait(false);
        if (price is null)
        {
            return PriceErrors.NotFound;
        }

        if (price.ValidFrom <= Today)
        {
            return NewPrice.NotWithdrawable;
        }

        db.Remove(price);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    private List<SupplierPriceDto> Dtos(IReadOnlyCollection<SupplierPrice> prices)
    {
        var today = Today;
        var currentStart = prices.Where(p => p.ValidFrom <= today).Select(p => (DateOnly?)p.ValidFrom).Max();
        return [.. prices.OrderByDescending(p => p.ValidFrom)
            .Select(p => new SupplierPriceDto(p.Id, p.ValidFrom, p.UnitPrice, p.CurrencyCode, NewPrice.StateOf(p.ValidFrom, today, currentStart)))];
    }
}

/// <summary>The price endpoints under <c>/api/v1/procurement/supplier-parts/{id}/prices</c> (PR 7k3a).</summary>
internal static class SupplierPriceEndpoints
{
    private static readonly SupplierPriceDto Example = new(51, new DateOnly(2026, 12, 1), 18.40m, "EUR", PriceStates.Current);

    private const string Rules =
        " Prices are an append-only history (ADR 0030): the price on a day is the one with the latest start on or before it. A new price starts today "
        + "or later (422 SS503) and never twice on one day (409 Procurement.PriceExists); an archived part supplier gets no new price (422 SS500). Only a "
        + "price that has not started may be withdrawn; no price is ever changed (422 SS503). Purchase-order lines keep the price they were created with. "
        + "Permission Procurement.Supplier.View to read and Procurement.Supplier.Edit to change; the database checks the same (SS301, SS500, SS503).";

    public static void Map(IEndpointRouteBuilder v1)
    {
        v1.MapGet("/supplier-parts/{id:long}/prices", async (
                [Description("Part supplier id.")] long id, IQueryHandler<ListPricesQuery, IReadOnlyList<SupplierPriceDto>> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new ListPricesQuery(id), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Procurement.Supplier.View)
            .WithTags("Suppliers")
            .WithName("ListSupplierPrices")
            .WithSummary("Lists the price history of a part supplier.")
            .WithDescription("Newest start first, each marked past, current or future." + Rules)
            .Produces<IReadOnlyList<SupplierPriceDto>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithResponseExample(StatusCodes.Status200OK, new[] { Example with { Id = 52, ValidFrom = new DateOnly(2027, 1, 1), UnitPrice = 19.10m, State = PriceStates.Future }, Example })
            .WithResponseExample(StatusCodes.Status404NotFound, OpenApiConventions.Problem(PriceErrors.PartSupplierNotFound));

        v1.MapPost("/supplier-parts/{id:long}/prices", async (
                [Description("Part supplier id.")] long id, SupplierPriceCreate request,
                ICommandHandler<AddPriceCommand, SupplierPriceDto> handler, CancellationToken cancellationToken) =>
            {
                var result = await handler.Handle(new AddPriceCommand(id, request), cancellationToken).ConfigureAwait(false);
                return result.IsSuccess ? Results.Created($"/api/v1/procurement/supplier-parts/{id}/prices", result.Value) : result.Error.ToProblem();
            })
            .RequireAuthorization(Permissions.Procurement.Supplier.Edit)
            .WithTags("Suppliers")
            .WithName("AddSupplierPrice")
            .WithSummary("Adds a price to a part supplier's history.")
            .WithDescription("An empty currency means the supplier's currency; another must be in the reference list (422 Database.ForeignKeyViolation)." + Rules)
            .Accepts<SupplierPriceCreate>("application/json")
            .Produces<SupplierPriceDto>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithRequestExample(new SupplierPriceCreate(new DateOnly(2027, 1, 1), 19.10m, null))
            .WithResponseExample(StatusCodes.Status201Created, Example with { Id = 52, ValidFrom = new DateOnly(2027, 1, 1), UnitPrice = 19.10m, State = PriceStates.Future })
            .WithResponseExample(StatusCodes.Status409Conflict, OpenApiConventions.Problem(PriceErrors.SameDay))
            .WithResponseExample(StatusCodes.Status422UnprocessableEntity, OpenApiConventions.Problem(NewPrice.StartsInThePast));

        v1.MapPost("/supplier-parts/{id:long}/prices/{priceId:long}/withdraw", async (
                [Description("Part supplier id.")] long id, [Description("Price id.")] long priceId,
                ICommandHandler<WithdrawPriceCommand, bool> handler, CancellationToken cancellationToken) =>
            {
                var result = await handler.Handle(new WithdrawPriceCommand(id, priceId), cancellationToken).ConfigureAwait(false);
                return result.IsSuccess ? Results.NoContent() : result.Error.ToProblem();
            })
            .RequireAuthorization(Permissions.Procurement.Supplier.Edit)
            .WithTags("Suppliers")
            .WithName("WithdrawSupplierPrice")
            .WithSummary("Withdraws a price that has not started yet.")
            .WithDescription("A price in effect or past is never removed (422 SS503); enter a new price instead." + Rules)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithResponseExample(StatusCodes.Status404NotFound, OpenApiConventions.Problem(PriceErrors.NotFound))
            .WithResponseExample(StatusCodes.Status422UnprocessableEntity, OpenApiConventions.Problem(NewPrice.NotWithdrawable));
    }
}
