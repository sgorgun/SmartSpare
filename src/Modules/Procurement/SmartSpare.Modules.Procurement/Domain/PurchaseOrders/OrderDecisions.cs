using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Procurement.Domain.PurchaseOrders;

/// <summary>The actions of a purchase order, as the API spells them in <c>allowedActions</c>.</summary>
internal static class OrderActions
{
    public const string EditLines = "editLines";
    public const string RefreshPrices = "refreshPrices";
    public const string Submit = "submit";
    public const string Approve = "approve";
    public const string ReturnToDraft = "returnToDraft";
    public const string Export = "export";
    public const string Cancel = "cancel";

    /// <summary>
    /// The step a saved action records in <c>smartspare.procurement.purchase_orders</c> (7v): the past tense of the step
    /// after submit, and the submit itself as released when the order needs no approval.
    /// </summary>
    public static string MetricStep(string action, bool releasedAtSubmit = false) => action switch
    {
        Submit => releasedAtSubmit ? "released" : "submitted",
        Approve => "approved",
        ReturnToDraft => "returned_to_draft",
        Export => "exported",
        Cancel => "cancelled",
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Not a step of a purchase order."),
    };
}

/// <summary>What the decisions need to know about an order.</summary>
internal sealed record OrderFacts(PoStatus Status, bool? ApprovalRequired, Guid CreatedBy, bool HasReceipts, IReadOnlySet<short> BrandIds);

/// <summary>What the decisions need to know about the user: the permissions and brands of the request.</summary>
internal sealed record ActorFacts(Guid UserId, IReadOnlySet<string> Permissions, IReadOnlySet<short> BrandIds)
{
    public bool Holds(string permission) => Permissions.Contains(permission);
}

/// <summary>
/// The rules of the purchase-order steps (STAGE_7_PLAN 5.1 and 14.12, PR 7o2) as pure decisions. The SQL functions repeat
/// each one (<c>approve_purchase_order</c>, <c>return_purchase_order_to_draft</c>, <c>cancel_purchase_order</c>, the
/// status guard, <c>util.require_brand_scope</c>), with the same words.
/// </summary>
internal static class OrderDecisions
{
    public const string CreatePermission = "Procurement.PurchaseOrder.Create";
    public const string ApprovePermission = "Procurement.PurchaseOrder.Approve";
    public const string ApproveAnyBrandPermission = "Procurement.PurchaseOrder.ApproveAnyBrand";
    public const string CancelPermission = "Procurement.PurchaseOrder.Cancel";
    public const string CancelAnyBrandPermission = "Procurement.PurchaseOrder.CancelAnyBrand";

    public static readonly Error OutOfBrandScope = Error.Forbidden(
        "Procurement.OutOfBrandScope", "Every part of the purchase order must belong to one of your brands.");

    public static readonly Error NotAllowed = Error.Forbidden("Procurement.ActionNotAllowed", "You may not take this step on this purchase order.");

    public static readonly Error VersionRequired = Error.Validation(
        "Procurement.VersionRequired", "Send the version of the purchase order you read as If-Match, so a concurrent change is not overwritten.");

    public static readonly Error ChangedMeanwhile = Error.Conflict(
        "Database.ConcurrencyConflict", "The record was changed by someone else. Reload it and try again.");

    /// <summary>
    /// The audit reason of the refresh-prices step (PR 7r1): the step has no reason of its own to ask for, so the audit
    /// trail names the step, and the order's history can tell a refresh from an edit of the lines.
    /// </summary>
    public const string RefreshPricesReason = "Prices refreshed to the supplier's current prices";

    public static readonly Error ReasonRequired = Error.Validation(
        "Procurement.ReasonRequired", "Give a reason of at most 300 characters.");

    public static readonly Error HasReceipts = Error.Conflict(
        "SS300", "A purchase order with received goods cannot be returned to draft.");

    /// <summary>SS301: the author never approves the own order, the Superadministrator included (14.12 item 4).</summary>
    public static Error FourEyes(string number) => Error.Forbidden(
        "SS301", $"Four-eyes rule: purchase order {number} must be approved by someone other than its author.");

    /// <summary>SS300: the order is not waiting for approval (the database answers the same).</summary>
    public static Error NotPendingApproval(string number, PoStatus status) => Error.Conflict(
        "SS300", $"Purchase order {number} is {OrderErrors.StatusText(status)}, expected pending approval");

