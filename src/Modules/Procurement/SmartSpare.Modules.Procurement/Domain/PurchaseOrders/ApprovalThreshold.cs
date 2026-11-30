using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Procurement.Domain.PurchaseOrders;

/// <summary>
/// The approval threshold of one currency (<c>procurement.approval_threshold</c>, STAGE_7_PLAN 14.12, PR 7o1a). A purchase
/// order whose total is above it needs approval by someone other than its author; at or below it, submitting releases
/// the order. There is no FX conversion, so a currency without a threshold always requires approval. Setting a threshold
/// needs <c>Procurement.ApprovalThreshold.Edit</c> and is audited; an order keeps the decision taken when it was
/// submitted.
/// </summary>
internal sealed class ApprovalThreshold
{
    /// <summary>The largest amount <c>numeric(14,2)</c> holds (the API's ApprovalThresholdLimits.MaxAmount).</summary>
    public const decimal MaxAmount = 999_999_999_999.99m;

    public static readonly Error InvalidAmount = Error.Validation(
        "Procurement.InvalidApprovalThreshold", "The threshold is an amount above zero with at most two decimals.");

    public static readonly Error NotFound = Error.NotFound(
        "Procurement.ApprovalThresholdNotFound", "The currency has no approval threshold, so every order in it needs approval.");

    public static readonly Error UnknownCurrency = Error.BusinessRule(
        "Procurement.UnknownCurrency", "The currency is not an ISO 4217 code of the reference data.");

    private ApprovalThreshold()
    {
        CurrencyCode = null!;
    }

    private ApprovalThreshold(string currencyCode, decimal amount)
    {
        CurrencyCode = currencyCode;
        Amount = amount;
    }

    public short Id { get; private set; }

    public string CurrencyCode { get; private set; }

    public decimal Amount { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Result<ApprovalThreshold> Create(string currencyCode, decimal amount) =>
        Valid(amount) ? new ApprovalThreshold(currencyCode, amount) : InvalidAmount;

    /// <summary>Sets the amount; <see langword="true"/> if it changed.</summary>
    public Result<bool> Change(decimal amount)
    {
        if (!Valid(amount))
        {
            return InvalidAmount;
        }

        var changed = Amount != amount;
        Amount = amount;
        return changed;
    }

    /// <summary>
    /// Whether an order of this total needs approval: above the threshold, or always when the currency has none (no FX
    /// conversion; the safe default). <c>procurement.approval_required</c> answers the same in the database.
    /// </summary>
    public static bool Requires(decimal total, decimal? threshold) => threshold is not { } limit || total > limit;

    /// <summary>
    /// Setting a currency's threshold: a new currency needs no version; changing an existing threshold needs the version
    /// read (If-Match), so a concurrent change is never overwritten.
    /// </summary>
    public static Error? CheckSet(bool exists, uint? version) => exists && version is null ? CatalogErrors.VersionRequired : null;

    /// <summary>Removing a currency's threshold: it must exist, and the version read is required.</summary>
    public static Error? CheckRemove(bool exists, uint? version)
    {
        if (!exists)
        {
            return NotFound;
        }

        return version is null ? CatalogErrors.VersionRequired : null;
    }

    private static bool Valid(decimal amount) =>
        amount is > 0 and <= MaxAmount && decimal.Round(amount, 2) == amount;
}
