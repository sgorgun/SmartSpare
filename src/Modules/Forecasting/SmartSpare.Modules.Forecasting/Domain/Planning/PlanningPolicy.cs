using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Forecasting.Domain.Planning;

/// <summary>
/// The planning policy (<c>forecast.planning_policy</c>, STAGE_8_PLAN 5.1, PR 8g2a): one row for the dealer. It holds the
/// target service level, from which the safety factor z follows; the review period R, the time until the next weekly run
/// that the order-up-to level must also cover; and the forecast horizon. Every forecast run reads it once and records what it
/// used. A change needs <c>Forecasting.Policy.Edit</c>, in the API and in the database, and is audited.
/// </summary>
internal sealed class PlanningPolicy
{
    /// <summary>The key of the one row (a CHECK keeps the table at one row).</summary>
    public const short SingleId = 1;

    /// <summary>
    /// The lowest service level a planner may set (owner, 4 December 2026, STAGE_8_PLAN 15.22 D4): lower targets are not
    /// meaningful for spare-parts planning. z itself is defined for every level in (0, 1); below 0.5 it is negative.
    /// </summary>
    public const decimal MinServiceLevel = 0.800m;
    public const decimal MaxServiceLevel = 0.999m;
    public const int MinReviewWeeks = 1;
    public const int MaxReviewWeeks = 4;
    public const int MinHorizonWeeks = 4;
    public const int MaxHorizonWeeks = 12;

    public static readonly Error Invalid = Error.Validation(
        "Forecasting.InvalidPlanningPolicy",
        "The service level is a share between 0.800 and 0.999 with at most three decimals (lower targets are not meaningful for spare-parts planning), the review period 1 to 4 weeks and the horizon 4 to 12 weeks.");

    public static readonly Error Missing = Error.NotFound(
        "Forecasting.PlanningPolicyMissing", "The planning policy row is missing; the migration seeds it, so the database needs repair.");

    private PlanningPolicy()
    {
    }

    public short Id { get; private set; } = SingleId;

    public decimal ServiceLevel { get; private set; }

    public short ReviewWeeks { get; private set; }

    public short HorizonWeeks { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>The safety factor for the service level: the standard normal quantile (95 % gives 1.645).</summary>
    public double Z => StockPolicy.Z((double)ServiceLevel);

    /// <summary>The standard normal quantile of a valid service level, rounded as the API shows it.</summary>
    public static decimal ZOf(decimal serviceLevel) => Math.Round((decimal)StockPolicy.Z((double)serviceLevel), 3);

    /// <summary>Whether the three values are a policy the database accepts (the same bounds as its CHECKs).</summary>
    public static bool IsValid(decimal serviceLevel, int reviewWeeks, int horizonWeeks) =>
        serviceLevel is >= MinServiceLevel and <= MaxServiceLevel && decimal.Round(serviceLevel, 3) == serviceLevel
        && reviewWeeks is >= MinReviewWeeks and <= MaxReviewWeeks
        && horizonWeeks is >= MinHorizonWeeks and <= MaxHorizonWeeks;

    /// <summary>A change needs the version read (If-Match), so a concurrent change is never overwritten.</summary>
    public static Error? CheckChange(uint? version) => version is null ? CatalogErrors.VersionRequired : null;

    /// <summary>Sets the policy; <see langword="true"/> if anything changed.</summary>
    public Result<bool> Change(decimal serviceLevel, int reviewWeeks, int horizonWeeks)
    {
        if (!IsValid(serviceLevel, reviewWeeks, horizonWeeks))
        {
            return Invalid;
        }

        var changed = ServiceLevel != serviceLevel || ReviewWeeks != reviewWeeks || HorizonWeeks != horizonWeeks;
        ServiceLevel = serviceLevel;
        ReviewWeeks = (short)reviewWeeks;
        HorizonWeeks = (short)horizonWeeks;
        return changed;
    }

    /// <summary>A policy with these values (tests; the database seeds the real row).</summary>
    internal static PlanningPolicy Of(decimal serviceLevel, int reviewWeeks, int horizonWeeks) =>
        new() { ServiceLevel = serviceLevel, ReviewWeeks = (short)reviewWeeks, HorizonWeeks = (short)horizonWeeks };
}
