using System.ComponentModel;
using FluentValidation;

namespace SmartSpare.ApiContracts.Forecasting;

/// <summary>
/// "Try a series" (STAGE_8_PLAN 15.11, PR 8g2d): a weekly demand history typed in by the user, with what is known about it.
/// Nothing of it is stored; the call itself is recorded (who, when, how many weeks, the method served).
/// </summary>
[Description("A weekly demand history to forecast, oldest week first, with its hub, category and lead time where known.")]
public sealed record PredictionRequest(
    [property: Description("Demand per week, oldest first; the last value is the last complete week before the current one. 1 to 260 weeks, each 0 to 1,000,000 with at most three decimals, at least one above zero.")] IReadOnlyList<decimal> Weeks,
    [property: Description("Code of the hub the demand is for, e.g. KLP; optional. Must be a hub Forecasting knows.")] string? Hub = null,
    [property: Description("Part category code, e.g. FILTER; optional. Must be a category of a known part.")] string? Category = null,
    [property: Description("Replenishment lead time in weeks, 0 to 52; optional. With it the answer includes the safety stock and reorder point of the planning policy.")] decimal? LeadTimeWeeks = null);

/// <summary>One forecast week: week 1 is the week after the last week sent.</summary>
[Description("One forecast week with its 80 % interval.")]
public sealed record PredictionWeek(
    [property: Description("1 to 12: weeks after the last week sent.")] int Week,
    [property: Description("Monday of the forecast week.")] DateOnly WeekStart,
    [property: Description("Forecast demand.")] decimal Forecast,
    [property: Description("Lower bound of the 80 % interval.")] decimal Lower,
    [property: Description("Upper bound of the 80 % interval.")] decimal Upper);

/// <summary>The safety stock and reorder point for the lead time given, with the planning policy.</summary>
[Description("Safety stock and reorder point for the lead time given, with the planning policy's service level and review period.")]
public sealed record PredictionPlan(
    [property: Description("The lead time used, in weeks.")] decimal LeadTimeWeeks,
    [property: Description("The planning policy's target service level.")] decimal ServiceLevel,
    [property: Description("The planning policy's review period in weeks.")] int ReviewWeeks,
    [property: Description("Mean weekly demand of the forecast.")] decimal MeanWeeklyDemand,
    [property: Description("Safety stock: z x sigma x sqrt(L + R).")] decimal SafetyStock,
    [property: Description("Reorder point: mean demand x L + safety stock.")] decimal ReorderPoint);

/// <summary>
/// The model's own forecast and the TSB + model mean, beside the served forecast: for comparison only unless the gate promoted
/// the model for the series' class.
/// </summary>
[Description("The ML model's forecast and the TSB + model mean, for comparison; served only where the gate promoted the model.")]
public sealed record PredictionComparison(
    [property: Description("\"not promoted by the gate — for comparison\", or \"promoted by the gate\" when the class serves the model.")] string Label,
    [property: Description("Whether the gate promoted the model for this class.")] bool Promoted,
    [property: Description("The model version that scored the series.")] int ModelVersionId,
    [property: Description("The ML model's forecast per week (weeks 1 to 12).")] IReadOnlyList<decimal> Model,
    [property: Description("The mean of TSB and the model per week (the tsb_fasttree combination).")] IReadOnlyList<decimal> TsbModelMean);

/// <summary>The forecast of a typed-in series.</summary>
[Description("The 12-week forecast of the series sent, how it was served, and the model's forecast for comparison.")]
public sealed record PredictionResult(
    [property: Description("Demand class (SBC): Smooth, Erratic, Intermittent or Lumpy; a series with too little demand to classify is Intermittent, as in a run.")] string DemandClass,
    [property: Description("The method that served the forecast, e.g. tsb, ses, fasttree.")] string Method,
    [property: Description("Why this method: the class's best baseline, or the model because the gate promoted it for the class.")] string ServedBy,
    [property: Description("The 12 forecast weeks with their interval.")] IReadOnlyList<PredictionWeek> Weeks,
    [property: Description("Safety stock and reorder point; only when a lead time was sent.")] PredictionPlan? Plan,
    [property: Description("The model's forecast for comparison; null when the model file is unavailable.")] PredictionComparison? Comparison,
    [property: Description("What the forecast cannot know about a typed-in series, in plain language.")] IReadOnlyList<string> Limitations);

/// <summary>Limits of "try a series", shared by the form and the server.</summary>
public static class PredictionLimits
{
    public const int MaxWeeks = 260;
    public const decimal MaxWeeklyQuantity = 1_000_000m;
    public const decimal MaxLeadTimeWeeks = 52m;
    public const int MaxRequestBytes = 64 * 1024;
    public const int PermitsPerMinute = 10;
}

public sealed class PredictionRequestValidator : AbstractValidator<PredictionRequest>
{
    public PredictionRequestValidator()
    {
        // WithMessage applies to the rule just before it, so each rule states it in plain language.
        RuleFor(r => r.Weeks)
            .NotNull().WithMessage("Send the weekly demand history: a list of 1 to 260 numbers, oldest week first.")
            .Must(w => w is { Count: >= 1 and <= PredictionLimits.MaxWeeks }).WithMessage("The history is 1 to 260 weeks (five years); send the most recent weeks if you have more.")
            .Must(w => w is null || w.Any(q => q > 0)).WithMessage("At least one week needs demand above zero: a series without demand has nothing to forecast.");
        RuleForEach(r => r.Weeks)
            .InclusiveBetween(0m, PredictionLimits.MaxWeeklyQuantity).WithMessage("Each week's demand is a quantity from 0 to 1,000,000; a negative quantity is not demand.")
            .Must(q => decimal.Round(q, 3) == q).WithMessage("Each week's demand has at most three decimals.");
        RuleFor(r => r.Hub)
            .MaximumLength(10).WithMessage("The hub is a hub code of at most 10 characters, e.g. KLP.");
        RuleFor(r => r.Category)
            .MaximumLength(30).WithMessage("The category is a category code of at most 30 characters, e.g. FILTER.");
        RuleFor(r => r.LeadTimeWeeks)
            .InclusiveBetween(0m, PredictionLimits.MaxLeadTimeWeeks).WithMessage("The lead time is 0 to 52 weeks.")
            .Must(l => l is null || decimal.Round(l.Value, 2) == l.Value).WithMessage("The lead time has at most two decimals, e.g. 2.5 weeks.");
    }
}
