using System.ComponentModel;
using FluentValidation;

namespace SmartSpare.ApiContracts.Inventory;

/// <summary>Limits of the exceptional-demand lists (US08).</summary>
public static class ExceptionalDemandLimits
{
    public const int DefaultLimit = 100;

    public const int MaxLimit = 500;

    public const int MinReasonLength = 5;

    public const int MaxReasonLength = 300;
}

/// <summary>A demand line above mean + 3σ of its part's demand (US08), not yet flagged.</summary>
public sealed record ExceptionalDemandCandidate(
    [property: Description("Stock movement id.")] long MovementId,
    [property: Description("Time of the movement; with the id it names the movement.")] DateTimeOffset OccurredAt,
    [property: Description("Hub id.")] short WarehouseId,
    [property: Description("Hub code.")] string WarehouseCode,
    [property: Description("Part id.")] long PartId,
    [property: Description("OEM part number.")] string OemPartNumber,
    [property: Description("Part description.")] string Description,
    [property: Description("Movement type code (ISSUE_SALE, ISSUE_SERVICE, HISTORICAL_DEMAND).")] string MovementType,
    [property: Description("Quantity of the line.")] decimal Quantity,
    [property: Description("Mean demand line of the part over the lookback.")] decimal MeanQuantity,
    [property: Description("Standard deviation of the part's demand lines.")] decimal StdDevQuantity,
    [property: Description("How many standard deviations the line lies above the mean.")] decimal ZScore);

/// <summary>A demand line flagged as exceptional (US08): left out of the forecasting series and the marts.</summary>
public sealed record ExceptionalDemandFlag(
    [property: Description("Stock movement id.")] long MovementId,
    [property: Description("Time of the movement.")] DateTimeOffset OccurredAt,
    [property: Description("Hub code.")] string WarehouseCode,
    [property: Description("Part id.")] long PartId,
    [property: Description("OEM part number.")] string OemPartNumber,
    [property: Description("Part description.")] string Description,
    [property: Description("Quantity of the line.")] decimal Quantity,
    [property: Description("Why it was flagged.")] string Reason,
    [property: Description("manual (a planner) or the detection method.")] string DetectionMethod,
    [property: Description("Time it was flagged.")] DateTimeOffset FlaggedAt);

/// <summary>Flags or unflags one demand line, with the user's reason (it goes into the audit trail).</summary>
public sealed record ExceptionalDemandChange(
    [property: Description("Stock movement id.")] long MovementId,
    [property: Description("Time of the movement, as the lists return it.")] DateTimeOffset OccurredAt,
    [property: Description("The user's reason, 5 to 300 characters (the database requires 5).")] string Reason);

public sealed class ExceptionalDemandChangeValidator : AbstractValidator<ExceptionalDemandChange>
{
    public ExceptionalDemandChangeValidator()
    {
        RuleFor(c => c.MovementId).GreaterThan(0).WithMessage("Choose the movement.");
        RuleFor(c => c.Reason).NotEmpty()
            .Must(r => r is not null && r.Trim().Length is >= ExceptionalDemandLimits.MinReasonLength and <= ExceptionalDemandLimits.MaxReasonLength)
            .WithMessage($"The reason has {ExceptionalDemandLimits.MinReasonLength} to {ExceptionalDemandLimits.MaxReasonLength} characters.");
    }
}
