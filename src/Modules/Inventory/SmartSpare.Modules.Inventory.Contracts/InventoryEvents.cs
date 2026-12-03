using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Inventory.Contracts;

/// <summary>A part and quantity of a transfer, as carried by the transfer events.</summary>
public sealed record TransferredPart(long PartId, decimal Quantity);

/// <summary>
/// A transfer order was approved and its stock is firmly reserved at the donor (UC01 steps 10–11, US10). Inventory writes
/// it to its outbox in the approval's transaction from stage 8, when Forecasting consumes it (#14): an integration event
/// is published only once at least one consumer exists; the contract is defined earlier (STAGE_5_PLAN section 4.1).
/// <see cref="RecommendationId"/> is null for transfers created by hand.
/// </summary>
public sealed record TransferApproved(
    long TransferOrderId,
    string Number,
    short FromWarehouseId,
    short ToWarehouseId,
    bool IsUrgent,
    long? RecommendationId,
    IReadOnlyList<TransferredPart> Lines,
    Guid ApprovedBy,
    DateTimeOffset ApprovedAt) : IntegrationEvent;

/// <summary>
/// A proposed or approved transfer order was cancelled; its firm reservations were released. Written to the outbox from
/// stage 8 with its first consumer (#14).
/// </summary>
public sealed record TransferCancelled(
    long TransferOrderId,
    string Number,
    long? RecommendationId,
    string Reason,
    DateTimeOffset CancelledAt) : IntegrationEvent;

/// <summary>
/// A requested transfer cannot be fulfilled: the donor's stock (SS200) or safety stock (SS201) does not allow it. Published
/// by the <c>TransferRequested</c> consumer, which is built in stage 8 together with its publisher (#14, STAGE_5_PLAN
/// section 4.1); Forecasting then returns the recommendation to open.
/// </summary>
public sealed record TransferRejected(
    long RecommendationId,
    string ErrorCode,
    string Message) : IntegrationEvent;

/// <summary>
/// A catalogue part as other modules copy it (<c>fleet.part_snapshot</c>, <c>procurement.part_snapshot</c>,
/// <c>forecast.part_snapshot</c>). <see cref="BrandId"/> is additive (PR 8c2a, ADR 0034): Forecasting's brand scope needs the
/// id; an older message reads as null. <see cref="CategoryCode"/> is additive too (PR 8f2a, STAGE_8_PLAN 15.15): the part's
/// category, a feature of the forecasting model; null in an older message.
/// </summary>
public sealed record PartSnapshot(
    long PartId, string BrandCode, string OemPartNumber, string Description, string UnitOfMeasure, bool IsActive, short? BrandId = null,
    string? CategoryCode = null);

/// <summary>
/// Parts of the catalogue were added or changed (MODULE_MAPPING 2.3, 3.5, X22), in chunks of at most
/// <see cref="MaxParts"/> parts per event so a 20,000-part import stays within the broker budget (ADR 0017 §5).
/// Inventory writes it to its outbox from stage 6, when Fleet keeps its part snapshot (#12); the contract is defined
/// earlier (STAGE_5_PLAN section 4.1).
/// </summary>
public sealed record PartCatalogChanged(IReadOnlyList<PartSnapshot> Parts) : IntegrationEvent
{
    public const int MaxParts = 500;
}

/// <summary>A brand as the other modules copy it: id, code, name and whether it is archived.</summary>
public sealed record BrandSnapshot(short BrandId, string Code, string Name, bool IsArchived);

/// <summary>
/// Brands of Inventory's catalogue were added or changed (STAGE_7_PLAN 3.2, PR 7h1). Fleet and Identity keep read-only
/// copies (<c>fleet.brand_snapshot</c>, <c>iam.brand_snapshot</c>) with the same ids; the catalogue has a few dozen
/// brands, so one event carries every brand a write touched, and <c>inventory.brand-catalog-publish</c> sends them all
/// for the initial fill and as a repair tool.
/// </summary>
public sealed record BrandCatalogChanged(IReadOnlyList<BrandSnapshot> Brands) : IntegrationEvent;

/// <summary>An active transfer route from a warehouse, as Forecasting copies it (PR 8c2b): destination, distance, transit time and cost.</summary>
public sealed record WarehouseRouteSnapshot(short ToWarehouseId, decimal DistanceKm, decimal TransitHours, decimal TransportCostEur);

