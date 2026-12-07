using System.ComponentModel;
using FluentValidation;

namespace SmartSpare.ApiContracts.Forecasting;

/// <summary>One NFR08 driver of a proposal's requirement and its share.</summary>
[Description("One driver of the requirement: (a) base demand, (b) maintenance reserve, (c) lead-time buffer or (d) safety stock.")]
public sealed record RecommendationDriver(
    [property: Description("a, b, c or d.")] string Code,
    [property: Description("What the driver is, in plain language.")] string Name,
    [property: Description("Quantity over the cover period.")] decimal Quantity,
    [property: Description("Share of the total requirement in percent; null when the requirement is zero.")] decimal? SharePercent);

/// <summary>The method that forecast the hub and part, and why.</summary>
[Description("The method that forecast the series and why: its validation RMSSE against the runner-up and the best of the BA's five, and whether the gate promoted the class's choice.")]
public sealed record RecommendationMethod(
    [property: Description("The method, e.g. tsb, ses, fasttree, tsb_fasttree; null for a part with maintenance demand only.")] string? Method,
    [property: Description("Demand class (SBC) of the series.")] string? DemandClass,
    [property: Description("Whether the gate promoted the class's choice (the model is active for the class); otherwise each series' best baseline serves.")] bool GatePassed,
    [property: Description("The series' own validation RMSSE of its chosen method.")] decimal? SeriesValidationRmsse,
    [property: Description("The method's validation RMSSE over its class.")] decimal? ClassRmsse,
    [property: Description("The runner-up method of the class on validation.")] string? RunnerUp,
    [property: Description("The runner-up's validation RMSSE.")] decimal? RunnerUpRmsse,
    [property: Description("The best of the BA's five benchmarks for the class.")] string? BestBenchmark,
    [property: Description("The best benchmark's validation RMSSE.")] decimal? BestBenchmarkRmsse);

/// <summary>The planning figures of the hub and part in the run.</summary>
[Description("Lead time and its source, the safety factor z, the review period, sigma and where the safety stock came from.")]
public sealed record RecommendationPolicy(
    [property: Description("Lead time L in weeks.")] decimal LeadTimeWeeks,
    [property: Description("supplier (the primary supplier's), default (the dealer's default) or none.")] string LeadTimeSource,
    [property: Description("Safety factor z of the service level.")] decimal Z,
    [property: Description("Review period R in weeks.")] int ReviewWeeks,
    [property: Description("Sigma of the weekly forecast error.")] decimal Sigma,
    [property: Description("computed (z x sigma x sqrt(L + R)) or planner (a planner's level).")] string SafetyStockSource);

/// <summary>One forecast week of the hub and part in the run.</summary>
[Description("One forecast week: base, maintenance, total and the 80 % interval of the total.")]
public sealed record RecommendationForecastWeek(
    [property: Description("Monday of the week.")] DateOnly WeekStart,
    [property: Description("Statistical (base) forecast.")] decimal Base,
    [property: Description("Projected maintenance demand.")] decimal Maintenance,
    [property: Description("Base plus maintenance.")] decimal Total,
    [property: Description("Lower bound of the 80 % interval.")] decimal? Lower,
    [property: Description("Upper bound of the 80 % interval.")] decimal? Upper);

/// <summary>One week of the demand history the forecast saw.</summary>
[Description("One week of demand (sales and repairs) at the hub before the forecast.")]
public sealed record RecommendationHistoryWeek(
    [property: Description("Monday of the week.")] DateOnly WeekStart,
    [property: Description("Demand of the week.")] decimal Quantity);

/// <summary>One line of maintenance demand from the run's planning snapshot.</summary>
[Description("Maintenance demand from the fleet's plans or open service orders, as of the run.")]
public sealed record RecommendationMaintenanceLine(
    [property: Description("Monday of the week the kits fall due.")] DateOnly WeekStart,
    [property: Description("projected (from the maintenance plans) or open_order (unheld kits of open service orders).")] string Source,
    [property: Description("Kits after the attach rate.")] decimal Quantity,
    [property: Description("Machines behind the line.")] int MachineCount);

/// <summary>A transfer's donor and route, or a purchase's supplier terms.</summary>
[Description("The donor and route of a transfer, or the supplier terms of a purchase.")]
public sealed record RecommendationSource(
    [property: Description("Code of the donor hub (transfer).")] string? DonorHub,
    [property: Description("Transit hours of the route (transfer; at most 24).")] decimal? TransitHours,
    [property: Description("Primary supplier id (purchase).")] int? SupplierId,
    [property: Description("True when the part has no primary supplier: the purchase is flagged and kept.")] bool NoSupplier,
    [property: Description("Minimum order quantity (purchase).")] decimal? Moq,
    [property: Description("Pack size; the quantity is rounded up to whole packs (purchase).")] decimal? PackSize,
    [property: Description("Unit price in EUR (purchase), when known.")] decimal? UnitPriceEur,
    [property: Description("Cost of the proposal in EUR: transport, or quantity x price; null when unknown.")] decimal? EstimatedCostEur,
    [property: Description("Cost of the alternative in EUR (a transfer's purchase).")] decimal? AlternativeCostEur,
    [property: Description("Alternative minus estimated cost in EUR.")] decimal? SavingEur);

