using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Forecasting.Contracts;

/// <summary>
/// Forecasting asks the other modules for a planning snapshot (STAGE_8_PLAN 2.2, PR 8g1a2): Inventory answers every active hub
/// with <c>StockPositionsCaptured</c>, Fleet (8g1b) with <c>MaintenanceDemandCaptured</c>. The snapshot is stored with its
/// answers, so a forecast run and its explanation use the inputs as of the request (NFR08). <see cref="AsOf"/> is the moment
/// the inputs describe; a backtest snapshot (<see cref="IsBacktest"/>, 8g1b) asks only for the maintenance projection as of a
/// past rolling origin, so Inventory does not answer it.
/// </summary>
public sealed record PlanningSnapshotRequested(long SnapshotId, DateTimeOffset AsOf, short HorizonWeeks, bool IsBacktest) : IntegrationEvent;

/// <summary>
/// A planner accepted or overrode a transfer recommendation (UC01 steps 10-11, #14, STAGE_8_PLAN 6). Inventory's consumer
/// creates and approves the transfer with <see cref="RecommendationId"/> on the order, as the deciding user for attribution
/// only (ADR 0024: the decision, with its permission and brand scope, was checked when it was made), and answers
/// <c>TransferApproved</c>, or <c>TransferRejected</c> when the donor's stock or safety buffer no longer allows it.
/// <see cref="ProposedQuantity"/> is what the engine proposed; <see cref="OverrideReason"/> is set when the planner changed it.
/// </summary>
public sealed record TransferRequested(
    long RecommendationId,
    short FromWarehouseId,
    short ToWarehouseId,
    long PartId,
    decimal Quantity,
    decimal ProposedQuantity,
    string? OverrideReason,
    Guid ActorId,
    DateTimeOffset DecidedAt) : IntegrationEvent, IActedByUser;

/// <summary>
/// A planner accepted or overrode a purchase recommendation (US13, UC01 A1, #14, STAGE_8_PLAN 6). Procurement's consumer adds
/// the line to the consolidated draft order of the supplier and hub, as the deciding user for attribution only, and answers
/// <c>PurchaseRequestAnswered</c>.
/// </summary>
public sealed record PurchaseRequested(
    long RecommendationId,
    int SupplierId,
    short WarehouseId,
    long PartId,
    decimal Quantity,
    decimal ProposedQuantity,
    string? OverrideReason,
    Guid ActorId,
    DateTimeOffset DecidedAt) : IntegrationEvent, IActedByUser;
