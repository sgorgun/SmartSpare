namespace SmartSpare.Modules.Fleet.Domain.ServiceOrders;

/// <summary>
/// How much of a service order line the maintenance plan's kit prescribes (ADR 0034 amendment, STAGE_8_PLAN 14.2): the
/// forecast leaves exactly that part out of the statistical series, because the maintenance projection already counts it,
/// and keeps repairs and parts added beyond the kit.
/// <list type="bullet">
/// <item>A repair order (no plan) prescribes nothing: every line counts as repair demand.</item>
/// <item>A planned order prescribes, per line, at most the kit's quantity of that part; a line above it, or a part the kit
/// does not hold, is the rest.</item>
/// <item>Of a line's open quantity, the planned part is what is left of the planned total after the quantity already
/// issued, which counts as planned first (Inventory splits an issue the same way).</item>
/// </list>
/// </summary>
internal static class PlannedKitShare
{
    /// <summary>The planned part of the open quantity of every line of <paramref name="order"/>, by line id.</summary>
    /// <param name="order">The service order.</param>
    /// <param name="planKit">The kit of the order's maintenance plan: quantity by part id (ignored for a repair order).</param>
    public static IReadOnlyDictionary<long, decimal> OfOpenQuantities(ServiceOrder order, IReadOnlyDictionary<long, decimal> planKit)
    {
        ArgumentNullException.ThrowIfNull(order);
        ArgumentNullException.ThrowIfNull(planKit);
        return order.Lines.ToDictionary(l => l.Id, l => OfOpenQuantity(order.IsPlanned, l.QtyRequired, l.QtyIssued, planKit.GetValueOrDefault(l.PartId)));
    }

    /// <summary>The planned part of one line's open quantity (<paramref name="required"/> − <paramref name="issued"/>).</summary>
    public static decimal OfOpenQuantity(bool isPlanned, decimal required, decimal issued, decimal kitQuantity)
    {
        var open = Math.Max(0, required - issued);
        if (!isPlanned || kitQuantity <= 0 || open == 0)
        {
            return 0;
        }

        var plannedTotal = Math.Min(required, kitQuantity);
        return Math.Clamp(plannedTotal - issued, 0, open);
    }
}