/// <summary>
/// A warehouse as the other modules copy it: id, code, name, the central hub flag and whether it is archived.
/// <see cref="Routes"/> is additive (PR 8c2b, ADR 0034, STAGE_8_PLAN 2.1): the warehouse's active routes when the event
/// states them (a route write, the publish job), null when it does not (a warehouse write, an older message); Forecasting
/// replaces its routes of the warehouse only from an event that states them.
/// </summary>
public sealed record WarehouseSnapshot(short WarehouseId, string Code, string Name, bool IsCentralHub, bool IsArchived,
    IReadOnlyList<WarehouseRouteSnapshot>? Routes = null);

/// <summary>
/// Warehouses of Inventory's network were added or changed (ADR 0029, PR 7j). Fleet and Identity keep read-only copies
/// (<c>fleet.warehouse_snapshot</c>, <c>iam.warehouse_snapshot</c>) with the same ids, newest event winning; the network
/// has a handful of hubs, so one event carries every warehouse a write touched, and
/// <c>inventory.warehouse-catalog-publish</c> sends them all for the initial fill and as a repair tool.
/// </summary>
public sealed record WarehouseCatalogChanged(IReadOnlyList<WarehouseSnapshot> Warehouses) : IntegrationEvent;

/// <summary>The quantity Inventory holds for one service order line.</summary>
public sealed record ReservedKitLine(long LineId, decimal ReservedQty);

/// <summary>
/// The kit of a drafted service order was soft-reserved, partially if stock is short (STAGE_6_PLAN 5.3, 5.7; MODULE_MAPPING
/// X6). Fleet stores the per-line quantity as its <c>qty_reserved</c> copy and moves a fully reserved order to
/// <c>parts_reserved</c>. Published by Inventory's consumer of <c>ServiceOrderDrafted</c> from PR 6g2. Handled as
/// <see cref="ActorId"/>, the user who drafted the order.
/// </summary>
public sealed record ServiceKitReserved(
    long ServiceOrderId,
    IReadOnlyList<ReservedKitLine> Lines,
    bool FullyReserved,
    DateTimeOffset ExpiresAt,
    Guid ActorId) : IntegrationEvent, IActedByUser;

/// <summary>
/// Soft holds of service kits expired after their 7 days (STAGE_6_PLAN 5.5, MODULE_MAPPING X5). Inventory's holds know the
/// service order line, not the order, so the event names the lines; Fleet sets their <c>qty_reserved</c> copy to 0 and
/// returns an order that was parts reserved to draft. Published by the expiry job from PR 6g3, in chunks of at most
/// <see cref="MaxLines"/> lines.
/// </summary>
public sealed record ServiceKitReservationExpired(IReadOnlyList<long> LineIds, DateTimeOffset ExpiredAt) : IntegrationEvent
{
    public const int MaxLines = 500;
}

/// <summary>What Inventory issued for one service order line, and what it could not.</summary>
public sealed record IssuedKitLine(long LineId, decimal IssuedQty, decimal ShortfallQty);

/// <summary>
/// The kit of a completed service order was issued (ISSUE_SERVICE movements, STAGE_6_PLAN 5.4, F7): reserved quantities
/// always, the rest up to the available stock; <see cref="IssuedKitLine.ShortfallQty"/> is what was missing. Fleet stores the
/// issued quantity per line. Published by Inventory's consumer of <c>ServiceOrderCompleted</c> from PR 6h2. Handled as
/// <see cref="ActorId"/>, the user who completed the order.
/// </summary>
public sealed record ServiceKitIssued(long ServiceOrderId, IReadOnlyList<IssuedKitLine> Lines, Guid ActorId) : IntegrationEvent, IActedByUser;

/// <summary>An employee in a rights-bearing assignment role of a record, e.g. KEEPER of a warehouse (ADR 0026).</summary>
public sealed record ResponsibleAssignment(Guid EmployeeId, string Role);

