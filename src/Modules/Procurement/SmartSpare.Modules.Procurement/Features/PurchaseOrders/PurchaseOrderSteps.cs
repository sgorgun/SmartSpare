using System.Text;
using System.ComponentModel;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.ApiContracts.Procurement;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Procurement.Domain.PurchaseOrders;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;
using SmartSpare.Modules.Procurement.Infrastructure.Queries;
using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;
using SmartSpare.Modules.Procurement.Infrastructure.Monitoring;

namespace SmartSpare.Modules.Procurement.Features.PurchaseOrders;

/// <summary>A step after submit; <see cref="Version"/> is the If-Match of the order as read (14.12 item 6).</summary>
internal sealed record PurchaseOrderStepCommand(long Id, string Step, string? Reason, uint? Version) : ICommand<PurchaseOrderDetails>;

/// <summary>Re-prices the lines of a draft to the prices in effect (ADR 0030 amendment 1), audited.</summary>
internal sealed record RefreshPurchaseOrderPricesCommand(long Id, uint? Version) : ICommand<PurchaseOrderDetails>;

/// <summary>
/// The steps after submit (STAGE_7_PLAN 5.1 and 14.12, PR 7o2): approve, return to draft, export and cancel. Each loads the
/// order with its version, lets <see cref="OrderDecisions"/> decide (If-Match, permission, brand scope over every line,
/// four-eyes), then calls the SQL function in the same transaction, which checks the same again and locks the row. Two
/// concurrent approvals of the same version: the second finds the version changed (409) or the order already approved
/// (SS300, 409), never a double approval.
/// </summary>
internal sealed class PurchaseOrderStepHandler(
    ProcurementDbContext db, IUnitOfWork<ProcurementDbContext> unitOfWork, ICurrentUser user, PurchaseOrderReader reader, TimeProvider clock,
    ProcurementMetrics metrics)
    : ICommandHandler<PurchaseOrderStepCommand, PurchaseOrderDetails>,
      ICommandHandler<RefreshPurchaseOrderPricesCommand, PurchaseOrderDetails>
{
    public async Task<Result<PurchaseOrderDetails>> Handle(PurchaseOrderStepCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await OrderFactsLoader.LoadAsync(db, command.Id, cancellationToken).ConfigureAwait(false) is not { } loaded)
        {
            return OrderErrors.NotFound;
        }

        var reason = OrderDecisions.Step(
            command.Step, loaded.Facts, OrderFactsLoader.Actor(user), loaded.Order.Number, command.Version, loaded.Version, command.Reason);
        if (reason.IsFailure)
        {
            return reason.Error;
        }

        var call = command.Step switch
        {
            OrderActions.Approve => PurchaseOrderFunctions.ApproveAsync(db, command.Id, cancellationToken),
            OrderActions.ReturnToDraft => PurchaseOrderFunctions.ReturnToDraftAsync(db, command.Id, reason.Value, cancellationToken),
            OrderActions.Export => PurchaseOrderFunctions.ExportAsync(db, command.Id, cancellationToken),
            _ => PurchaseOrderFunctions.CancelAsync(db, command.Id, reason.Value, cancellationToken),
        };
        await call.ConfigureAwait(false);
        await PurchaseOrderEventQueue.QueueAsync(
            db, unitOfWork, command.Id, loaded.Order.Status, user.UserId ?? Guid.Empty, clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        metrics.Step(command.Step switch
        {
            OrderActions.Approve => "approved",
            OrderActions.ReturnToDraft => "returned_to_draft",
            OrderActions.Export => "exported",
            _ => "cancelled",
        });
        return (await reader.ReadAsync(command.Id, cancellationToken).ConfigureAwait(false))!;
    }

    public async Task<Result<PurchaseOrderDetails>> Handle(RefreshPurchaseOrderPricesCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var order = await db.Set<PurchaseOrder>().Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == command.Id, cancellationToken).ConfigureAwait(false);
        if (order is null)
        {
            return OrderErrors.NotFound;
        }

        if (OrderDecisions.CheckVersion(command.Version, db.Entry(order).Property<uint>("xmin").CurrentValue) is { } stale)
        {
            return stale;
        }

        var current = await reader.CurrentPricesAsync(order.SupplierId, [.. order.Lines.Select(l => l.PartId)], cancellationToken).ConfigureAwait(false);
        var refreshed = order.RefreshPrices(LinePriceChanges.InCurrency(current, order.CurrencyCode));
        if (refreshed.IsFailure)
        {
            return refreshed.Error;
        }

        // The line trigger keeps the draft-only rule; the audit trail records every changed price, and the order row's
        // total under the same reason, so the order's history names who refreshed (PR 7r1).
        await AuditReason.SetAsync(db, OrderDecisions.RefreshPricesReason, cancellationToken).ConfigureAwait(false);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return (await reader.ReadAsync(order.Id, cancellationToken).ConfigureAwait(false))!;
    }
}

