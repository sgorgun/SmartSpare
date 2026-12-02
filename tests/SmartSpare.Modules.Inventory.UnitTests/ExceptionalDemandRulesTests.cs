using SmartSpare.ApiContracts.Inventory;
using SmartSpare.Modules.Inventory.Domain.Stock;

namespace SmartSpare.Modules.Inventory.UnitTests;

/// <summary>When a demand line may be flagged or unflagged as exceptional (US08, #104), as the database checks it too.</summary>
public sealed class ExceptionalDemandRulesTests
{
    [Theory]
    [InlineData(false, false, false, "Inventory.DemandLineNotFound")]
    [InlineData(true, false, false, "Inventory.NotDemand")]
    [InlineData(true, true, true, "Inventory.DemandAlreadyFlagged")]
    public void A_line_is_flagged_only_if_it_exists_is_demand_and_is_not_flagged_yet(bool exists, bool isDemand, bool isFlagged, string code) =>
        ExceptionalDemandRules.CanFlag(exists, isDemand, isFlagged).Error.Code.ShouldBe(code);

    [Fact]
    public void An_unflagged_demand_line_may_be_flagged_and_a_flagged_one_unflagged()
    {
        ExceptionalDemandRules.CanFlag(exists: true, isDemand: true, isFlagged: false).IsSuccess.ShouldBeTrue();
        ExceptionalDemandRules.CanUnflag(exists: true, isFlagged: true).IsSuccess.ShouldBeTrue();
        ExceptionalDemandRules.CanUnflag(exists: true, isFlagged: false).Error.Code.ShouldBe("Inventory.DemandNotFlagged");
        ExceptionalDemandRules.CanUnflag(exists: false, isFlagged: false).Error.Code.ShouldBe("Inventory.DemandLineNotFound");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    [InlineData(" four ")]
    public void A_reason_of_fewer_than_five_characters_is_refused_as_the_database_does(string? reason) =>
        ExceptionalDemandRules.Reason(reason).Error.Code.ShouldBe("Inventory.ReasonRequired");

    [Fact]
    public void The_reason_is_trimmed_and_capped_at_300_characters()
    {
        ExceptionalDemandRules.Reason("  One-off export order ").Value.ShouldBe("One-off export order");
        ExceptionalDemandRules.Reason(new string('x', 301)).IsFailure.ShouldBeTrue();
        ExceptionalDemandRules.MinReasonLength.ShouldBe(ExceptionalDemandLimits.MinReasonLength, "the API contract and the domain agree");
        ExceptionalDemandRules.MaxReasonLength.ShouldBe(ExceptionalDemandLimits.MaxReasonLength);
    }
}