/// <summary>Why a recommendation proposes what it does (US09, NFR08, STAGE_8_PLAN 5.4).</summary>
[Description("Why a recommendation proposes what it does: the drivers with their shares, the position, the method and why, the forecast with its interval, the history, the maintenance lines, the planning figures and the donor or supplier.")]
public sealed record RecommendationExplanation(
    [property: Description("Recommendation id.")] long Id,
    [property: Description("Transfer or Purchase.")] string Kind,
    [property: Description("Open, Accepted, Overridden, Rejected or Expired.")] string Status,
    [property: Description("When the run proposed it.")] DateTimeOffset CreatedAt,
    [property: Description("The forecast run.")] long RunId,
    [property: Description("The model version of the run's training.")] string? ModelVersion,
    [property: Description("Code of the hub that is short.")] string? Hub,
    [property: Description("Part id.")] long PartId,
    [property: Description("OEM part number.")] string? OemPartNumber,
    [property: Description("Part description.")] string? Description,
    [property: Description("Brand code of the part.")] string? Brand,
    [property: Description("The four drivers (a)-(d) with their shares.")] IReadOnlyList<RecommendationDriver> Drivers,
    [property: Description("a + b + c + d.")] decimal TotalRequirement,
    [property: Description("Stock available at the hub as of the run.")] decimal Available,
    [property: Description("Stock in transit to the hub as of the run.")] decimal InTransit,
    [property: Description("Available + in transit - requirement; negative is a shortage.")] decimal NetPosition,
    [property: Description("The shortage the proposal covers in whole or part: ceil(-net).")] decimal? Shortage,
    [property: Description("The proposed quantity.")] decimal RecommendedQuantity,
    [property: Description("The method and why.")] RecommendationMethod Method,
    [property: Description("Lead time, z, review period and sigma; null without a plan.")] RecommendationPolicy? Policy,
    [property: Description("The run's weekly forecast of the hub and part.")] IReadOnlyList<RecommendationForecastWeek> Forecast,
    [property: Description("The 26 weeks of demand before the forecast.")] IReadOnlyList<RecommendationHistoryWeek> History,
    [property: Description("The maintenance demand lines of the run's snapshot.")] IReadOnlyList<RecommendationMaintenanceLine> Maintenance,
    [property: Description("The donor and route, or the supplier terms.")] RecommendationSource Source,
    [property: Description("The decision: the quantity accepted or overridden; null while open.")] decimal? FinalQuantity = null,
    [property: Description("The reason of an override or rejection.")] string? DecisionReason = null,
    [property: Description("When it was decided.")] DateTimeOffset? DecidedAt = null,
    [property: Description("The transfer order Inventory created for it, once approved.")] long? TransferOrderId = null,
    [property: Description("The draft purchase order Procurement added it to.")] long? PurchaseOrderId = null,
    [property: Description("Accepted or overridden, but Inventory or Procurement has not answered yet (#14 Q3).")] bool AwaitingFulfilment = false,
    [property: Description("Concurrency version; send it back as If-Match to decide.")] string? Version = null);

/// <summary>Body of overriding a recommendation: another quantity, with the reason (KPI-04).</summary>
[Description("Another quantity than proposed, with the reason.")]
public sealed record RecommendationOverride(
    [property: Description("The quantity to transfer or order instead, above zero and not the proposed one; at most three decimals.")] decimal Quantity,
    [property: Description("Why the proposal was changed, up to 300 characters.")] string Reason);

/// <summary>Body of rejecting a recommendation.</summary>
[Description("Why the recommendation is rejected.")]
public sealed record RecommendationRejection(
    [property: Description("Why, up to 300 characters.")] string Reason);

public sealed class RecommendationOverrideValidator : AbstractValidator<RecommendationOverride>
{
    public RecommendationOverrideValidator()
    {
        RuleFor(o => o.Quantity)
            .GreaterThan(0).WithMessage("The quantity must be above zero; to drop the proposal, reject it.")
            .LessThan(1_000_000m).WithMessage("The quantity must be below 1,000,000.")
            .Must(q => decimal.Round(q, 3) == q).WithMessage("The quantity has at most three decimals.");
        RuleFor(o => o.Reason)
            .NotEmpty().WithMessage("Say why the proposal was changed.")
            .MaximumLength(300).WithMessage("The reason is at most 300 characters.");
    }
}

public sealed class RecommendationRejectionValidator : AbstractValidator<RecommendationRejection>
{
    public RecommendationRejectionValidator() =>
        RuleFor(r => r.Reason)
            .NotEmpty().WithMessage("Say why the recommendation is rejected.")
            .MaximumLength(300).WithMessage("The reason is at most 300 characters.");
}
