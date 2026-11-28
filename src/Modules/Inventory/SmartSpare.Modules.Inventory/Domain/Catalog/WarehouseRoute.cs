using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Inventory.Domain.Catalog;

/// <summary>
/// A transport route from one warehouse to another (<c>inventory.warehouse_route</c>, STAGE_7_PLAN 3.1, PR 7j2b): distance,
/// planned transit time and the cost of one shipment, used by transfers and the rebalancing engine. The pair is the key
/// and never changes; a route is archived instead of deleted, because transfers refer to it. While an open transfer runs
/// between the same pair in the route's direction, the route can be neither changed nor archived (product owner,
/// 28 November 2026; plan 14.3 item 9).
/// </summary>
internal sealed class WarehouseRoute
{
    public const decimal MaxDistanceKm = 99_999.9m;

    public const decimal MaxTransitHours = 240m;

    public const decimal MaxCostEur = 99_999_999.99m;

    public static readonly Error SameWarehouse = Error.Validation("Inventory.RouteSameWarehouse", "A route connects two different warehouses.");

    public static readonly Error InvalidDistance = Error.Validation(
        "Inventory.InvalidRouteDistance", "The distance is above 0 and at most 99,999.9 km, with at most one decimal.");

    public static readonly Error InvalidTransit = Error.Validation(
        "Inventory.InvalidRouteTransit", "The transit time is above 0 and at most 240 hours, with at most one decimal.");

    public static readonly Error InvalidCost = Error.Validation(
        "Inventory.InvalidRouteCost", "The transport cost is from 0 to 99,999,999.99 EUR, with at most two decimals.");

    private WarehouseRoute()
    {
    }

    private WarehouseRoute(short fromWarehouseId, short toWarehouseId, RouteTerms terms)
    {
        FromWarehouseId = fromWarehouseId;
        ToWarehouseId = toWarehouseId;
        Apply(terms);
    }

    public short FromWarehouseId { get; private set; }

    public short ToWarehouseId { get; private set; }

    public decimal DistanceKm { get; private set; }

    public decimal TransitHours { get; private set; }

    public decimal TransportCostEur { get; private set; }

    public bool IsArchived { get; private set; }

    public DateTimeOffset? ArchivedAt { get; private set; }

    public Guid? ArchivedBy { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Result<WarehouseRoute> Create(short fromWarehouseId, short toWarehouseId, RouteTerms terms)
    {
        ArgumentNullException.ThrowIfNull(terms);
        if (fromWarehouseId == toWarehouseId)
        {
            return SameWarehouse;
        }

        var checkedTerms = Check(terms);
        return checkedTerms.IsFailure ? checkedTerms.Error : new WarehouseRoute(fromWarehouseId, toWarehouseId, terms);
    }

    /// <summary>Changes distance, transit time and cost; <see langword="true"/> if anything changed.</summary>
    public Result<bool> Change(RouteTerms terms)
    {
        ArgumentNullException.ThrowIfNull(terms);
        var checkedTerms = Check(terms);
        if (checkedTerms.IsFailure)
        {
            return checkedTerms.Error;
        }

        var changed = DistanceKm != terms.DistanceKm || TransitHours != terms.TransitHours || TransportCostEur != terms.TransportCostEur;
        Apply(terms);
        return changed;
    }

    public void Archive(DateTimeOffset now, Guid? by)
    {
        if (IsArchived)
        {
            return;
        }

        IsArchived = true;
        ArchivedAt = now;
        ArchivedBy = by;
    }

    public void Restore()
    {
        IsArchived = false;
        ArchivedAt = null;
        ArchivedBy = null;
    }

    private static Result Check(RouteTerms terms)
    {
        if (terms.DistanceKm is <= 0 or > MaxDistanceKm || decimal.Round(terms.DistanceKm, 1) != terms.DistanceKm)
        {
            return InvalidDistance;
        }

        if (terms.TransitHours is <= 0 or > MaxTransitHours || decimal.Round(terms.TransitHours, 1) != terms.TransitHours)
        {
            return InvalidTransit;
        }

        return terms.TransportCostEur is < 0 or > MaxCostEur || decimal.Round(terms.TransportCostEur, 2) != terms.TransportCostEur
            ? InvalidCost
            : Result.Success();
    }

    private void Apply(RouteTerms terms)
    {
        DistanceKm = terms.DistanceKm;
        TransitHours = terms.TransitHours;
        TransportCostEur = terms.TransportCostEur;
    }
}

/// <summary>Distance, planned transit time and the cost of one shipment of a route.</summary>
internal sealed record RouteTerms(decimal DistanceKm, decimal TransitHours, decimal TransportCostEur);
