using System.ComponentModel;
using FluentValidation;

namespace SmartSpare.ApiContracts.Procurement;

/// <summary>
/// The approval threshold of one currency (STAGE_7_PLAN 14.12, PR 7o1a): a purchase order whose total is above it needs
/// an approval by someone other than its author; at or below it, submitting releases the order. There is no FX
/// conversion: an order in a currency without a threshold always needs approval.
/// </summary>
[Description("The approval threshold of one currency: an order above it needs approval; a currency without one always does.")]
public sealed record ApprovalThresholdDto(
    [property: Description("ISO 4217 currency code, e.g. EUR.")] string CurrencyCode,
    [property: Description("Orders with a total above this amount need approval; at or below it they are released on submit.")] decimal Amount,
    [property: Description("Concurrency version; send it back as If-Match.")] string Version);

/// <summary>Body of setting a currency's approval threshold.</summary>
[Description("A new approval threshold for a currency.")]
public sealed record ApprovalThresholdWrite([property: Description("The amount, above zero, with at most two decimals.")] decimal Amount);

/// <summary>Limits of a threshold, shared by the form and the server.</summary>
public static class ApprovalThresholdLimits
{
    /// <summary>The largest amount <c>numeric(14,2)</c> holds.</summary>
    public const decimal MaxAmount = 999_999_999_999.99m;
}

public sealed class ApprovalThresholdWriteValidator : AbstractValidator<ApprovalThresholdWrite>
{
    public ApprovalThresholdWriteValidator() =>
        RuleFor(t => t.Amount)
            .GreaterThan(0).LessThanOrEqualTo(ApprovalThresholdLimits.MaxAmount)
            .Must(a => decimal.Round(a, 2) == a)
            .WithMessage("The threshold is an amount above zero with at most two decimals.");
}
