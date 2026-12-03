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
