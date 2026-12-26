using System.ComponentModel;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Inventory;
using SmartSpare.Infrastructure.Security;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Inventory.Domain;
using SmartSpare.Modules.Inventory.Domain.Stock;
using SmartSpare.Modules.Inventory.Infrastructure.Persistence;
using SmartSpare.Modules.Inventory.Infrastructure.Queries;
using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Inventory.Features.Stock;

internal static class StockErrors
{
    public static readonly Error VersionRequired = Error.Validation(
        "Inventory.VersionRequired", "Send the version of the stock levels you changed as If-Match (the ETag of the position).");
}

/// <summary>Changes the safety and maximum stock of a part in a hub, if nobody changed them since <see cref="Version"/>.</summary>
internal sealed record ChangeStockLevelsCommand(short WarehouseId, long PartId, decimal SafetyStock, decimal? MaxStock, uint? Version)
    : ICommand<StockRow>;

internal sealed class ChangeStockLevelsCommandValidator : AbstractValidator<ChangeStockLevelsCommand>
{
    public ChangeStockLevelsCommandValidator()
    {
        RuleFor(c => new ChangeStockLevelsRequest(c.SafetyStock, c.MaxStock)).SetValidator(new ChangeStockLevelsRequestValidator())
            .OverridePropertyName(string.Empty);
    }
}

/// <summary>
/// A planner saves the levels; the save marks them "set by planner" (STAGE_8_PLAN 14.2). The database stamps the mark with the
/// session's account and time (<c>inventory/0043</c>), so the values sent here only make sure that every save writes it.
/// </summary>
internal sealed class ChangeStockLevelsCommandHandler(
    InventoryDbContext db, IUnitOfWork<InventoryDbContext> unitOfWork, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<ChangeStockLevelsCommand, StockRow>
{
    public async Task<Result<StockRow>> Handle(ChangeStockLevelsCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.Version is not { } version)
        {
            return StockErrors.VersionRequired;
        }

        var policy = await db.Set<WarehousePart>()
            .SingleOrDefaultAsync(p => p.WarehouseId == command.WarehouseId && p.PartId == command.PartId, cancellationToken)
            .ConfigureAwait(false);
        if (policy is null)
        {
            return InventoryErrors.StockPositionNotFound;
        }

        // The version the client saw: a change since then fails the UPDATE (DbUpdateConcurrencyException → 409).
        db.Entry(policy).Property<uint>("xmin").OriginalValue = version;
        var changed = policy.ChangeStockLevels(command.SafetyStock, command.MaxStock, user.UserId ?? Guid.Empty, clock.GetUtcNow());
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return (await StockRows.FindAsync(db, command.WarehouseId, command.PartId, cancellationToken).ConfigureAwait(false))!;
    }
}

