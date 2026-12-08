using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Inventory;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Infrastructure.Security;
using SmartSpare.Modules.Inventory.Domain;
using SmartSpare.Modules.Inventory.Domain.Stock;
using SmartSpare.Modules.Inventory.Infrastructure.Persistence;
using SmartSpare.Modules.Inventory.Infrastructure.Queries;
using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Inventory.Features.Sales;

/// <summary>Records one counter sale (STAGE_9_PLAN 4, #479): an ISSUE_SALE through the stock ledger.</summary>
internal sealed record RecordCounterSaleCommand(short WarehouseId, long PartId, decimal Quantity, string DocumentRef) : ICommand<CounterSaleResponse>;

internal sealed class RecordCounterSaleCommandValidator : AbstractValidator<RecordCounterSaleCommand>
{
    public RecordCounterSaleCommandValidator() =>
        RuleFor(c => new CounterSaleRequest(c.WarehouseId, c.PartId, c.Quantity, c.DocumentRef)).SetValidator(new CounterSaleRequestValidator())
            .OverridePropertyName(string.Empty);
}

/// <summary>
/// Checks what the API can say clearly (the own hub, a stocked position, active hub and part), then posts the sale through
/// <c>inventory.record_counter_sale</c>, which repeats every rule in the database (Inventory.Sale.Record, the hub, archived
/// references, no negative stock: SS301, SS302, SS500, SS200). The sale counts as demand like any other: the ledger's
/// demand-week trigger marks the week for Forecasting's weekly demand copy.
/// </summary>
internal sealed class RecordCounterSaleCommandHandler(InventoryDbContext db, ICurrentUser user)
    : ICommandHandler<RecordCounterSaleCommand, CounterSaleResponse>
{
    public async Task<Result<CounterSaleResponse>> Handle(RecordCounterSaleCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var stocked = await db.Set<WarehousePart>().AsNoTracking()
            .AnyAsync(p => p.WarehouseId == command.WarehouseId && p.PartId == command.PartId, cancellationToken).ConfigureAwait(false);
        // A stocked position implies its hub and part exist (foreign keys); without one the references are not read.
        var warehouse = stocked
            ? await db.Set<Domain.Catalog.Warehouse>().AsNoTracking().Where(w => w.Id == command.WarehouseId)
                .Select(w => new ChosenReference("warehouse", w.Code, w.IsArchived)).SingleAsync(cancellationToken).ConfigureAwait(false)
            : default;
        var part = stocked
            ? await db.Set<Domain.Catalog.Part>().AsNoTracking().Where(p => p.Id == command.PartId)
                .Select(p => new ChosenReference("part", p.Code, p.IsArchived)).SingleAsync(cancellationToken).ConfigureAwait(false)
            : default;
        var admitted = CounterSaleAdmission.Check(HubAccess.MayWrite(user, command.WarehouseId), stocked, warehouse, part);
        if (admitted.IsFailure)
        {
            return admitted.Error;
        }

        var movementId = await SaleFunctions.RecordAsync(db, command.WarehouseId, command.PartId, command.Quantity, command.DocumentRef.Trim(), cancellationToken)
            .ConfigureAwait(false);
        var stock = await StockRows.FindAsync(db, command.WarehouseId, command.PartId, cancellationToken).ConfigureAwait(false);
        return new CounterSaleResponse(movementId, stock!);
    }
}

internal static class CounterSaleEndpoint
{
    /// <summary>POST /api/v1/inventory/sales — record a counter sale.</summary>
    public static void Map(IEndpointRouteBuilder group) =>
        group.MapPost("/sales", async (
                CounterSaleRequest request,
                ICommandHandler<RecordCounterSaleCommand, CounterSaleResponse> handler,
                CancellationToken cancellationToken) =>
            {
                var result = await handler.Handle(
                    new RecordCounterSaleCommand(request.WarehouseId, request.PartId, request.Quantity, request.DocumentRef), cancellationToken).ConfigureAwait(false);
                return result.IsSuccess
                    ? Results.Json(result.Value, statusCode: StatusCodes.Status201Created)
                    : result.Error.ToProblem();
            })
            .RequireAuthorization(Permissions.Inventory.Sale.Record)
            .WithName("RecordCounterSale")
            .WithSummary("Records a counter sale of a spare part at a hub.")
            .WithDescription(
                "Posts ISSUE_SALE through the stock ledger with the POS receipt or invoice number. The sale counts as demand: it "
                + "reaches Forecasting's weekly demand copy like any demand line, so the next forecast run reads it. A keeper "
                + "sells at the own hub only (403, code SS302); an archived hub or part is refused with 422 SS500 naming it; a "
                + "sale larger than the available stock is refused by the ledger with 409, code SS200. The database repeats every "
                + "rule (inventory.record_counter_sale, SS301 without the permission). Returns the movement id and the position "
                + "after it. Permission Inventory.Sale.Record (warehouse keepers and administrators).")
            .Accepts<CounterSaleRequest>("application/json")
            .Produces<CounterSaleResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithRequestExample(new CounterSaleRequest(WarehouseId: 3, PartId: 1042, Quantity: 2, DocumentRef: "POS-KLP-2026-004211"))
            .WithResponseExample(StatusCodes.Status201Created, new CounterSaleResponse(884214, InventoryExamples.StockRow))
            .WithResponseExample(StatusCodes.Status400BadRequest, InventoryExamples.ValidationProblem("DocumentRef", "Enter the POS receipt or invoice number."))
            .WithResponseExample(StatusCodes.Status422UnprocessableEntity, InventoryExamples.Problem(CatalogErrors.ArchivedReference("part", "AL38025")))
            .WithResponseExample(StatusCodes.Status401Unauthorized, InventoryExamples.Unauthorized)
            .WithResponseExample(StatusCodes.Status403Forbidden, InventoryExamples.Problem(InventoryErrors.NotYourWarehouse))
            .WithResponseExample(StatusCodes.Status404NotFound, InventoryExamples.Problem(InventoryErrors.StockPositionNotFound))
            .WithResponseExample(StatusCodes.Status409Conflict, InventoryExamples.Problem(Error.Conflict(
                "SS200", "Insufficient stock of part 1042 in warehouse 3: available 1.000, requested 2.000 (ISSUE_SALE)")));
}