    /// <summary>
    /// The brand scope (#53, as <c>util.require_brand_scope</c>): the "any brand" permission passes every order; otherwise
    /// the order needs lines and every line's brand must be the user's.
    /// </summary>
    public static bool InBrandScope(ActorFacts actor, string anyBrandPermission, IReadOnlySet<short> orderBrands)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(orderBrands);
        return actor.Holds(anyBrandPermission) || (orderBrands.Count > 0 && orderBrands.IsSubsetOf(actor.BrandIds));
    }

    /// <summary>The If-Match rule: a step needs the version read, and the version must still be the current one.</summary>
    public static Error? CheckVersion(uint? ifMatch, uint current) => ifMatch switch
    {
        null => VersionRequired,
        { } version when version != current => ChangedMeanwhile,
        _ => null,
    };

    /// <summary>
    /// Approving (14.12 items 3, 4 and 6): the approve permission, the brand scope over every line, an order that waits
    /// for approval, and never its author.
    /// </summary>
    public static Error? CheckApprove(OrderFacts order, ActorFacts actor, string number)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(actor);
        if (!actor.Holds(ApprovePermission))
        {
            return NotAllowed;
        }

        if (!InBrandScope(actor, ApproveAnyBrandPermission, order.BrandIds))
        {
            return OutOfBrandScope;
        }

        if (order.Status != PoStatus.PendingApproval || order.ApprovalRequired != true)
        {
            return NotPendingApproval(number, order.Status);
        }

        return order.CreatedBy == actor.UserId ? FourEyes(number) : null;
    }

    /// <summary>
    /// Why "Approve" is not offered on an order waiting for approval (<c>approveBlockedBy</c>, PR 7r1), in the words of the
    /// refusal the step would get: the four-eyes sentence (SS301) for the author, whatever their permissions, because no
    /// right lets an author approve; the brand-scope sentence for an approver whose brands do not cover every line. Null
    /// when the order does not wait for approval, when the user may approve it, or when the user is no approver at all.
    /// </summary>
    public static string? ApproveBlockedBy(OrderFacts order, ActorFacts actor, string number)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(actor);
        if (order.Status != PoStatus.PendingApproval || order.ApprovalRequired != true)
        {
            return null;
        }

        if (order.CreatedBy == actor.UserId)
        {
            return FourEyes(number).Description;
        }

        return actor.Holds(ApprovePermission) && !InBrandScope(actor, ApproveAnyBrandPermission, order.BrandIds)
            ? OutOfBrandScope.Description
            : null;
    }

    /// <summary>Returning to draft (14.12 item 5): an approver within scope, from pending approval or approved before export.</summary>
    public static Error? CheckReturnToDraft(OrderFacts order, ActorFacts actor)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(actor);
        if (!actor.Holds(ApprovePermission))
        {
            return NotAllowed;
        }

        if (!InBrandScope(actor, ApproveAnyBrandPermission, order.BrandIds))
        {
            return OutOfBrandScope;
        }

        // 14.14 item 4: received goods are never undone, whatever the status says.
        if (order.HasReceipts)
        {
            return HasReceipts;
        }

        return order.Status is PoStatus.PendingApproval or PoStatus.Approved ? null : OrderErrors.NotDraft(order.Status) with
        {
            Description = $"A purchase order that is {OrderErrors.StatusText(order.Status)} cannot be returned to draft.",
        };
    }

    /// <summary>Cancelling: the cancel permission within scope, an open order, and nothing received yet.</summary>
    public static Error? CheckCancel(OrderFacts order, ActorFacts actor)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(actor);
        if (!actor.Holds(CancelPermission))
        {
            return NotAllowed;
        }

        if (!InBrandScope(actor, CancelAnyBrandPermission, order.BrandIds))
        {
            return OutOfBrandScope;
        }

        // 14.14 item 4: cancelling a partially received order closes the remaining quantities; what was received stays.
        return order.Status is PoStatus.Draft or PoStatus.PendingApproval or PoStatus.Approved or PoStatus.Exported or PoStatus.PartiallyReceived
            ? null
            : Error.Conflict("SS300", $"A purchase order that is {OrderErrors.StatusText(order.Status)} cannot be cancelled.");
    }

    /// <summary>Exporting (sent to the supplier): a buyer, and a released order not exported yet.</summary>
    public static Error? CheckExport(OrderFacts order, ActorFacts actor)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(actor);
        if (!actor.Holds(CreatePermission))
        {
            return NotAllowed;
        }

        return order.Status == PoStatus.Approved
            ? null
            : Error.Conflict("SS300", $"A purchase order that is {OrderErrors.StatusText(order.Status)} cannot be exported; only a released one can.");
    }

    /// <summary>The steps the user may take now; the screen offers exactly these (<c>allowedActions</c>).</summary>
    public static IReadOnlyList<string> Allowed(OrderFacts order, ActorFacts actor, string number)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(actor);
        var actions = new List<string>();
        if (order.Status == PoStatus.Draft && actor.Holds(CreatePermission))
        {
            actions.AddRange([OrderActions.EditLines, OrderActions.RefreshPrices, OrderActions.Submit]);
        }

        if (CheckApprove(order, actor, number) is null)
        {
            actions.Add(OrderActions.Approve);
        }

        if (CheckReturnToDraft(order, actor) is null)
        {
            actions.Add(OrderActions.ReturnToDraft);
        }

        if (CheckExport(order, actor) is null)
        {
            actions.Add(OrderActions.Export);
        }

        if (CheckCancel(order, actor) is null)
        {
            actions.Add(OrderActions.Cancel);
        }

        return actions;
    }

    /// <summary>A reason (return to draft, cancel): 1 to 300 characters, trimmed.</summary>
    /// <summary>
    /// A step after submit, decided in the order of the endpoint (PR 7o2): the version read (If-Match), a reason where the
    /// step records one (return to draft, cancel), then the step's own check. Returns the trimmed reason (empty for a step
    /// without one); the handler then calls the step's SQL function, which checks the same again.
    /// </summary>
    public static Result<string> Step(string step, OrderFacts order, ActorFacts actor, string number, uint? ifMatch, uint version, string? reason)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (CheckVersion(ifMatch, version) is { } stale)
        {
            return stale;
        }

        var why = step is OrderActions.ReturnToDraft or OrderActions.Cancel ? Reason(reason) : Result.Success(string.Empty);
        if (why.IsFailure)
        {
            return why.Error;
        }

        var refused = step switch
        {
            OrderActions.Approve => CheckApprove(order, actor, number),
            OrderActions.ReturnToDraft => CheckReturnToDraft(order, actor),
            OrderActions.Export => CheckExport(order, actor),
            OrderActions.Cancel => CheckCancel(order, actor),
            _ => throw new ArgumentOutOfRangeException(nameof(step), step, "Not a step after submit."),
        };
        return refused is null ? why.Value : refused;
    }

    public static Result<string> Reason(string? reason)
    {
        var trimmed = reason?.Trim();
        return trimmed is { Length: > 0 and <= PurchaseOrder.MaxReasonLength } ? trimmed : ReasonRequired;
    }
}