internal static class ChangeStockLevelsEndpoint
{
    /// <summary>PUT /api/v1/inventory/stock/{warehouseId}/{partId}/levels — change safety and maximum stock.</summary>
    public static void Map(IEndpointRouteBuilder group) =>
        group.MapPut("/stock/{warehouseId:int}/{partId:long}/levels", async (
                [Description("Hub id.")] short warehouseId,
                [Description("Part id.")] long partId,
                ChangeStockLevelsRequest request,
                [FromHeader(Name = "If-Match")][Description("The ETag of the position as read, for example \"7731\".")] string? ifMatch,
                ICommandHandler<ChangeStockLevelsCommand, StockRow> handler,
                CancellationToken cancellationToken) =>
            {
                var command = new ChangeStockLevelsCommand(warehouseId, partId, request.SafetyStock, request.MaxStock, Versions.Parse(ifMatch));
                var result = await handler.Handle(command, cancellationToken).ConfigureAwait(false);
                return result.ToHttpResult();
            })
            .RequireAuthorization(Permissions.Inventory.Stock.EditLevels)
            .WithName("ChangeStockLevels")
            .WithSummary("Changes the safety and maximum stock of a part in a hub.")
            .WithDescription(
                "Sets the safety stock (zero or more) and the maximum stock (empty, or not below the safety stock). The "
                + "If-Match header must carry the ETag returned with the position; if someone changed the levels since, the "
                + "answer is 409 with code Database.ConcurrencyConflict and nothing is saved. Every save marks the levels \"set by "
                + "planner\" (who and when): forecasting then uses this safety stock instead of its computed one until \"Revert to "
                + "computed\". Returns the updated overview row. Permission Inventory.Stock.EditLevels.")
            .Accepts<ChangeStockLevelsRequest>("application/json")
            .Produces<StockRow>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithRequestExample(new ChangeStockLevelsRequest(SafetyStock: 6, MaxStock: 30))
            .WithResponseExample(StatusCodes.Status200OK, InventoryExamples.StockRow)
            .WithResponseExample(StatusCodes.Status400BadRequest, InventoryExamples.ValidationProblem(
                "MaxStock", "Maximum stock must not be below the safety stock."))
            .WithResponseExample(StatusCodes.Status401Unauthorized, InventoryExamples.Unauthorized)
            .WithResponseExample(StatusCodes.Status404NotFound, InventoryExamples.Problem(InventoryErrors.StockPositionNotFound))
            .WithResponseExample(StatusCodes.Status409Conflict, InventoryExamples.Problem(Error.Conflict(
                "Database.ConcurrencyConflict", "The record was changed by someone else. Reload it and try again.")));
}

/// <summary>"Revert to computed": clears the "set by planner" mark of a position, if nobody changed it since <see cref="Version"/>.</summary>
internal sealed record RevertStockLevelsCommand(short WarehouseId, long PartId, uint? Version) : ICommand<StockRow>;

/// <summary>
/// Clears the planner's mark (STAGE_8_PLAN 14.2), so forecasting's computed safety stock applies again; the stored levels stay.
/// The same permission as saving the levels, checked again by the database (<c>inventory/0043</c>), and audited.
/// </summary>
internal sealed class RevertStockLevelsCommandHandler(InventoryDbContext db, IUnitOfWork<InventoryDbContext> unitOfWork)
    : ICommandHandler<RevertStockLevelsCommand, StockRow>
{
    public async Task<Result<StockRow>> Handle(RevertStockLevelsCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.Version is not { } version)
        {
            return StockErrors.VersionRequired;
        }

        var policy = await db.Set<WarehousePart>()
            .SingleOrDefaultAsync(p => p.WarehouseId == command.WarehouseId && p.PartId == command.PartId, cancellationToken)
            .ConfigureAwait(false);
        if (policy is null)
        {
            return InventoryErrors.StockPositionNotFound;
        }

        db.Entry(policy).Property<uint>("xmin").OriginalValue = version;
        policy.RevertToComputed();
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return (await StockRows.FindAsync(db, command.WarehouseId, command.PartId, cancellationToken).ConfigureAwait(false))!;
    }
}