internal sealed class PurchaseOrderStepCommandValidator : AbstractValidator<PurchaseOrderStepCommand>
{
    public PurchaseOrderStepCommandValidator() =>
        RuleFor(c => c.Reason).MaximumLength(PurchaseOrder.MaxReasonLength).WithMessage("Give a reason of at most 300 characters.");
}

/// <summary>The step endpoints of PR 7o2 under <c>/api/v1/procurement/purchase-orders/{id}</c>.</summary>
internal static class PurchaseOrderStepEndpoints
{
    private const string Common =
        " Needs If-Match with the version read (missing: 400 Procurement.VersionRequired; changed meanwhile: 409 "
        + "Database.ConcurrencyConflict). The database repeats every check. Returns the order with its allowedActions.";

    public static void Map(IEndpointRouteBuilder v1)
    {
        MapStep(v1, "approve", OrderActions.Approve, Permissions.Procurement.PurchaseOrder.Approve, "ApprovePurchaseOrder",
            "Approves a purchase order that waits for approval.",
            "STAGE_7_PLAN 14.12: only an order that requires approval (pendingApproval); never by its author, the "
            + "Superadministrator included (403 SS301, four-eyes, also a database CHECK); a brand manager only if every line's "
            + "brand is theirs (403 Procurement.OutOfBrandScope), any brand with Procurement.PurchaseOrder.ApproveAnyBrand. The "
            + "release is recorded as APPROVED and the expected arrival set. Before approving, priceChanges shows every line "
            + "whose supplier price changed since it was created (ADR 0030).", hasReason: false, OrderDecisions.FourEyes("PO-2026-000412"));
        MapStep(v1, "return-to-draft", OrderActions.ReturnToDraft, Permissions.Procurement.PurchaseOrder.Approve, "ReturnPurchaseOrderToDraft",
            "Returns a pending or released purchase order to draft.",
            "STAGE_7_PLAN 14.12 item 5: clears any approval and the decision of submit, so a resubmission re-evaluates the "
            + "threshold; only before export, and never once goods were received (409 SS300, 14.14). Needs a reason (audited) and "
            + "the approve permission within the brand scope (403 Procurement.OutOfBrandScope). A released order publishes "
            + "PurchaseOrderReturnedToDraft, so Inventory removes its expected receipts.", hasReason: true, OrderDecisions.HasReceipts);
        MapStep(v1, "export", OrderActions.Export, Permissions.Procurement.PurchaseOrder.Create, "ExportPurchaseOrder",
            "Marks a released purchase order as sent to the supplier.",
            "Only a released order (approved) is exported (409 SS300).", hasReason: false,
            Error.Conflict("SS300", "A purchase order that is pending approval cannot be exported; only a released one can."));
        MapStep(v1, "cancel", OrderActions.Cancel, Permissions.Procurement.PurchaseOrder.Cancel, "CancelPurchaseOrder",
            "Cancels a purchase order.",
            "A draft, pending, released, exported or partially received order (a received or cancelled one: 409 SS300). "
            + "Cancelling a partially received order closes the remaining quantities; what was received stays (14.14). Needs a "
            + "reason (audited); a brand manager only within the brand scope (403 Procurement.OutOfBrandScope), any brand with "
            + "Procurement.PurchaseOrder.CancelAnyBrand. A released order publishes PurchaseOrderCancelled, so Inventory removes "
            + "its open expected receipts.", hasReason: true, OrderDecisions.OutOfBrandScope);

        v1.MapPost("/purchase-orders/{id:long}/refresh-prices", async (
                [Description("Purchase order id.")] long id,
                [Description("The version read, as its ETag.")][FromHeader(Name = "If-Match")] string? ifMatch,
                ICommandHandler<RefreshPurchaseOrderPricesCommand, PurchaseOrderDetails> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new RefreshPurchaseOrderPricesCommand(id, Versions.Parse(ifMatch)), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Procurement.PurchaseOrder.Create)
            .WithTags("Purchase orders")
            .WithName("RefreshPurchaseOrderPrices")
            .WithSummary("Re-prices the lines of a draft to the supplier's prices in effect.")
            .WithDescription(
                "ADR 0030 amendment 1: a line's price is fixed when it is created and never refreshed silently; this explicit step "
                + "is the only way to re-price, and every changed price is in the audit trail with the reason \"" + OrderDecisions.RefreshPricesReason
                + "\", so the order's history names who refreshed. Only a draft (409 SS300)." + Common)
            .Produces<PurchaseOrderDetails>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithResponseExample(StatusCodes.Status200OK, PurchaseOrderEndpoints.Example)
            .WithResponseExample(StatusCodes.Status400BadRequest, OpenApiConventions.Problem(OrderDecisions.VersionRequired))
            .WithResponseExample(StatusCodes.Status404NotFound, OpenApiConventions.Problem(OrderErrors.NotFound))
            .WithResponseExample(StatusCodes.Status409Conflict, OpenApiConventions.Problem(OrderErrors.NotDraft(PoStatus.Approved)));

        v1.MapGet("/purchase-orders/{id:long}/export.csv", async (
                [Description("Purchase order id.")] long id,
                IQueryHandler<GetSupplierOrderFileQuery, SupplierOrderFileDocument> handler, CancellationToken cancellationToken) =>
            {
                var file = await handler.Handle(new GetSupplierOrderFileQuery(id), cancellationToken).ConfigureAwait(false);
                return file.IsSuccess
                    ? Results.File(Encoding.UTF8.GetBytes(file.Value.Content), "text/csv; charset=utf-8", file.Value.FileName)
                    : file.Error.ToProblem();
            })
            .RequireAuthorization(Permissions.Procurement.PurchaseOrder.Create)
            .WithTags("Purchase orders")
            .WithName("GetSupplierOrderFile")
            .WithSummary("Returns the supplier's file of an exported purchase order.")
            .WithDescription(
                "STAGE_7_PLAN 5.1 and 14.19 item 4 (#304): the CSV sent to the supplier, one row per line: order number, supplier "
                + "code, the supplier's part number (the OEM number when the supplier has none), OEM number, description, quantity, "
                + "unit price, currency, line amount and the expected date. The export step produces it: the order page exports and "
                + "downloads in one click, and the file can be downloaded again while the order is exported, partially received or "
                + "received; before the export there is none (409 Procurement.NotExported). No personal data: supplier contacts are "
                + "not part of it. Permission Procurement.PurchaseOrder.Create.")
            .Produces(StatusCodes.Status200OK, contentType: "text/csv")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithResponseExample(StatusCodes.Status404NotFound, OpenApiConventions.Problem(OrderErrors.NotFound))
            .WithResponseExample(StatusCodes.Status409Conflict, OpenApiConventions.Problem(SupplierOrderFile.NotExported(PoStatus.Approved)));

        v1.MapGet("/purchase-orders/{id:long}/history", async (
                [Description("Purchase order id.")] long id,
                [Description("Page number, from 1.")] int? page,
                [Description("Changes per page, 1 to 100 (default 20).")] int? pageSize,
                IQueryHandler<GetPurchaseOrderHistoryQuery, PagedResponse<RecordHistoryEntry>> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new GetPurchaseOrderHistoryQuery(id, page ?? 1, pageSize ?? CatalogLimits.DefaultHistoryPageSize), cancellationToken)
                    .ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Procurement.PurchaseOrder.View)
            .WithTags("Purchase orders")
            .WithName("GetPurchaseOrderHistory")
            .WithSummary("Returns the change history of one purchase order.")
            .WithDescription(
                "Newest first, from the audit trail of the order, as the catalogues' history: when, who (the colleague by first name "
                + "and initial, e.g. Rasa K.; Anonymised Employee after an erasure; none for the system), what changed (field, old and "
                + "new value) and the reason given: submit and the release, approve, return to draft and cancel with their reasons, "
                + "export, and refresh prices (reason \"" + OrderDecisions.RefreshPricesReason + "\", the total changing). Account ids "
                + "are left out, because the entry names who acted (STAGE_7_PLAN 14.16). Permission Procurement.PurchaseOrder.View.")
            .Produces<PagedResponse<RecordHistoryEntry>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithResponseExample(StatusCodes.Status200OK, new PagedResponse<RecordHistoryEntry>(
                [
                    new RecordHistoryEntry(new DateTimeOffset(2026, 12, 1, 10, 5, 0, TimeSpan.Zero), "changed", "Rasa K.",
                        [new RecordChange("Status", "pending_approval", "draft")], "Supplier confirmed a lower price next week"),
                    new RecordHistoryEntry(new DateTimeOffset(2026, 12, 1, 9, 40, 0, TimeSpan.Zero), "changed", "Tomas P.",
                        [new RecordChange("Total", "6440.00", "6650.00")], OrderDecisions.RefreshPricesReason),
                ],
                1, CatalogLimits.DefaultHistoryPageSize, 2))
            .WithResponseExample(StatusCodes.Status400BadRequest, OpenApiConventions.Problem(CatalogErrors.InvalidPaging))
            .WithResponseExample(StatusCodes.Status404NotFound, OpenApiConventions.Problem(OrderErrors.NotFound));
    }

    private static void MapStep(
        IEndpointRouteBuilder v1, string path, string step, string permission, string name, string summary, string description, bool hasReason, Error refusal)
    {
        var builder = hasReason
            ? v1.MapPost($"/purchase-orders/{{id:long}}/{path}", async (
                    [Description("Purchase order id.")] long id,
                    PurchaseOrderReasonRequest request,
                    [Description("The version read, as its ETag.")][FromHeader(Name = "If-Match")] string? ifMatch,
                    ICommandHandler<PurchaseOrderStepCommand, PurchaseOrderDetails> handler, CancellationToken cancellationToken) =>
                    (await handler.Handle(new PurchaseOrderStepCommand(id, step, request.Reason, Versions.Parse(ifMatch)), cancellationToken).ConfigureAwait(false)).ToHttpResult())
                .Accepts<PurchaseOrderReasonRequest>("application/json")
                .WithRequestExample(new PurchaseOrderReasonRequest("Supplier confirmed a lower price next week"))
            : v1.MapPost($"/purchase-orders/{{id:long}}/{path}", async (
                    [Description("Purchase order id.")] long id,
                    [Description("The version read, as its ETag.")][FromHeader(Name = "If-Match")] string? ifMatch,
                    ICommandHandler<PurchaseOrderStepCommand, PurchaseOrderDetails> handler, CancellationToken cancellationToken) =>
                    (await handler.Handle(new PurchaseOrderStepCommand(id, step, null, Versions.Parse(ifMatch)), cancellationToken).ConfigureAwait(false)).ToHttpResult());
        builder
            .RequireAuthorization(permission)
            .WithTags("Purchase orders")
            .WithName(name)
            .WithSummary(summary)
            .WithDescription(description + Common + $" Permission {permission}.")
            .Produces<PurchaseOrderDetails>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithResponseExample(StatusCodes.Status200OK, PurchaseOrderEndpoints.Example)
            .WithResponseExample(StatusCodes.Status400BadRequest, OpenApiConventions.Problem(OrderDecisions.VersionRequired))
            .WithResponseExample(StatusCodes.Status404NotFound, OpenApiConventions.Problem(OrderErrors.NotFound))
            .WithResponseExample(refusal.Type == ErrorType.Forbidden ? StatusCodes.Status403Forbidden : StatusCodes.Status409Conflict, OpenApiConventions.Problem(refusal));
    }
}
