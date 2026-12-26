using System.ComponentModel;

namespace SmartSpare.ApiContracts.Forecasting;

/// <summary>A forecast run in the overview list (STAGE_8_PLAN 9): its state, what it covered and how long each phase took.</summary>
[Description("A forecast run with its state, series, inputs as of and the duration of each phase.")]
public sealed record ForecastRunSummary(
    [property: Description("Run id.")] long Id,
    [property: Description("Pending, Running, Succeeded or Failed.")] string Status,
    [property: Description("user (Run now) or scheduler (the weekly run).")] string TriggeredBy,
    [property: Description("When it was requested.")] DateTimeOffset RequestedAt,
    [property: Description("When it ended; null while pending or running.")] DateTimeOffset? FinishedAt,
    [property: Description("Monday of the first forecast week.")] DateOnly FirstWeek,
    [property: Description("Series forecast, once it succeeded.")] int? SeriesCount,
    [property: Description("The moment the stock and maintenance inputs describe (the planning snapshot).")] DateTimeOffset? InputsAsOf,
    [property: Description("Proposals the run made (transfers and purchases).")] int Recommendations,
    [property: Description("Read phase in milliseconds.")] double? ReadMs,
    [property: Description("Feature phase in milliseconds.")] double? FeaturesMs,
    [property: Description("Inference phase in milliseconds.")] double? InferenceMs,
    [property: Description("Planning phase in milliseconds.")] double? PlanMs,
    [property: Description("Write phase in milliseconds.")] double? WriteMs,
    [property: Description("Why it failed, in plain language.")] string? Error);

/// <summary>A recommendation in the list (STAGE_8_PLAN 9): enough to decide or open its explanation.</summary>
[Description("A recommendation with its position, drivers, source and decision state.")]
public sealed record RecommendationSummary(
    [property: Description("Recommendation id.")] long Id,
    [property: Description("Transfer or Purchase.")] string Kind,
    [property: Description("Open, Accepted, Overridden, Rejected or Expired.")] string Status,
    [property: Description("When the run proposed it.")] DateTimeOffset CreatedAt,
    [property: Description("Hub id.")] short WarehouseId,
    [property: Description("Code of the hub that is short.")] string? Hub,
    [property: Description("Part id.")] long PartId,
    [property: Description("OEM part number.")] string? OemPartNumber,
    [property: Description("Part description.")] string? Description,
    [property: Description("Brand code of the part.")] string? Brand,
    [property: Description("(a) base demand over the review period.")] decimal BaseDemand,
    [property: Description("(b) maintenance reserve.")] decimal Maintenance,
    [property: Description("(c) lead-time buffer.")] decimal LeadTimeBuffer,
    [property: Description("(d) safety stock.")] decimal SafetyStock,
    [property: Description("Available + in transit - (a + b + c + d).")] decimal NetPosition,
    [property: Description("The proposed quantity.")] decimal RecommendedQuantity,
    [property: Description("Code of the donor hub (transfer).")] string? DonorHub,
    [property: Description("Primary supplier id (purchase).")] int? SupplierId,
    [property: Description("A purchase without a primary supplier: it cannot be accepted until the part has one.")] bool NoSupplier,
    [property: Description("Cost in EUR, when known.")] decimal? EstimatedCostEur,
    [property: Description("Saving against the alternative in EUR (transfer).")] decimal? SavingEur,
    [property: Description("Accepted or overridden; Inventory or Procurement has not answered yet.")] bool AwaitingFulfilment,
    [property: Description("Concurrency version for If-Match.")] string Version,
    [property: Description("Why the caller cannot accept it in a batch: NotOpen, Transfer, OutOfBrandScope, NoSupplier or NoEurPrice; null when they can.")] string? BatchRefusal = null);

/// <summary>One week of a series' demand history.</summary>
[Description("One week of demand at the hub: sales and repairs (the statistical series) and planned service kits.")]
public sealed record SeriesHistoryWeek(
    [property: Description("Monday of the week.")] DateOnly WeekStart,
    [property: Description("Sales and repairs.")] decimal Demand,
    [property: Description("Planned service kits (forecast by the maintenance projection, not statistically).")] decimal PlannedKits);

/// <summary>A hub and part: history, the latest run's forecast with its band and maintenance, and how it was forecast.</summary>
[Description("One part at one hub: up to 52 weeks of history, the latest run's forecast with its 80 % band and maintenance, and the method.")]
public sealed record SeriesView(
    [property: Description("Hub id.")] short WarehouseId,
    [property: Description("Hub code.")] string? Hub,
    [property: Description("Part id.")] long PartId,
    [property: Description("OEM part number.")] string? OemPartNumber,
    [property: Description("Part description.")] string? Description,
    [property: Description("The latest succeeded run that forecast this part at this hub; null if none did.")] long? RunId,
    [property: Description("The method that forecast it.")] string? Method,
    [property: Description("Demand class (SBC).")] string? DemandClass,
    [property: Description("Sigma of the weekly forecast error.")] decimal? Sigma,
    [property: Description("Whether the part's series pools interchangeable parts (ADR 0027).")] bool Pooled,
    [property: Description("Demand key of the pooled series.")] long? GroupId,
    [property: Description("Safety stock of the run's plan.")] decimal? SafetyStock,
    [property: Description("Reorder point of the run's plan.")] decimal? ReorderPoint,
    [property: Description("Every week of the last 52 before the run (without a run, before the current week, which is unfinished), from the first week with demand on; a week without demand is 0.")] IReadOnlyList<SeriesHistoryWeek> History,
    [property: Description("The run's weekly forecast.")] IReadOnlyList<RecommendationForecastWeek> Forecast);
