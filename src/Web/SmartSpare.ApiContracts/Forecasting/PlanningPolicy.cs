using System.ComponentModel;
using FluentValidation;

namespace SmartSpare.ApiContracts.Forecasting;

/// <summary>
/// The planning policy (STAGE_8_PLAN 5.1, PR 8g2a): the service level the safety stock is set for, the review period between
/// forecast runs and the forecast horizon. One policy for the dealer; changed by a holder of <c>Forecasting.Policy.Edit</c>.
/// </summary>
[Description("The planning policy: service level, review period and forecast horizon.")]
public sealed record PlanningPolicyDto(
    [property: Description("Target cycle service level, the probability of no stock-out within a cover period, e.g. 0.950.")] decimal ServiceLevel,
    [property: Description("The safety factor z for the service level (standard normal quantile; 0.950 gives 1.645).")] decimal Z,
    [property: Description("Review period R in weeks: the time until the next forecast run, covered by the order-up-to level.")] int ReviewWeeks,
    [property: Description("Forecast horizon in weeks.")] int HorizonWeeks,
    [property: Description("Time of the last change.")] DateTimeOffset UpdatedAt,
    [property: Description("Concurrency version; send it back as If-Match.")] string Version);

/// <summary>Body of changing the planning policy.</summary>
[Description("A new planning policy.")]
public sealed record PlanningPolicyWrite(
    [property: Description("Target service level between 0.800 and 0.999, with at most three decimals; lower targets are not meaningful for spare-parts planning.")] decimal ServiceLevel,
    [property: Description("Review period in weeks, 1 to 4.")] int ReviewWeeks,
    [property: Description("Forecast horizon in weeks, 4 to 12.")] int HorizonWeeks);

/// <summary>Limits of the planning policy, shared by the form, the server and the database's CHECKs.</summary>
public static class PlanningPolicyLimits
{
    public const decimal MinServiceLevel = 0.800m;
    public const decimal MaxServiceLevel = 0.999m;
    public const int MinReviewWeeks = 1;
    public const int MaxReviewWeeks = 4;
    public const int MinHorizonWeeks = 4;
    public const int MaxHorizonWeeks = 12;
}

public sealed class PlanningPolicyWriteValidator : AbstractValidator<PlanningPolicyWrite>
{
    public PlanningPolicyWriteValidator()
    {
        // WithMessage applies to the rule just before it, so each rule states it in plain language.
        const string ServiceLevel = "The service level is a share between 0.800 and 0.999 with at most three decimals, e.g. 0.950 for 95 %; lower targets are not meaningful for spare-parts planning.";
        RuleFor(p => p.ServiceLevel)
            .InclusiveBetween(PlanningPolicyLimits.MinServiceLevel, PlanningPolicyLimits.MaxServiceLevel).WithMessage(ServiceLevel)
            .Must(s => decimal.Round(s, 3) == s).WithMessage(ServiceLevel);
        RuleFor(p => p.ReviewWeeks)
            .InclusiveBetween(PlanningPolicyLimits.MinReviewWeeks, PlanningPolicyLimits.MaxReviewWeeks)
            .WithMessage("The review period is 1 to 4 weeks.");
        RuleFor(p => p.HorizonWeeks)
            .InclusiveBetween(PlanningPolicyLimits.MinHorizonWeeks, PlanningPolicyLimits.MaxHorizonWeeks)
            .WithMessage("The forecast horizon is 4 to 12 weeks.");
    }
}
