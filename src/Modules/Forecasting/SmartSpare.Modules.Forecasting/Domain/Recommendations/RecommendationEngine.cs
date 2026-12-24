namespace SmartSpare.Modules.Forecasting.Domain.Recommendations;

/// <summary>
/// The NFR08 drivers of one hub × part over its cover period (STAGE_8_PLAN 5.2): (a) base demand over the review period, (b)
/// maintenance over review + lead time, (c) the lead-time buffer, (d) safety stock. Rounded to the stored three decimals, so
/// the net position computed from them is exactly the one the database's CHECK recomputes.
/// </summary>
internal sealed record Drivers(decimal BaseDemand, decimal Maintenance, decimal LeadTimeBuffer, decimal SafetyStock)
{
    public static readonly Drivers None = new(0, 0, 0, 0);

    /// <summary>a + b + c + d.</summary>
    public decimal Requirement => BaseDemand + Maintenance + LeadTimeBuffer + SafetyStock;

    public static Drivers Of(double baseDemand, double maintenance, double leadTimeBuffer, double safetyStock) =>
        new(Qty(baseDemand), Qty(maintenance), Qty(leadTimeBuffer), Qty(safetyStock));

    /// <summary>A quantity as stored: never negative, three decimals.</summary>
    public static decimal Qty(double value) => Math.Round((decimal)Math.Max(0, value), 3);
}

/// <summary>One part at one hub as of the run: stock available and in transit, the drivers and the planner's maximum.</summary>
internal sealed record HubPosition(short WarehouseId, long PartId, decimal Available, decimal InTransit, Drivers Drivers, decimal? MaxStock = null)
{
    /// <summary>available + in transit − (a + b + c + d); negative is a shortage.</summary>
    public decimal Net => Available + InTransit - Drivers.Requirement;

    /// <summary>What the hub can give without going below its own requirement: available − (a + b + c + d).</summary>
    public decimal Surplus => Available - Drivers.Requirement;
}

/// <summary>A hub's stock of a part as the recommendations read it: available, in transit and the planner's maximum.</summary>
internal sealed record HubStock(decimal Available, decimal InTransit, decimal? MaxStock = null);

/// <summary>A transport route from one hub to another (Forecasting's route copy).</summary>
internal sealed record TransferRoute(short FromWarehouseId, short ToWarehouseId, decimal TransitHours, decimal CostEur);

/// <summary>The primary supplier's terms for a part (Forecasting's supplier copy); the price in EUR where known.</summary>
internal sealed record SupplierTerms(int SupplierId, decimal? Moq, decimal? PackSize, decimal? UnitPriceEur);

internal enum ProposalKind
{
    Transfer,
    Purchase,
}

/// <summary>
/// One proposal (STAGE_8_PLAN 5.3): for the shortage hub, its position and drivers, the quantity, and either the donor with the
/// route or the supplier with its terms (no supplier: flagged and kept); the cost and, for a transfer, the purchase it saves.
/// </summary>
internal sealed record Proposal(
    ProposalKind Kind,
    HubPosition Position,
    decimal ShortageQty,
    decimal Quantity,
    short? DonorWarehouseId,
    TransferRoute? Route,
    SupplierTerms? Supplier,
    bool NoSupplier,
    decimal? EstimatedCostEur,
    decimal? AlternativeCostEur);

/// <summary>
/// The recommendation engine (STAGE_8_PLAN 5.3, US10, US13, UC01), pure. Per part:
/// <list type="number">
/// <item>a hub whose net position is below zero is short by ⌈−net⌉, the most short first;</item>
/// <item>donors are the other hubs with surplus (available above their own a + b + c + d) on a route of at most 24 hours; the
/// cheapest donor that covers the whole shortage gives it, else the largest gives what it can (whole units) and the next one
/// the rest; each donor's surplus shrinks as it gives;</item>
/// <item>what no donor covers is a purchase from the primary supplier, at least the MOQ and in whole packs; without a supplier
/// the proposal is flagged "no supplier" and kept;</item>
/// <item>a planner's maximum stock caps what a hub is sent (position + quantity never above it).</item>
/// </list>
/// A transfer's cost is the route's; its alternative is the purchase of the same quantity, where the price is known.
/// </summary>
internal static class RecommendationEngine
{
    /// <summary>
    /// The positions a run is judged on, in part and hub order. Only a part some hub plans for can be short; every hub with stock of
    /// such a part can give, and a hub with stock and no plan has no requirement.
    /// </summary>
    public static List<HubPosition> Positions(
        IReadOnlyDictionary<(short WarehouseId, long PartId), Drivers> drivers, IReadOnlyDictionary<(short WarehouseId, long PartId), HubStock> stock)
    {
        ArgumentNullException.ThrowIfNull(drivers);
        ArgumentNullException.ThrowIfNull(stock);
        var planned = drivers.Keys.Select(k => k.PartId).ToHashSet();
        return drivers.Keys.Concat(stock.Keys).Distinct().Where(k => planned.Contains(k.PartId)).OrderBy(k => k.PartId).ThenBy(k => k.WarehouseId)
            .Select(k =>
            {
                var s = stock.GetValueOrDefault(k);
                return new HubPosition(k.WarehouseId, k.PartId, Math.Max(0, s?.Available ?? 0), Math.Max(0, s?.InTransit ?? 0),
                    drivers.GetValueOrDefault(k) ?? Drivers.None, s?.MaxStock);
            })
            .ToList();
    }

