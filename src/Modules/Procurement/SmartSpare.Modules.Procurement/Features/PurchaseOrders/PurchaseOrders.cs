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
using SmartSpare.Modules.Procurement.Domain.PurchaseOrders;
using SmartSpare.Modules.Procurement.Domain.Suppliers;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;
using SmartSpare.Modules.Procurement.Infrastructure.Queries;
using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;
using SmartSpare.Modules.Procurement.Infrastructure.Monitoring;

namespace SmartSpare.Modules.Procurement.Features.PurchaseOrders;

internal sealed record CreatePurchaseOrderCommand(CreatePurchaseOrderRequest Request) : ICommand<PurchaseOrderDetails>;

internal sealed record ReplacePurchaseOrderLinesCommand(long Id, ReplacePurchaseOrderLinesRequest Request) : ICommand<PurchaseOrderDetails>;

internal sealed record SubmitPurchaseOrderCommand(long Id) : ICommand<PurchaseOrderDetails>;

internal sealed record GetPurchaseOrderQuery(long Id) : IQuery<PurchaseOrderDetails>;

internal sealed record ListPurchaseOrdersQuery(string? Status, int? SupplierId, short? WarehouseId, int Page, int PageSize) : IQuery<PagedResponse<PurchaseOrderSummary>>;

internal sealed class CreatePurchaseOrderCommandValidator : AbstractValidator<CreatePurchaseOrderCommand>
{
    public CreatePurchaseOrderCommandValidator() => RuleFor(c => c.Request).SetValidator(new CreatePurchaseOrderRequestValidator());
}

internal sealed class ReplacePurchaseOrderLinesCommandValidator : AbstractValidator<ReplacePurchaseOrderLinesCommand>
{
    public ReplacePurchaseOrderLinesCommandValidator() =>
        RuleFor(c => c.Request).SetValidator(new ReplacePurchaseOrderLinesRequestValidator()).OverridePropertyName(string.Empty);
}

