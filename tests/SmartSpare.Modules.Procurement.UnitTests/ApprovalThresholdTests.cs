using FluentValidation.TestHelper;
using SmartSpare.ApiContracts.Procurement;
using SmartSpare.Modules.Procurement.Domain.PurchaseOrders;
using SmartSpare.Modules.Procurement.Features.ApprovalThresholds;

namespace SmartSpare.Modules.Procurement;

/// <summary>
/// The approval threshold per currency (STAGE_7_PLAN 14.12, PR 7o1a): above it an order needs approval, at or below it
/// submitting releases it, and a currency without a threshold always needs approval (no FX conversion).
/// </summary>
public sealed class ApprovalThresholdTests
{
    [Theory]
    [InlineData(4999.99, 5000, false)]
    [InlineData(5000.00, 5000, false)]
    [InlineData(5000.01, 5000, true)]
    [InlineData(0.01, 5000, false)]
    public void An_order_needs_approval_only_above_its_currencys_threshold(decimal total, decimal threshold, bool required) =>
        ApprovalThreshold.Requires(total, threshold).ShouldBe(required);

    [Theory]
    [InlineData(0.01)]
    [InlineData(1_000_000)]
    public void A_currency_without_a_threshold_always_needs_approval(decimal total) =>
        ApprovalThreshold.Requires(total, null).ShouldBeTrue("no FX conversion: the safe default (14.12)");

    [Fact]
    public void A_threshold_is_an_amount_above_zero_with_two_decimals()
    {
        ApprovalThreshold.Create("EUR", 5000).Value.Amount.ShouldBe(5000);
        ApprovalThreshold.Create("EUR", 0).Error.ShouldBe(ApprovalThreshold.InvalidAmount);
        ApprovalThreshold.Create("EUR", -1).Error.ShouldBe(ApprovalThreshold.InvalidAmount);
        ApprovalThreshold.Create("EUR", 10.005m).Error.ShouldBe(ApprovalThreshold.InvalidAmount);
        ApprovalThreshold.Create("EUR", ApprovalThreshold.MaxAmount + 0.01m).Error.ShouldBe(ApprovalThreshold.InvalidAmount);
        ApprovalThreshold.MaxAmount.ShouldBe(ApprovalThresholdLimits.MaxAmount, "the domain and the API share the limit");
    }

    [Fact]
    public void Changing_says_whether_the_amount_changed()
    {
        var threshold = ApprovalThreshold.Create("EUR", 5000).Value;

        threshold.Change(5000).Value.ShouldBeFalse();
        threshold.Change(7500).Value.ShouldBeTrue();
        threshold.Amount.ShouldBe(7500);
        threshold.Change(0).Error.ShouldBe(ApprovalThreshold.InvalidAmount);
        threshold.Amount.ShouldBe(7500, "a refused change leaves the amount");
    }

    [Theory]
    [InlineData("eur", "EUR")]
    [InlineData(" usd ", "USD")]
    [InlineData("EU", null)]
    [InlineData("EUR1", null)]
    [InlineData(null, null)]
    public void A_currency_code_is_three_letters_in_upper_case(string? input, string? expected) =>
        ApprovalThresholdHandler.Normalise(input).ShouldBe(expected);

    [Fact]
    public void The_shared_validator_refuses_what_the_domain_refuses()
    {
        var validator = new ApprovalThresholdWriteValidator();

        validator.TestValidate(new ApprovalThresholdWrite(7500)).ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(new ApprovalThresholdWrite(0)).ShouldHaveValidationErrorFor(t => t.Amount);
        validator.TestValidate(new ApprovalThresholdWrite(1.234m)).ShouldHaveValidationErrorFor(t => t.Amount);
    }
}
