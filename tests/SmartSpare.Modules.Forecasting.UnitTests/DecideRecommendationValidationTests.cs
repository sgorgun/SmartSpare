using SmartSpare.Modules.Forecasting.Features.Recommendations;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// What a planner's decision on a recommendation must carry (UC01, #14), checked before the database: an acceptance needs
/// nothing more, an override a quantity above zero with at most three decimals and a reason, a rejection a reason.
/// </summary>
public sealed class DecideRecommendationValidationTests
{
    private static readonly DecideRecommendationCommandValidator Validator = new();

    [Theory]
    [InlineData("accept", null, null, true)]
    [InlineData("override", 12.5, "Customer order confirmed", true)]
    [InlineData("override", 0.0, "Customer order confirmed", false)]          // zero drops the proposal: reject it instead
    [InlineData("override", 1_000_000.0, "Bulk", false)]                       // below 1,000,000
    [InlineData("override", 1.0005, "Customer order confirmed", false)]     // at most three decimals
    [InlineData("override", 3.0, "", false)]                                   // an override says why
    [InlineData("override", null, "No quantity", false)]
    [InlineData("reject", null, "Supplier discontinued the part", true)]
    [InlineData("reject", null, "", false)]                                  // a rejection says why
    public void A_decision_carries_what_its_kind_needs(string decision, double? quantity, string? reason, bool valid)
    {
        var command = new DecideRecommendationCommand(7, decision, quantity is { } q ? (decimal)q : null, reason, 1);

        Validator.Validate(command).IsValid.ShouldBe(valid);
    }

    [Fact]
    public void An_override_reason_is_at_most_three_hundred_characters()
    {
        var result = Validator.Validate(new DecideRecommendationCommand(7, "override", 2, new string('r', 301), 1));

        result.Errors.ShouldHaveSingleItem().ErrorMessage.ShouldContain("300");
    }
}