/// <summary>A line whose price differs from the supplier's price now in effect (ADR 0030 amendment 1).</summary>
internal sealed record PriceChange(long PartId, decimal LinePrice, decimal CurrentPrice);

/// <summary>
/// Prices of lines are fixed at creation and never refreshed silently (ADR 0030 amendment 1): the approver sees both prices
/// when a different price has taken effect, and only the audited "refresh prices" step of a draft re-prices the lines.
/// </summary>
internal static class LinePriceChanges
{
    /// <summary>
    /// The prices a refresh may apply: only those in the order's currency (no FX), by part. A part priced in another
    /// currency keeps its line price, and the line rules refuse it on the next change.
    /// </summary>
    public static IReadOnlyDictionary<long, decimal> InCurrency(IReadOnlyDictionary<long, PriceFacts> currentByPart, string orderCurrency)
    {
        ArgumentNullException.ThrowIfNull(currentByPart);
        return currentByPart.Where(p => p.Value.CurrencyCode == orderCurrency).ToDictionary(p => p.Key, p => p.Value.UnitPrice);
    }

    /// <summary>The lines whose current list price (in the order's currency) differs from the line's price.</summary>
    public static IReadOnlyList<PriceChange> Find(
        IEnumerable<(long PartId, decimal LinePrice)> lines, IReadOnlyDictionary<long, PriceFacts> currentByPart, string orderCurrency)
    {
        ArgumentNullException.ThrowIfNull(lines);
        ArgumentNullException.ThrowIfNull(currentByPart);
        return
        [
            .. lines
                .Where(l => currentByPart.TryGetValue(l.PartId, out var now) && now.CurrencyCode == orderCurrency && now.UnitPrice != l.LinePrice)
                .Select(l => new PriceChange(l.PartId, l.LinePrice, currentByPart[l.PartId].UnitPrice)),
        ];
    }
}

/// <summary>The brands of an order's lines by id, as <c>procurement.purchase_order_brand_ids</c> answers them.</summary>
internal static class OrderBrands
{
    /// <summary>The brand of every line's part; a part or brand not copied yet counts as -1, which no one manages (#53).</summary>
    public static IReadOnlySet<short> Of(IEnumerable<long> lineParts, IReadOnlyDictionary<long, short> brandByPart)
    {
        ArgumentNullException.ThrowIfNull(lineParts);
        ArgumentNullException.ThrowIfNull(brandByPart);
        return lineParts.Select(p => brandByPart.TryGetValue(p, out var brand) ? brand : NoBrand).ToHashSet();
    }

    public const short NoBrand = -1;
}