/// <summary>
/// The rights-bearing responsible employees of a brand or warehouse changed (ADR 0026 decision 3, STAGE_7_PLAN 1.3):
/// the full new set of that record (state transfer), so Identity replaces its projection and derives brand scope and hub
/// access from it. Idempotent and order-safe: Identity keeps the newer event per record. Written in the same transaction
/// as the change; <c>inventory.responsibility-publish</c> republishes every record.
/// </summary>
public sealed record ResponsibilitiesChanged(string RecordKind, short RecordId, IReadOnlyList<ResponsibleAssignment> Assignments, Guid ActorId)
    : IntegrationEvent, IActedByUser
{
    public const string Brand = "brand";

    public const string Warehouse = "warehouse";
}

/// <summary>
/// One part's demand in a hub x week, split three ways (ADR 0034 decision 1 and its amendment): <see cref="SaleQty"/> every
/// demand movement other than a service issue (counter sales, imported ERP history), <see cref="RepairQty"/> service issues
/// of repair orders and of parts added beyond a plan's kit, <see cref="PlannedKitQty"/> the part of service issues that a
/// maintenance plan's kit prescribes. Forecasting's statistical series is sale + repair; planned kits come from the
/// maintenance projection, so nothing is counted twice.
/// </summary>
public sealed record DemandWeekLine(long PartId, decimal SaleQty, decimal RepairQty, decimal PlannedKitQty);

/// <summary>
/// The full demand of one hub in one ISO week (Monday <see cref="WeekStart"/>, Europe/Vilnius), exceptional demand left
/// out (PR 8c1, ADR 0034 decision 1): published by <c>inventory.demand-publish</c> whenever a demand movement, an
/// exception flag or a planned-kit share changed the week. Full state with a <see cref="Revision"/> per hub and week:
/// Forecasting replaces the week in <c>forecast.demand_week_copy</c> only with a newer revision, so redelivered or
/// reordered events never undo newer state. No lines = the week has no demand (left).
/// </summary>
public sealed record DemandWeekChanged(short WarehouseId, DateOnly WeekStart, long Revision, IReadOnlyList<DemandWeekLine> Lines) : IntegrationEvent;

/// <summary>
/// A part whose demand belongs to another series (ADR 0027 decision 5): resolved to <see cref="CurrentPartId"/>, the end of
/// its supersession chain, scaled by <see cref="Factor"/>, and pooled in the interchangeability group <see cref="GroupId"/>.
/// </summary>
public sealed record PartDemandKey(long PartId, long CurrentPartId, long GroupId, decimal Factor);

/// <summary>
/// The demand keys of the catalogue changed (PR 8c2a, ADR 0034 decision 1, STAGE_8_PLAN 2.1, MODULE_MAPPING X21): the whole
/// non-trivial set of <c>catalog.v_part_demand_key</c> (a part without a row maps to itself), with the next
/// <see cref="Revision"/>; Forecasting replaces its <c>forecast.demand_key_copy</c> only with a newer revision. Published by
/// <c>inventory.demand-publish</c> after an analogue link changed.
/// </summary>
public sealed record PartDemandKeysChanged(long Revision, IReadOnlyList<PartDemandKey> Keys) : IntegrationEvent;

/// <summary>
/// One stocked part of a hub in a planning snapshot (STAGE_8_PLAN 2.2, 14.2): <see cref="Available"/> on hand minus reserved,
/// <see cref="InTransit"/> transfers dispatched to the hub plus the open quantity of expected purchase receipts, the levels,
/// and whether a planner set them (who, as the colleague is named in record history, and when). Without the mark the
/// planner's safety stock does not apply and Forecasting computes its own.
/// </summary>
public sealed record StockPositionLine(
    long PartId,
    decimal Available,
    decimal InTransit,
    decimal SafetyStock,
    decimal? MaxStock,
    bool LevelsSetByPlanner,
    string? LevelsSetBy,
    DateTimeOffset? LevelsSetAt);

/// <summary>
/// Inventory's answer to <c>PlanningSnapshotRequested</c> for one hub (PR 8g1a2): every stocked part with its position and
/// levels as of <see cref="CapturedAt"/>, full state for the hub; no lines = nothing stocked. One event per active hub, so a
/// snapshot is complete when every hub has answered.
/// </summary>
public sealed record StockPositionsCaptured(long SnapshotId, short WarehouseId, DateTimeOffset CapturedAt, IReadOnlyList<StockPositionLine> Lines)
    : IntegrationEvent;