internal static class RevertStockLevelsEndpoint
{
    /// <summary>POST /api/v1/inventory/stock/{warehouseId}/{partId}/levels/revert — use the computed safety stock again.</summary>
    public static void Map(IEndpointRouteBuilder group) =>
        group.MapPost("/stock/{warehouseId:int}/{partId:long}/levels/revert", async (
                [Description("Hub id.")] short warehouseId,
                [Description("Part id.")] long partId,
                [FromHeader(Name = "If-Match")][Description("The ETag of the position as read, for example \"7731\".")] string? ifMatch,
                ICommandHandler<RevertStockLevelsCommand, StockRow> handler,
                CancellationToken cancellationToken) =>
            {
                var result = await handler.Handle(new RevertStockLevelsCommand(warehouseId, partId, Versions.Parse(ifMatch)), cancellationToken)
                    .ConfigureAwait(false);
                return result.ToHttpResult();
            })
            .RequireAuthorization(Permissions.Inventory.Stock.EditLevels)
            .WithName("RevertStockLevels")
            .WithSummary("Reverts the stock levels of a part in a hub to the computed safety stock.")
            .WithDescription(
                "Clears the \"set by planner\" mark of the position, so forecasting uses its computed safety stock again "
                + "(z · σ · √(L + R)); the stored safety and maximum stock stay until the next save, and the maximum still caps "
                + "the order-up-to level. Reverting a position that is not marked changes nothing. The If-Match header must "
                + "carry the ETag returned with the position (409 Database.ConcurrencyConflict if the levels changed since). "
                + "The change is audited. Returns the updated overview row. Permission Inventory.Stock.EditLevels.")
            .Produces<StockRow>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithResponseExample(StatusCodes.Status200OK, InventoryExamples.StockRow)
            .WithResponseExample(StatusCodes.Status400BadRequest, InventoryExamples.Problem(StockErrors.VersionRequired))
            .WithResponseExample(StatusCodes.Status401Unauthorized, InventoryExamples.Unauthorized)
            .WithResponseExample(StatusCodes.Status404NotFound, InventoryExamples.Problem(InventoryErrors.StockPositionNotFound))
            .WithResponseExample(StatusCodes.Status409Conflict, InventoryExamples.Problem(Error.Conflict(
                "Database.ConcurrencyConflict", "The record was changed by someone else. Reload it and try again.")));
}

/// <summary>Posts a stock count correction (ADJUSTMENT_IN or ADJUSTMENT_OUT) in a hub.</summary>
internal sealed record AdjustStockCommand(short WarehouseId, long PartId, decimal Quantity, short ReasonId, string? Note) : ICommand<StockAdjustmentResponse>;

internal sealed class AdjustStockCommandValidator : AbstractValidator<AdjustStockCommand>
{
    public AdjustStockCommandValidator()
    {
        RuleFor(c => new StockAdjustmentRequest(c.WarehouseId, c.PartId, c.Quantity, c.ReasonId, c.Note)).SetValidator(new StockAdjustmentRequestValidator())
            .OverridePropertyName(string.Empty);
    }
}