/// <summary>
/// Creating a draft, setting its lines and submitting it (STAGE_7_PLAN 5.1 and 14.12, PR 7o1b). The handler asks the
/// aggregate and the pure rules over the loaded records first; the database repeats every rule (<c>procurement/0015</c>):
/// the active supplier and hub, the supplier's terms and prices of each line, and the decision at submit.
/// </summary>
internal sealed class PurchaseOrderCommandHandler(
    ProcurementDbContext db, IUnitOfWork<ProcurementDbContext> unitOfWork, ICurrentUser user, TimeProvider clock, PurchaseOrderReader reader,
    ProcurementMetrics metrics)
    : ICommandHandler<CreatePurchaseOrderCommand, PurchaseOrderDetails>,
      ICommandHandler<ReplacePurchaseOrderLinesCommand, PurchaseOrderDetails>,
      ICommandHandler<SubmitPurchaseOrderCommand, PurchaseOrderDetails>
{
    public async Task<Result<PurchaseOrderDetails>> Handle(CreatePurchaseOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var request = command.Request;
        var supplier = await db.Set<Supplier>().AsNoTracking().Where(s => s.Id == request.SupplierId)
            .Select(s => new SupplierFacts(s.Code, s.IsArchived, s.CurrencyCode)).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var hub = await db.Set<WarehouseSnapshot>().AsNoTracking().Where(w => w.WarehouseId == request.WarehouseId)
            .Select(w => (ChosenReference?)new ChosenReference("warehouse", w.Code, w.IsArchived)).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var currency = NewOrderReferences.Check(supplier, hub);
        if (currency.IsFailure)
        {
            return currency.Error;
        }

        var order = PurchaseOrder.Draft(request.SupplierId, request.WarehouseId, currency.Value, request.IsUrgent, request.UrgentReason, CurrentUser());
        if (order.IsFailure)
        {
            return order.Error;
        }

        db.Add(order.Value);
        if (request.Lines is { Count: > 0 } lines)
        {
            var drafts = await OrderLines.ResolveAsync(db, order.Value, lines, Today(), cancellationToken).ConfigureAwait(false);
            if (drafts.IsFailure)
            {
                return drafts.Error;
            }

            var replaced = order.Value.ReplaceLines(drafts.Value);
            if (replaced.IsFailure)
            {
                return replaced.Error;
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        metrics.Step("created");
        return (await reader.ReadAsync(order.Value.Id, cancellationToken).ConfigureAwait(false))!;
    }

    public async Task<Result<PurchaseOrderDetails>> Handle(ReplacePurchaseOrderLinesCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await TrackedAsync(command.Id, cancellationToken).ConfigureAwait(false) is not { } order)
        {
            return OrderErrors.NotFound;
        }

        if (order.Status != PoStatus.Draft)
        {
            return OrderErrors.NotDraft(order.Status);
        }

        var drafts = await OrderLines.ResolveAsync(db, order, command.Request.Lines, Today(), cancellationToken).ConfigureAwait(false);
        if (drafts.IsFailure)
        {
            return drafts.Error;
        }

        var replaced = order.ReplaceLines(drafts.Value);
        if (replaced.IsFailure)
        {
            return replaced.Error;
        }

        foreach (var line in replaced.Value.Removed)
        {
            db.Remove(line);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return (await reader.ReadAsync(order.Id, cancellationToken).ConfigureAwait(false))!;
    }

    public async Task<Result<PurchaseOrderDetails>> Handle(SubmitPurchaseOrderCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (await TrackedAsync(command.Id, cancellationToken).ConfigureAwait(false) is not { } order)
        {
            return OrderErrors.NotFound;
        }

        var submittable = order.CanSubmit();
        if (submittable.IsFailure)
        {
            return submittable.Error;
        }

        // The function decides and stores approval_required and releases an order that needs no approval (14.12); an
        // automatic release tells Inventory what to expect (14.14).
        var before = order.Status;
        await PurchaseOrderFunctions.SubmitAsync(db, order.Id, cancellationToken).ConfigureAwait(false);
        await PurchaseOrderEventQueue.QueueAsync(db, unitOfWork, order.Id, before, CurrentUser(), clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        var submitted = (await reader.ReadAsync(order.Id, cancellationToken).ConfigureAwait(false))!;
        metrics.Step("submitted");
        if (submitted.Order.Status == PurchaseOrderStatuses.Approved)
        {
            metrics.Step("released");
        }

        return submitted;
    }

    private Task<PurchaseOrder?> TrackedAsync(long id, CancellationToken cancellationToken) =>
        db.Set<PurchaseOrder>().Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == id, cancellationToken);

    private Guid CurrentUser() => user.UserId ?? throw new InvalidOperationException("A purchase order needs a signed-in user.");

    private DateOnly Today() => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
}

/// <summary>
/// Loads what the line rules need (the parts of Procurement's copy, the supplier's offers and their prices on the order
/// date) and lets <see cref="OrderLineRules"/> decide, in the order of <c>trg_po_line_validate</c>.
/// </summary>
internal static class OrderLines
{
    public static async Task<Result<IReadOnlyList<PurchaseOrderLineDraft>>> ResolveAsync(
        ProcurementDbContext db, PurchaseOrder order, IReadOnlyList<PurchaseOrderLineRequest> lines, DateOnly today, CancellationToken cancellationToken)
    {
        var partIds = lines.Select(l => l.PartId).ToList();
        var parts = await db.Set<PartSnapshot>().AsNoTracking().Where(p => partIds.Contains(p.PartId))
            .ToDictionaryAsync(p => p.PartId, p => new PartFacts(p.PartId, p.OemPartNumber, p.IsActive), cancellationToken).ConfigureAwait(false);
        var offers = await db.Set<SupplierPart>().AsNoTracking().Where(sp => sp.SupplierId == order.SupplierId && partIds.Contains(sp.PartId))
            .ToDictionaryAsync(sp => sp.PartId, sp => new OfferFacts(sp.Id, sp.PartId, sp.Moq, sp.PackSize, sp.IsArchived), cancellationToken).ConfigureAwait(false);
        var offerIds = offers.Values.Select(o => o.Id).ToList();
        var prices = (await db.Set<SupplierPrice>().AsNoTracking().Where(p => offerIds.Contains(p.SupplierPartId) && p.ValidFrom <= today)
                .ToListAsync(cancellationToken).ConfigureAwait(false))
            .GroupBy(p => p.SupplierPartId)
            .ToDictionary(g => g.Key, g => g.MaxBy(p => p.ValidFrom)!)
            .ToDictionary(e => e.Key, e => new PriceFacts(e.Value.UnitPrice, e.Value.CurrencyCode));

        return OrderLineRules.Decide(order, [.. lines.Select(l => new RequestedLine(l.PartId, l.Quantity))], parts, offers, prices, today);
    }
}

/// <summary>The rules of the purchase-order list query: paging bounds and a known status (pure, PR 7o2).</summary>
internal static class PurchaseOrderListFilter
{
    /// <summary>The status to filter by (none if empty), or the error of a bad page or status.</summary>
    public static Result<PoStatus?> Parse(string? status, int page, int pageSize)
    {
        if (page < 1 || pageSize is < 1 or > CatalogLimits.MaxPageSize)
        {
            return CatalogErrors.InvalidPaging;
        }

        if (string.IsNullOrEmpty(status))
        {
            return (PoStatus?)null;
        }

        return PurchaseOrderStatusNames.Parse(status) is { } parsed ? parsed : PurchaseOrderStatusNames.InvalidStatus;
    }
}

/// <summary>How an order reads in lists: the API's status spelling and the words of its release (pure, PR 7o2).</summary>
internal static class PurchaseOrderSummaries
{
    public static PurchaseOrderSummary Of(PurchaseOrder o, string supplierCode, string supplierName, string warehouseCode, uint version)
    {
        ArgumentNullException.ThrowIfNull(o);
        return new PurchaseOrderSummary(
            o.Id, o.Number, o.SupplierId, supplierCode, supplierName, o.WarehouseId, warehouseCode,
            PurchaseOrderStatusNames.Of(o.Status), o.IsUrgent, o.CurrencyCode, o.TotalAmount, o.ExpectedArrivalDate, o.CreatedAt,
            o.SubmittedAt, o.ApprovalRequired, o.ReleaseKind, o.ReleasedAt, OrderReleases.Note(o.ReleaseKind, o.CurrencyCode),
            Versions.Format(version));
    }
}

/// <summary>
/// Loads what the step decisions need about an order: its row with the version, the brands of its lines by id (part copy,
/// brand copy; a brand not copied yet counts as -1, which no one manages, as in the database) and whether anything was
/// received. The user's side comes from the request (permissions and brands, as the session context carries them).
/// </summary>
internal static class OrderFactsLoader
{
    public static async Task<(PurchaseOrder Order, uint Version, OrderFacts Facts)?> LoadAsync(ProcurementDbContext db, long id, CancellationToken cancellationToken)
    {
        var row = await db.Set<PurchaseOrder>().AsNoTracking().Where(o => o.Id == id)
            .Select(o => new { Order = o, Version = EF.Property<uint>(o, "xmin") }).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            return null;
        }

        var lines = await db.Set<PurchaseOrderLine>().AsNoTracking().Where(l => l.PurchaseOrderId == id)
            .Select(l => new { l.PartId, l.ReceivedQty }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var partIds = lines.Select(l => l.PartId).ToList();
        var brands = await (from p in db.Set<PartSnapshot>().AsNoTracking().Where(p => partIds.Contains(p.PartId))
                            join b in db.Set<BrandSnapshot>() on p.BrandCode equals b.Code
                            select new { p.PartId, b.BrandId })
            .ToDictionaryAsync(b => b.PartId, b => b.BrandId, cancellationToken).ConfigureAwait(false);
        var brandIds = OrderBrands.Of(partIds, brands);
        var facts = new OrderFacts(row.Order.Status, row.Order.ApprovalRequired, row.Order.CreatedBy, lines.Exists(l => l.ReceivedQty > 0), brandIds);
        return (row.Order, row.Version, facts);
    }

    public static ActorFacts Actor(ICurrentUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return new ActorFacts(user.UserId ?? Guid.Empty, user.Permissions.ToHashSet(StringComparer.Ordinal), user.BrandIds.ToHashSet());
    }
}

/// <summary>Reads purchase orders with their supplier, hub and part copies, filtering and ordering before projecting.</summary>
internal sealed class PurchaseOrderReader(ProcurementDbContext db, ICurrentUser user, TimeProvider clock)
    : IQueryHandler<GetPurchaseOrderQuery, PurchaseOrderDetails>,
      IQueryHandler<ListPurchaseOrdersQuery, PagedResponse<PurchaseOrderSummary>>
{
    public async Task<Result<PurchaseOrderDetails>> Handle(GetPurchaseOrderQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await ReadAsync(query.Id, cancellationToken).ConfigureAwait(false) is { } details ? details : OrderErrors.NotFound;
    }

    public async Task<Result<PagedResponse<PurchaseOrderSummary>>> Handle(ListPurchaseOrdersQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var filter = PurchaseOrderListFilter.Parse(query.Status, query.Page, query.PageSize);
        if (filter.IsFailure)
        {
            return filter.Error;
        }

        var status = filter.Value;
        var orders = db.Set<PurchaseOrder>().AsNoTracking()
            .Where(o => status == null || o.Status == status)
            .Where(o => query.SupplierId == null || o.SupplierId == query.SupplierId)
            .Where(o => query.WarehouseId == null || o.WarehouseId == query.WarehouseId);
        var total = await orders.CountAsync(cancellationToken).ConfigureAwait(false);
        var page = await Rows(orders.OrderByDescending(o => o.CreatedAt).ThenByDescending(o => o.Id)
                .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new PagedResponse<PurchaseOrderSummary>([.. page.Select(Summary)], query.Page, query.PageSize, total);
    }

    public async Task<PurchaseOrderDetails?> ReadAsync(long id, CancellationToken cancellationToken)
    {
        var row = await Rows(db.Set<PurchaseOrder>().AsNoTracking().Where(o => o.Id == id)).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (row is null)
        {
            return null;
        }

        var lines = await (from l in db.Set<PurchaseOrderLine>().AsNoTracking().Where(l => l.PurchaseOrderId == id).OrderBy(l => l.Id)
                           join p in db.Set<PartSnapshot>() on l.PartId equals p.PartId into parts
                           from p in parts.DefaultIfEmpty()
                           select new PurchaseOrderLineResponse(
                               l.Id, l.PartId, p == null ? string.Empty : p.BrandCode, p == null ? l.PartId.ToString(System.Globalization.CultureInfo.InvariantCulture) : p.OemPartNumber,
                               p == null ? string.Empty : p.Description, l.Quantity, l.UnitPrice, l.LineAmount ?? 0, l.ReceivedQty))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var facts = await OrderFactsLoader.LoadAsync(db, id, cancellationToken).ConfigureAwait(false);
        var actor = OrderFactsLoader.Actor(user);
        var allowed = facts is { } f ? OrderDecisions.Allowed(f.Facts, actor, row.Order.Number) : [];
        var approveBlockedBy = facts is { } g ? OrderDecisions.ApproveBlockedBy(g.Facts, actor, row.Order.Number) : null;
        IReadOnlyList<PurchaseOrderPriceChange> changes = [];
        if (row.Order.Status is PoStatus.Draft or PoStatus.PendingApproval)
        {
            // ADR 0030 amendment 1: before release, the approver sees both prices when a different price has taken effect.
            var current = await CurrentPricesAsync(row.Order.SupplierId, [.. lines.Select(l => l.PartId)], cancellationToken).ConfigureAwait(false);
            changes = [.. LinePriceChanges.Find(lines.Select(l => (l.PartId, l.UnitPrice)), current, row.Order.CurrencyCode)
                .Select(c => new PurchaseOrderPriceChange(c.PartId, lines.First(l => l.PartId == c.PartId).OemPartNumber, c.LinePrice, c.CurrentPrice))];
        }

        return new PurchaseOrderDetails(Summary(row), row.Order.UrgentReason, lines, allowed, changes, approveBlockedBy);
    }

    /// <summary>The supplier's price in effect today for each part, by part.</summary>
    internal async Task<IReadOnlyDictionary<long, PriceFacts>> CurrentPricesAsync(int supplierId, IReadOnlyCollection<long> partIds, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var rows = await (from sp in db.Set<SupplierPart>().AsNoTracking().Where(sp => sp.SupplierId == supplierId && partIds.Contains(sp.PartId))
                          join pr in db.Set<SupplierPrice>().AsNoTracking().Where(p => p.ValidFrom <= today) on sp.Id equals pr.SupplierPartId
                          select new { sp.PartId, pr.ValidFrom, pr.UnitPrice, pr.CurrencyCode })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return rows.GroupBy(r => r.PartId).ToDictionary(g => g.Key, g => g.MaxBy(r => r.ValidFrom)!)
            .ToDictionary(e => e.Key, e => new PriceFacts(e.Value.UnitPrice, e.Value.CurrencyCode));
    }

    private IQueryable<OrderRow> Rows(IQueryable<PurchaseOrder> orders) =>
        from o in orders
        join s in db.Set<Supplier>() on o.SupplierId equals s.Id
        join w in db.Set<WarehouseSnapshot>() on o.WarehouseId equals w.WarehouseId into hubs
        from w in hubs.DefaultIfEmpty()
        select new OrderRow(o, s.Code, s.Name, w == null ? string.Empty : w.Code, EF.Property<uint>(o, "xmin"));

    private static PurchaseOrderSummary Summary(OrderRow row) =>
        PurchaseOrderSummaries.Of(row.Order, row.SupplierCode, row.SupplierName, row.WarehouseCode, row.Version);

    private sealed record OrderRow(PurchaseOrder Order, string SupplierCode, string SupplierName, string WarehouseCode, uint Version);
}

/// <summary>The API spelling of <see cref="PoStatus"/> (<see cref="PurchaseOrderStatuses"/>).</summary>
internal static class PurchaseOrderStatusNames
{
    public static readonly Error InvalidStatus = Error.Validation(
        "Procurement.InvalidStatus", $"The status is one of: {string.Join(", ", PurchaseOrderStatuses.All)}.");

    public static string Of(PoStatus status) => status switch
    {
        PoStatus.Draft => PurchaseOrderStatuses.Draft,
        PoStatus.PendingApproval => PurchaseOrderStatuses.PendingApproval,
        PoStatus.Approved => PurchaseOrderStatuses.Approved,
        PoStatus.Exported => PurchaseOrderStatuses.Exported,
        PoStatus.PartiallyReceived => PurchaseOrderStatuses.PartiallyReceived,
        PoStatus.Received => PurchaseOrderStatuses.Received,
        _ => PurchaseOrderStatuses.Cancelled,
    };

    public static PoStatus? Parse(string status) =>
        Enum.GetValues<PoStatus>().Cast<PoStatus?>().FirstOrDefault(s => string.Equals(Of(s!.Value), status, StringComparison.Ordinal));
}

/// <summary>The purchase-order endpoints of PR 7o1b under <c>/api/v1/procurement/purchase-orders</c>.</summary>
internal static class PurchaseOrderEndpoints
{
    private const string LineRules =
        " Each line names a part the supplier offers (422 SS401), active in the catalogue and by an active part supplier (422 SS500), "
        + "with a quantity of at least the supplier's minimum and a whole number of packs (422 SS400, naming the nearest valid "
        + "quantity), priced from the supplier's price list in the order's currency on the order date (422 SS402). A line's "
        + "price is fixed when it is created and never refreshed silently (ADR 0030); a part already on the order keeps it. "
        + "The database repeats every rule (trg_po_line_validate).";

    private static readonly PurchaseOrderSummary ExampleSummary = new(
        3108, "PO-2026-000412", 7, "JD-PD", "John Deere Parts Distribution", 1, "VLN", PurchaseOrderStatuses.Approved, false, "EUR", 1840.00m,
        new DateOnly(2026, 12, 14), new DateTimeOffset(2026, 11, 30, 9, 12, 0, TimeSpan.Zero), new DateTimeOffset(2026, 11, 30, 9, 20, 0, TimeSpan.Zero),
        false, ReleaseKinds.AutoBelowThreshold, new DateTimeOffset(2026, 11, 30, 9, 20, 0, TimeSpan.Zero), "Released automatically: below the EUR threshold");

    /// <summary>A released order with one line; the steps of PR 7o2 return the same shape.</summary>
    internal static readonly PurchaseOrderDetails Example = new(
        ExampleSummary, null, [new PurchaseOrderLineResponse(9021, 1042, "JD", "RE504836", "Engine oil filter", 40, 46.00m, 1840.00m, 0)]);

    /// <summary>An order above the threshold, read by its author: no approve, and the four-eyes sentence says why (PR 7r1).</summary>
    private static readonly PurchaseOrderDetails AuthorsPendingExample = Example with
    {
        Order = ExampleSummary with
        {
            Status = PurchaseOrderStatuses.PendingApproval,
            TotalAmount = 6440.00m,
            ApprovalRequired = true,
            ReleaseKind = null,
            ReleasedAt = null,
            ReleaseNote = null,
            ExpectedArrivalDate = null,
        },
        Lines = [new PurchaseOrderLineResponse(9021, 1042, "JD", "RE504836", "Engine oil filter", 140, 46.00m, 6440.00m, 0)],
        AllowedActions = [PurchaseOrderActions.Cancel],
        PriceChanges = [new PurchaseOrderPriceChange(1042, "RE504836", 46.00m, 47.50m)],
        ApproveBlockedBy = OrderDecisions.FourEyes("PO-2026-000412").Description,
    };

    public static void Map(IEndpointRouteBuilder v1)
    {
        v1.MapGet("/purchase-orders", async (
                [Description("One of draft, pendingApproval, approved, exported, partiallyReceived, received, cancelled.")] string? status,
                [Description("Only this supplier's orders.")] int? supplierId,
                [Description("Only orders to this hub.")] short? warehouseId,
                [Description("Page, from 1.")] int? page,
                [Description("Orders per page, 1 to 100 (default 20).")] int? pageSize,
                IQueryHandler<ListPurchaseOrdersQuery, PagedResponse<PurchaseOrderSummary>> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new ListPurchaseOrdersQuery(status, supplierId, warehouseId, page ?? 1, pageSize ?? 20), cancellationToken)
                    .ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Procurement.PurchaseOrder.View)
            .WithTags("Purchase orders")
            .WithName("ListPurchaseOrders")
            .WithSummary("Lists purchase orders, newest first.")
            .WithDescription(
                "Each with its supplier, hub, total and release: approvalRequired is decided and stored at submit, releaseKind says "
                + "whether the order was released automatically at or below its currency's threshold (no approval took place) or "
                + "approved, and releaseNote words it (STAGE_7_PLAN 14.12). Permission Procurement.PurchaseOrder.View (every role).")
            .Produces<PagedResponse<PurchaseOrderSummary>>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithResponseExample(StatusCodes.Status200OK, new PagedResponse<PurchaseOrderSummary>([ExampleSummary], 1, 20, 1))
            .WithResponseExample(StatusCodes.Status400BadRequest, OpenApiConventions.Problem(PurchaseOrderStatusNames.InvalidStatus));

        v1.MapGet("/purchase-orders/{id:long}", async (
                [Description("Purchase order id.")] long id,
                IQueryHandler<GetPurchaseOrderQuery, PurchaseOrderDetails> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new GetPurchaseOrderQuery(id), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Procurement.PurchaseOrder.View)
            .WithTags("Purchase orders")
            .WithName("GetPurchaseOrder")
            .WithSummary("Reads a purchase order with its lines.")
            .WithDescription(
                "Its release as in the list, and the lines with the prices fixed at their creation. For the current user: "
                + "allowedActions (the screen offers exactly these), priceChanges (both prices, before release) and approveBlockedBy, "
                + "the reason approve is not offered on an order waiting for approval: the four-eyes sentence (SS301) for its author, "
                + "or the brand-scope sentence for an approver whose brands do not cover every line. Permission Procurement.PurchaseOrder.View.")
            .Produces<PurchaseOrderDetails>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithResponseExample(StatusCodes.Status200OK, AuthorsPendingExample)
            .WithResponseExample(StatusCodes.Status404NotFound, OpenApiConventions.Problem(OrderErrors.NotFound));

        v1.MapGet("/suppliers/{id:int}/orderable-parts", async (
                [Description("Supplier id.")] int id,
                IQueryHandler<ListOrderablePartsQuery, IReadOnlyList<OrderablePart>> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new ListOrderablePartsQuery(id), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Procurement.PurchaseOrder.Create)
            .WithTags("Purchase orders")
            .WithName("ListOrderableParts")
            .WithSummary("Lists the parts a new line of the supplier's purchase orders accepts today.")
            .WithDescription(
                "The order editor's part picker (PR 7r2, STAGE_7_PLAN 14.11 item 2: a picker never offers what the server refuses): "
                + "parts active in the catalogue, offered by an active part supplier, with a price in effect today in the supplier's "
                + "currency, which is the order's; the same rules a new line meets (OrderLineRules), by brand and OEM number. Each "
                + "carries the price a new line gets, the minimum quantity and the pack size; any quantity at or above the minimum "
                + "that is a whole number of packs is accepted (422 SS400 otherwise). Permission Procurement.PurchaseOrder.Create.")
            .Produces<IReadOnlyList<OrderablePart>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithResponseExample(StatusCodes.Status200OK, new[] { new OrderablePart(1042, "JD", "RE504836", "Engine oil filter", "JD-OF-836", 10, 5, 46.00m, "EUR", 14, true) })
            .WithResponseExample(StatusCodes.Status404NotFound, OpenApiConventions.Problem(Features.PartSuppliers.PartSupplierErrors.SupplierNotFound));

        v1.MapPost("/purchase-orders", async (
                CreatePurchaseOrderRequest request, ICommandHandler<CreatePurchaseOrderCommand, PurchaseOrderDetails> handler, CancellationToken cancellationToken) =>
            {
                var result = await handler.Handle(new CreatePurchaseOrderCommand(request), cancellationToken).ConfigureAwait(false);
                return result.IsSuccess
                    ? Results.Created($"/api/v1/procurement/purchase-orders/{result.Value.Order.Id}", result.Value)
                    : result.Error.ToProblem();
            })
            .RequireAuthorization(Permissions.Procurement.PurchaseOrder.Create)
            .WithTags("Purchase orders")
            .WithName("CreatePurchaseOrder")
            .WithSummary("Creates a draft purchase order.")
            .WithDescription(
                "A draft for an active supplier and an active receiving hub (422 SS500 naming the archived one; an unknown supplier is "
                + "422 Procurement.UnknownSupplier); its currency is the supplier's. An urgent order (US16) needs a reason. Lines are "
                + "optional." + LineRules + " Returns 201 with the order and its Location. Permission Procurement.PurchaseOrder.Create.")
            .Accepts<CreatePurchaseOrderRequest>("application/json")
            .Produces<PurchaseOrderDetails>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithRequestExample(new CreatePurchaseOrderRequest(7, 1, false, null, [new PurchaseOrderLineRequest(1042, 40)]))
            .WithResponseExample(StatusCodes.Status201Created, Example with { Order = ExampleSummary with { Status = PurchaseOrderStatuses.Draft, ApprovalRequired = null, ReleaseKind = null, ReleasedAt = null, ReleaseNote = null, SubmittedAt = null, ExpectedArrivalDate = null } })
            .WithResponseExample(StatusCodes.Status400BadRequest, OpenApiConventions.ValidationProblem("UrgentReason", "An urgent order needs a reason (US16)."))
            .WithResponseExample(StatusCodes.Status422UnprocessableEntity, OpenApiConventions.Problem(
                OrderQuantityTerms.CheckQuantity("RE504836", 7, 20, 20) ?? PurchaseOrder.InvalidQuantity));

        v1.MapPut("/purchase-orders/{id:long}/lines", async (
                [Description("Purchase order id.")] long id,
                ReplacePurchaseOrderLinesRequest request,
                ICommandHandler<ReplacePurchaseOrderLinesCommand, PurchaseOrderDetails> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new ReplacePurchaseOrderLinesCommand(id, request), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Procurement.PurchaseOrder.Create)
            .WithTags("Purchase orders")
            .WithName("ReplacePurchaseOrderLines")
            .WithSummary("Sets the lines of a draft purchase order.")
            .WithDescription(
                "The body is the whole set of lines from now on: a part no longer listed is removed, a part already on the order "
                + "changes only its quantity and keeps its price, a new part is priced now. Only a draft changes (409 SS300)."
                + LineRules + " Permission Procurement.PurchaseOrder.Create.")
            .Accepts<ReplacePurchaseOrderLinesRequest>("application/json")
            .Produces<PurchaseOrderDetails>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithRequestExample(new ReplacePurchaseOrderLinesRequest([new PurchaseOrderLineRequest(1042, 60)]))
            .WithResponseExample(StatusCodes.Status200OK, Example)
            .WithResponseExample(StatusCodes.Status404NotFound, OpenApiConventions.Problem(OrderErrors.NotFound))
            .WithResponseExample(StatusCodes.Status409Conflict, OpenApiConventions.Problem(OrderErrors.NotDraft(PoStatus.PendingApproval)))
            .WithResponseExample(StatusCodes.Status422UnprocessableEntity, OpenApiConventions.Problem(OrderErrors.NotOffered("CP-4821")));

        v1.MapPost("/purchase-orders/{id:long}/submit", async (
                [Description("Purchase order id.")] long id,
                ICommandHandler<SubmitPurchaseOrderCommand, PurchaseOrderDetails> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new SubmitPurchaseOrderCommand(id), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Procurement.PurchaseOrder.Create)
            .WithTags("Purchase orders")
            .WithName("SubmitPurchaseOrder")
            .WithSummary("Submits a draft purchase order.")
            .WithDescription(
                "Decides and stores whether the order needs approval (STAGE_7_PLAN 14.12): above its currency's threshold, or in a "
                + "currency without one, it waits for approval (pendingApproval, approvalRequired true). At or below the threshold it "
                + "is released at once (approved, releaseKind AUTO_BELOW_THRESHOLD): a release is not an approval, so no approver is "
                + "recorded. A later threshold change never affects a submitted order. Only a draft with lines can be submitted "
                + "(409 SS300; 400 Procurement.NoLines). Permission Procurement.PurchaseOrder.Create.")
            .Produces<PurchaseOrderDetails>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithResponseExample(StatusCodes.Status200OK, Example)
            .WithResponseExample(StatusCodes.Status400BadRequest, OpenApiConventions.Problem(PurchaseOrder.NoLines))
            .WithResponseExample(StatusCodes.Status404NotFound, OpenApiConventions.Problem(OrderErrors.NotFound))
            .WithResponseExample(StatusCodes.Status409Conflict, OpenApiConventions.Problem(OrderErrors.NotDraft(PoStatus.Approved)));
    }
}

/// <summary>Reads the order as the step left it and queues the event that step writes, if any (PR 7p1).</summary>
internal static class PurchaseOrderEventQueue
{
    public static async Task QueueAsync(
        ProcurementDbContext db, IUnitOfWork unitOfWork, long id, PoStatus before, Guid actorId, DateTimeOffset at, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(unitOfWork);
        var after = await db.Set<PurchaseOrder>().AsNoTracking().Include(o => o.Lines).SingleAsync(o => o.Id == id, cancellationToken).ConfigureAwait(false);
        if (PurchaseOrderEvents.After(before, after, actorId, at) is { } integrationEvent)
        {
            unitOfWork.AddIntegrationEvent(integrationEvent);
        }
    }
}
