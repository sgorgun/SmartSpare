using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Inventory.Domain.Stock;

/// <summary>
/// Whether a demand line may be flagged or unflagged as exceptional (US08, #104). A flag removes the line from Forecasting's
/// series and the marts, so it needs the user's reason (5 to 300 characters, as <c>ck_demand_exception_reason</c>), and only a
/// demand movement can be flagged (<c>trg_demand_exception_validate</c>); unflagging needs a flag. The database checks the
/// same.
/// </summary>
internal static class ExceptionalDemandRules
{
    public const int MinReasonLength = 5;

    public const int MaxReasonLength = 300;

    public static readonly Error NotFound = Error.NotFound("Inventory.DemandLineNotFound", "The demand line does not exist.");

    public static readonly Error NotDemand = Error.BusinessRule(
        "Inventory.NotDemand", "Only a demand movement (a sale, a service issue or imported demand history) can be flagged as exceptional.");

    public static readonly Error AlreadyFlagged = Error.Conflict("Inventory.DemandAlreadyFlagged", "The demand line is flagged already.");

    public static readonly Error NotFlagged = Error.NotFound("Inventory.DemandNotFlagged", "The demand line is not flagged as exceptional.");

    public static readonly Error ReasonRequired = Error.Validation(
        "Inventory.ReasonRequired", $"A reason of {MinReasonLength} to {MaxReasonLength} characters is required.");

    /// <summary>The trimmed reason, or <see cref="ReasonRequired"/>.</summary>
    public static Result<string> Reason(string? reason)
    {
        var trimmed = reason?.Trim() ?? string.Empty;
        return trimmed.Length is >= MinReasonLength and <= MaxReasonLength ? trimmed : ReasonRequired;
    }

    /// <summary>Whether the line may be flagged: it exists, is demand and is not flagged yet.</summary>
    public static Result CanFlag(bool exists, bool isDemand, bool isFlagged)
    {
        if (!exists)
        {
            return NotFound;
        }

        if (!isDemand)
        {
            return NotDemand;
        }

        return isFlagged ? AlreadyFlagged : Result.Success();
    }

    /// <summary>Whether the flag may be removed: the line exists and is flagged.</summary>
    public static Result CanUnflag(bool exists, bool isFlagged)
    {
        if (!exists)
        {
            return NotFound;
        }

        return isFlagged ? Result.Success() : NotFlagged;
    }
}