internal sealed class AdjustStockCommandHandler(
    InventoryDbContext db, IUnitOfWork<InventoryDbContext> unitOfWork, ICurrentUser user, TimeProvider clock)
    : ICommandHandler<AdjustStockCommand, StockAdjustmentResponse>
{
    public async Task<Result<StockAdjustmentResponse>> Handle(AdjustStockCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        // A keeper corrects the stock of the own hub only (the rule of SS302 for dispatch and receipt).
        if (!HubAccess.MayWrite(user, command.WarehouseId))
        {
            return InventoryErrors.NotYourWarehouse;
        }

        var stocked = await db.Set<WarehousePart>().AsNoTracking()
            .AnyAsync(p => p.WarehouseId == command.WarehouseId && p.PartId == command.PartId, cancellationToken).ConfigureAwait(false);
        if (!stocked)
        {
            return InventoryErrors.StockPositionNotFound;
        }

        var reason = await db.Set<AdjustmentReason>().AsNoTracking().SingleOrDefaultAsync(r => r.Id == command.ReasonId, cancellationToken).ConfigureAwait(false);
        if (reason is null)
        {
            return InventoryErrors.ReasonNotFound;
        }

        // Plan 4.1: a new adjustment chooses an active hub and part (the reason is checked by Adjust), in the order of
        // trg_stock_adjustment_references_active, which repeats the rule with the same sentence.
        var warehouse = await db.Set<Domain.Catalog.Warehouse>().AsNoTracking().Where(w => w.Id == command.WarehouseId)
            .Select(w => new ChosenReference("warehouse", w.Code, w.IsArchived)).SingleAsync(cancellationToken).ConfigureAwait(false);
        var part = await db.Set<Domain.Catalog.Part>().AsNoTracking().Where(p => p.Id == command.PartId)
            .Select(p => new { p.Code, p.IsArchived, p.UnitCost }).SingleAsync(cancellationToken).ConfigureAwait(false);
        var active = ActiveReferences.Require([warehouse, new ChosenReference("part", part.Code, part.IsArchived)]);
        if (active.IsFailure)
        {
            return active.Error;
        }

        var movement = StockMovement.Adjust(
            command.WarehouseId, command.PartId, command.Quantity, part.UnitCost, reason, command.Note,
            user.UserId ?? throw new InvalidOperationException("A stock adjustment needs a signed-in user."), clock.GetUtcNow());
        if (movement.IsFailure)
        {
            return movement.Error;
        }

        // The ledger trigger applies the quantity and refuses a shortage larger than the available stock (SS200 → 409).
        db.Add(movement.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var stock = await StockRows.FindAsync(db, command.WarehouseId, command.PartId, cancellationToken).ConfigureAwait(false);
        return new StockAdjustmentResponse(movement.Value.Id, stock!);
    }
}

internal static class AdjustStockEndpoint
{
    /// <summary>POST /api/v1/inventory/stock-adjustments — post a stock count correction.</summary>
    public static void Map(IEndpointRouteBuilder group) =>
        group.MapPost("/stock-adjustments", async (
                StockAdjustmentRequest request,
                ICommandHandler<AdjustStockCommand, StockAdjustmentResponse> handler,
                CancellationToken cancellationToken) =>
            {
                var result = await handler.Handle(
                    new AdjustStockCommand(request.WarehouseId, request.PartId, request.Quantity, request.ReasonId, request.Note), cancellationToken).ConfigureAwait(false);
                return result.IsSuccess
                    ? Results.Json(result.Value, statusCode: StatusCodes.Status201Created)
                    : result.Error.ToProblem();
            })
            .RequireAuthorization(Permissions.Inventory.Stock.Adjust)
            .WithName("AdjustStock")
            .WithSummary("Posts a stock count correction in a hub.")
            .WithDescription(
                "A positive quantity posts ADJUSTMENT_IN (surplus), a negative one ADJUSTMENT_OUT (shortage, scrap). The reason "
                + "(GET /adjustment-reasons/lookup) must be active and allow the direction (422 Inventory.ReasonDirection); an archived "
                + "hub, part or reason is refused with 422 SS500 naming it, in the API and the database; "
                + "a note is needed when the reason says so. A keeper may correct only the own hub (403, code SS302). A shortage larger than the available "
                + "stock is refused by the ledger with 409, code SS200. Returns the movement id and the position after it. "
                + "Permission Inventory.Stock.Adjust.")
            .Accepts<StockAdjustmentRequest>("application/json")
            .Produces<StockAdjustmentResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithRequestExample(new StockAdjustmentRequest(WarehouseId: 3, PartId: 1042, Quantity: -2, ReasonId: 2, Note: "Forklift damage, scrapped"))
            .WithResponseExample(StatusCodes.Status201Created, new StockAdjustmentResponse(884213, InventoryExamples.StockRow))
            .WithResponseExample(StatusCodes.Status400BadRequest, InventoryExamples.ValidationProblem("ReasonId", "Choose an adjustment reason."))
            .WithResponseExample(StatusCodes.Status422UnprocessableEntity, InventoryExamples.Problem(CatalogErrors.ArchivedReference("part", "AL38025")))
            .WithResponseExample(StatusCodes.Status401Unauthorized, InventoryExamples.Unauthorized)
            .WithResponseExample(StatusCodes.Status403Forbidden, InventoryExamples.Problem(InventoryErrors.NotYourWarehouse))
            .WithResponseExample(StatusCodes.Status404NotFound, InventoryExamples.Problem(InventoryErrors.StockPositionNotFound))
            .WithResponseExample(StatusCodes.Status409Conflict, InventoryExamples.Problem(Error.Conflict(
                "SS200", "Insufficient stock of part 1042 in warehouse 3: available 1.000, requested 2.000 (ADJUSTMENT_OUT)")));
}