    /// <summary>Only routes this fast are considered for a transfer (US10).</summary>
    public const decimal MaxTransitHours = 24m;

    public static List<Proposal> Propose(
        IReadOnlyList<HubPosition> positions, IReadOnlyList<TransferRoute> routes, IReadOnlyDictionary<long, SupplierTerms> suppliers)
    {
        ArgumentNullException.ThrowIfNull(positions);
        ArgumentNullException.ThrowIfNull(routes);
        ArgumentNullException.ThrowIfNull(suppliers);
        var proposals = new List<Proposal>();
        foreach (var part in positions.GroupBy(p => p.PartId).OrderBy(g => g.Key))
        {
            proposals.AddRange(ForPart(part.ToList(), routes, suppliers.GetValueOrDefault(part.Key)));
        }

        return proposals;
    }

    private static List<Proposal> ForPart(List<HubPosition> hubs, IReadOnlyList<TransferRoute> routes, SupplierTerms? supplier)
    {
        var proposals = new List<Proposal>();
        var surplus = hubs.ToDictionary(h => h.WarehouseId, h => Math.Floor(Math.Max(0, h.Surplus)));
        foreach (var hub in hubs.Where(h => h.Net < 0).OrderBy(h => h.Net).ThenBy(h => h.WarehouseId))
        {
            var shortage = Math.Ceiling(-hub.Net);
            var remaining = Cap(hub, shortage);
            if (remaining <= 0)
            {
                continue;
            }

            while (remaining > 0 && NextDonor(hub, remaining, surplus, routes) is { } donor)
            {
                var quantity = Math.Min(remaining, surplus[donor.FromWarehouseId]);
                surplus[donor.FromWarehouseId] -= quantity;
                remaining -= quantity;
                proposals.Add(new Proposal(ProposalKind.Transfer, hub, shortage, quantity, donor.FromWarehouseId, donor, null, false,
                    Math.Round(donor.CostEur, 2), PurchaseCost(supplier, PurchaseQuantity(supplier, quantity))));
            }

            if (remaining > 0)
            {
                var quantity = PurchaseQuantity(supplier, remaining);
                proposals.Add(new Proposal(ProposalKind.Purchase, hub, shortage, quantity, null, null, supplier, supplier is null,
                    PurchaseCost(supplier, quantity), null));
            }
        }

        return proposals;
    }

    /// <summary>The cheapest fast route from a donor that covers all; else the largest donor's (cheapest on a tie); null when none.</summary>
    private static TransferRoute? NextDonor(HubPosition hub, decimal remaining, Dictionary<short, decimal> surplus, IReadOnlyList<TransferRoute> routes)
    {
        var candidates = routes
            .Where(r => r.ToWarehouseId == hub.WarehouseId && r.FromWarehouseId != hub.WarehouseId && r.TransitHours <= MaxTransitHours
                        && surplus.GetValueOrDefault(r.FromWarehouseId) > 0)
            .ToList();
        return candidates.Where(r => surplus[r.FromWarehouseId] >= remaining).OrderBy(r => r.CostEur).ThenBy(r => r.FromWarehouseId).FirstOrDefault()
               ?? candidates.OrderByDescending(r => surplus[r.FromWarehouseId]).ThenBy(r => r.CostEur).ThenBy(r => r.FromWarehouseId).FirstOrDefault();
    }

    /// <summary>The shortage limited by the planner's maximum: the position plus what is sent never exceeds it.</summary>
    private static decimal Cap(HubPosition hub, decimal shortage) =>
        hub.MaxStock is { } max ? Math.Min(shortage, Math.Max(0, Math.Floor(max - (hub.Available + hub.InTransit)))) : shortage;

    /// <summary>At least the MOQ, rounded up to whole packs; the quantity itself without a supplier or terms.</summary>
    public static decimal PurchaseQuantity(SupplierTerms? supplier, decimal needed)
    {
        var quantity = Math.Max(needed, supplier?.Moq ?? 0);
        return supplier?.PackSize is decimal pack && pack > 0 ? Math.Ceiling(quantity / pack) * pack : quantity;
    }

    private static decimal? PurchaseCost(SupplierTerms? supplier, decimal quantity) =>
        supplier?.UnitPriceEur is { } price ? Math.Round(quantity * price, 2) : null;
}
