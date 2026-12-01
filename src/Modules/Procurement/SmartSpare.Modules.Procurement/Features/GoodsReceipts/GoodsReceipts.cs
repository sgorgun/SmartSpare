using System.ComponentModel;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.ApiContracts.Procurement;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Infrastructure.Security;
using SmartSpare.Modules.Procurement.Contracts;
using SmartSpare.Modules.Procurement.Domain.GoodsReceipts;
using SmartSpare.Modules.Procurement.Domain.PurchaseOrders;
using SmartSpare.Modules.Procurement.Domain.Suppliers;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;
using SmartSpare.Modules.Procurement.Infrastructure.Queries;
using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;
using SmartSpare.Modules.Procurement.Infrastructure.Monitoring;

namespace SmartSpare.Modules.Procurement.Features.GoodsReceipts;

internal sealed record PostGoodsReceiptCommand(PostGoodsReceiptRequest Request) : ICommand<GoodsReceiptDetails>;

internal sealed class PostGoodsReceiptCommandValidator : AbstractValidator<PostGoodsReceiptCommand>
{
    public PostGoodsReceiptCommandValidator() =>
        RuleFor(c => c.Request).SetValidator(new PostGoodsReceiptRequestValidator()).OverridePropertyName(string.Empty);
}

/// <summary>
/// Posts a goods receipt (ADR 0031, STAGE_7_PLAN 5.2 and 14.15, PR 7q1): loads the purchase-order lines it names, lets
/// <see cref="GoodsReceiptRules"/> decide (hub, released order of this supplier and hub, no over-receipt), then calls
/// <c>procurement.post_goods_receipt</c>, which checks the same again under lock, and writes <see cref="GoodsReceiptPosted"/>
/// in the same transaction with each line's remaining open quantity and each order's revision after posting.
/// </summary>
internal sealed class GoodsReceiptCommandHandler(
    ProcurementDbContext db, IUnitOfWork<ProcurementDbContext> unitOfWork, ICurrentUser user, TimeProvider clock, GoodsReceiptReader reader,
    ProcurementMetrics metrics)
    : ICommandHandler<PostGoodsReceiptCommand, GoodsReceiptDetails>
{
    public async Task<Result<GoodsReceiptDetails>> Handle(PostGoodsReceiptCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var request = command.Request;
        var lineIds = request.Lines.Select(l => l.PurchaseOrderLineId).ToList();
        var known = await reader.ReceivableAsync(lineIds, cancellationToken).ConfigureAwait(false);
        var decided = GoodsReceiptRules.Decide(
            request.SupplierId, request.WarehouseId, HubAccess.Of(user),
            [.. request.Lines.Select(l => new RequestedReceiptLine(l.PurchaseOrderLineId, l.Quantity))], known);
        if (decided.IsFailure)
        {
            return decided.Error;
        }

        var id = await GoodsReceiptFunctions.PostAsync(db, request.SupplierId, request.WarehouseId, request.DeliveryNote, decided.Value, cancellationToken)
            .ConfigureAwait(false);
        unitOfWork.AddIntegrationEvent(await PostedAsync(id, cancellationToken).ConfigureAwait(false));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        metrics.Step("received");
        return (await reader.ReadAsync(id, cancellationToken).ConfigureAwait(false))!;
    }

    private async Task<GoodsReceiptPosted> PostedAsync(long id, CancellationToken cancellationToken)
    {
        var receipt = await db.Set<GoodsReceipt>().AsNoTracking().Where(r => r.Id == id)
            .Select(r => new PostedReceipt(r.Id, r.Number, r.SupplierId, r.WarehouseId,
                r.Lines.Select(l => new PostedReceiptLine(l.Id, l.PurchaseOrderId, l.PurchaseOrderLineId, l.PartId, l.Quantity, l.UnitCost)).ToList()))
            .SingleAsync(cancellationToken).ConfigureAwait(false);
        var orderIds = receipt.Lines.Select(l => l.PurchaseOrderId).Distinct().ToList();
        var orders = await db.Set<PurchaseOrder>().AsNoTracking().Where(o => orderIds.Contains(o.Id))
            .Select(o => new { o.Id, o.Number, o.Revision, o.ExpectedArrivalDate }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var lines = await db.Set<PurchaseOrderLine>().AsNoTracking().Where(l => orderIds.Contains(l.PurchaseOrderId))
            .Select(l => new { l.Id, l.PurchaseOrderId, l.PartId, l.Quantity, l.ReceivedQty }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var states = orders.Select(o => new OrderAfterReceipt(o.Id, o.Number, o.Revision, o.ExpectedArrivalDate,
            [.. lines.Where(l => l.PurchaseOrderId == o.Id).Select(l => new OrderLineAfterReceipt(l.Id, l.PartId, l.Quantity, l.ReceivedQty))])).ToList();
        return GoodsReceiptEvents.Posted(receipt, states, user.UserId ?? Guid.Empty, clock.GetUtcNow());
    }
}

/// <summary>A posted receipt as the database wrote it, for its event.</summary>
internal sealed record PostedReceipt(long Id, string Number, int SupplierId, short WarehouseId, IReadOnlyList<PostedReceiptLine> Lines);

/// <summary>A posted receipt line as the database wrote it.</summary>
internal sealed record PostedReceiptLine(long Id, long PurchaseOrderId, long PurchaseOrderLineId, long PartId, decimal Quantity, decimal UnitCost);

/// <summary>An order touched by a receipt, as the database left it.</summary>
internal sealed record OrderAfterReceipt(long Id, string Number, int Revision, DateOnly? ExpectedArrivalDate, IReadOnlyList<OrderLineAfterReceipt> Lines);

/// <summary>A line of such an order.</summary>
internal sealed record OrderLineAfterReceipt(long Id, long PartId, decimal Quantity, decimal ReceivedQty);

/// <summary>
/// The event of a posted receipt (ADR 0031 decision 6), built from the receipt and its orders as the database left them:
/// each received line, and each order's full open state (revision, expected arrival, every line still open), so Inventory
/// can apply it like a release whatever order the events arrive in.
/// </summary>
internal static class GoodsReceiptEvents
{
    public static GoodsReceiptPosted Posted(PostedReceipt receipt, IReadOnlyList<OrderAfterReceipt> orders, Guid actorId, DateTimeOffset at)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        ArgumentNullException.ThrowIfNull(orders);
        return new GoodsReceiptPosted(
            receipt.Id, receipt.Number, receipt.SupplierId, receipt.WarehouseId,
            [.. receipt.Lines.OrderBy(l => l.Id).Select(l => new GoodsReceiptPostedLine(l.Id, l.PurchaseOrderId, l.PurchaseOrderLineId, l.PartId, l.Quantity, l.UnitCost))],
            [.. orders.OrderBy(o => o.Id).Select(o => new GoodsReceiptOrderState(o.Id, o.Number, o.Revision, o.ExpectedArrivalDate,
                [.. o.Lines.Where(l => l.Quantity > l.ReceivedQty).OrderBy(l => l.PartId)
                    .Select(l => new PurchaseOrderOpenLine(l.Id, l.PartId, l.Quantity - l.ReceivedQty))]))],
            actorId, at)
        {
            OccurredAt = at,
        };
    }
}

/// <summary>The goods receipt endpoints of PR 7q1 under <c>/api/v1/procurement</c>.</summary>
internal static class GoodsReceiptEndpoints
{
    private static readonly GoodsReceiptSummary ExampleSummary = new(
        512, "GR-2026-000041", 7, "JD-PD", 1, "VLN", "DN-88412", new DateTimeOffset(2026, 12, 2, 8, 40, 0, TimeSpan.Zero), 1);

    private static readonly GoodsReceiptDetails Example = new(
        ExampleSummary, [new GoodsReceiptLineResponse(1203, 9021, "PO-2026-000412", 1042, "RE504836", 20, 46.00m)]);

    public static void Map(IEndpointRouteBuilder v1)
    {
        v1.MapGet("/goods-receipts", async (
                [Description("Only this supplier's receipts.")] int? supplierId,
                [Description("Only receipts at this hub.")] short? warehouseId,
                [Description("Page, from 1.")] int? page,
                [Description("Receipts per page, 1 to 100 (default 20).")] int? pageSize,
                IQueryHandler<ListGoodsReceiptsQuery, PagedResponse<GoodsReceiptSummary>> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new ListGoodsReceiptsQuery(supplierId, warehouseId, page ?? 1, pageSize ?? 20), cancellationToken).ConfigureAwait(false))
                    .ToHttpResult())
            .RequireAuthorization(Permissions.Procurement.PurchaseOrder.View)
            .WithTags("Goods receipts")
            .WithName("ListGoodsReceipts")
            .WithSummary("Lists posted goods receipts, newest first.")
            .WithDescription("Posted receipts are final (ADR 0031). Permission Procurement.PurchaseOrder.View (every role).")
            .Produces<PagedResponse<GoodsReceiptSummary>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithResponseExample(StatusCodes.Status200OK, new PagedResponse<GoodsReceiptSummary>([ExampleSummary], 1, 20, 1))
            .WithResponseExample(StatusCodes.Status400BadRequest, OpenApiConventions.Problem(CatalogErrors.InvalidPaging));

        v1.MapGet("/goods-receipts/{id:long}", async (
                [Description("Goods receipt id.")] long id,
                IQueryHandler<GetGoodsReceiptQuery, GoodsReceiptDetails> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new GetGoodsReceiptQuery(id), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Procurement.PurchaseOrder.View)
            .WithTags("Goods receipts")
            .WithName("GetGoodsReceipt")
            .WithSummary("Reads a posted goods receipt with its lines.")
            .WithDescription("Each line with its purchase order, part, quantity and unit cost. Permission Procurement.PurchaseOrder.View.")
            .Produces<GoodsReceiptDetails>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithResponseExample(StatusCodes.Status200OK, Example)
            .WithResponseExample(StatusCodes.Status404NotFound, OpenApiConventions.Problem(GoodsReceiptErrors.NotFound));

        v1.MapGet("/goods-receipts/receivable-lines", async (
                [Description("The supplier that delivered.")] int supplierId,
                [Description("The receiving hub.")] short warehouseId,
                IQueryHandler<ListReceivableLinesQuery, IReadOnlyList<ReceivableOrderLine>> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new ListReceivableLinesQuery(supplierId, warehouseId), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Procurement.PurchaseOrder.Receive)
            .WithTags("Goods receipts")
            .WithName("ListReceivableOrderLines")
            .WithSummary("Lists the open purchase-order lines a receipt from a supplier at a hub may book.")
            .WithDescription(
                "STAGE_7_PLAN 4.2: the open lines of the supplier's released, exported or partially received orders for the hub, "
                + "earliest expected arrival first, each with its open quantity (the default and the maximum of a receipt line). "
                + "Permission Procurement.PurchaseOrder.Receive.")
            .Produces<IReadOnlyList<ReceivableOrderLine>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithResponseExample(StatusCodes.Status200OK, new ReceivableOrderLine[]
            {
                new(9021, 3108, "PO-2026-000412", 1042, "RE504836", "Engine oil filter", 40, 15, 25, new DateOnly(2026, 12, 14)),
            });

        v1.MapPost("/goods-receipts", async (
                PostGoodsReceiptRequest request, ICommandHandler<PostGoodsReceiptCommand, GoodsReceiptDetails> handler, CancellationToken cancellationToken) =>
            {
                var result = await handler.Handle(new PostGoodsReceiptCommand(request), cancellationToken).ConfigureAwait(false);
                return result.IsSuccess
                    ? Results.Created($"/api/v1/procurement/goods-receipts/{result.Value.Receipt.Id}", result.Value)
                    : result.Error.ToProblem();
            })
            .RequireAuthorization(Permissions.Procurement.PurchaseOrder.Receive)
            .WithTags("Goods receipts")
            .WithName("PostGoodsReceipt")
            .WithSummary("Posts a goods receipt: what arrived from one supplier at one hub.")
            .WithDescription(
                "ADR 0031: created and posted in one step and final from then on; a wrong receipt is corrected with a stock "
                + "adjustment with the reason GOODS_RECEIPT_ERROR, and the order's open quantity is not restored. A keeper "
                + "receives only at the own hub (403 SS302). Every line belongs to a released, exported or partially received order "
                + "of this supplier and hub (409 SS300 for a cancelled order or one returned to draft; 422 "
                + "Procurement.ReceiptLineMismatch, Procurement.UnknownOrderLine) and never exceeds its open quantity (422 SS403; no "
                + "tolerance). The order becomes partially received or received, and GoodsReceiptPosted is published. The database "
                + "repeats every rule (procurement.post_goods_receipt). Permission Procurement.PurchaseOrder.Receive.")
            .Accepts<PostGoodsReceiptRequest>("application/json")
            .Produces<GoodsReceiptDetails>(StatusCodes.Status201Created)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithRequestExample(new PostGoodsReceiptRequest(7, 1, "DN-88412", [new GoodsReceiptLineRequest(9021, 20)]))
            .WithResponseExample(StatusCodes.Status201Created, Example)
            .WithResponseExample(StatusCodes.Status403Forbidden, OpenApiConventions.Problem(GoodsReceiptErrors.NotYourHub))
            .WithResponseExample(StatusCodes.Status409Conflict, OpenApiConventions.Problem(GoodsReceiptErrors.NotReceivable("PO-2026-000412", PoStatus.Cancelled)))
            .WithResponseExample(StatusCodes.Status422UnprocessableEntity, OpenApiConventions.Problem(GoodsReceiptErrors.OverReceipt("RE504836", 25, 20, "PO-2026-000412")));
    }
}
