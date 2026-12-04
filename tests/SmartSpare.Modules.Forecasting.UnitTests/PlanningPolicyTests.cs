using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Modules.Forecasting.Domain.Planning;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Forecasting;

/// <summary>The planning policy's rules (STAGE_8_PLAN 5.1, PR 8g2a), the same bounds as the database's CHECKs and the form's.</summary>
public sealed class PlanningPolicyTests
{
    [Theory]
    [InlineData(0.950, 1.645)]
    [InlineData(0.975, 1.960)]
    [InlineData(0.900, 1.282)]
    [InlineData(0.800, 0.842)]
    [InlineData(0.999, 3.090)]
    public void The_safety_factor_is_the_normal_quantile_of_the_service_level(double serviceLevel, double z)
    {
        PlanningPolicy.ZOf((decimal)serviceLevel).ShouldBe((decimal)z);
        PlanningPolicy.Of((decimal)serviceLevel, 1, 12).Z.ShouldBe(z, 0.0005);
    }

    [Theory]
    [InlineData(0.800, 1, 4, true)]
    [InlineData(0.999, 4, 12, true)]
    [InlineData(0.799, 1, 12, false)]
    [InlineData(1.000, 1, 12, false)]
    [InlineData(0.9505, 1, 12, false)]
    [InlineData(0.950, 0, 12, false)]
    [InlineData(0.950, 5, 12, false)]
    [InlineData(0.950, 1, 3, false)]
    [InlineData(0.950, 1, 13, false)]
    public void A_policy_lies_within_the_bounds_the_form_and_the_database_share(double serviceLevel, int reviewWeeks, int horizonWeeks, bool valid)
    {
        PlanningPolicy.IsValid((decimal)serviceLevel, reviewWeeks, horizonWeeks).ShouldBe(valid);
        var result = new PlanningPolicyWriteValidator().Validate(new PlanningPolicyWrite((decimal)serviceLevel, reviewWeeks, horizonWeeks));
        result.IsValid.ShouldBe(valid, "the API contract's validator agrees with the domain");
        result.Errors.ShouldAllBe(e => e.ErrorMessage.StartsWith("The ", StringComparison.Ordinal), "every refusal is a plain-language sentence, never the library's default");
    }

    [Fact]
    public void A_change_reports_whether_anything_changed_and_refuses_invalid_values_without_touching_the_policy()
    {
        var policy = PlanningPolicy.Of(0.950m, 1, 12);

        policy.Change(0.950m, 1, 12).Value.ShouldBeFalse("the same values change nothing");
        policy.Change(0.975m, 2, 8).Value.ShouldBeTrue();
        (policy.ServiceLevel, policy.ReviewWeeks, policy.HorizonWeeks).ShouldBe((0.975m, (short)2, (short)8));

        policy.Change(0.4m, 2, 8).Error.ShouldBe(PlanningPolicy.Invalid);
        policy.ServiceLevel.ShouldBe(0.975m, "a refused change leaves the policy as it was");
    }

    [Fact]
    public void A_change_needs_the_version_read()
    {
        PlanningPolicy.CheckChange(null).ShouldBe(CatalogErrors.VersionRequired);
        PlanningPolicy.CheckChange(42u).ShouldBeNull();
    }

    [Fact]
    public void The_contract_limits_are_the_domain_limits()
    {
        (PlanningPolicyLimits.MinServiceLevel, PlanningPolicyLimits.MaxServiceLevel).ShouldBe((PlanningPolicy.MinServiceLevel, PlanningPolicy.MaxServiceLevel));
        (PlanningPolicyLimits.MinReviewWeeks, PlanningPolicyLimits.MaxReviewWeeks).ShouldBe((PlanningPolicy.MinReviewWeeks, PlanningPolicy.MaxReviewWeeks));
        (PlanningPolicyLimits.MinHorizonWeeks, PlanningPolicyLimits.MaxHorizonWeeks).ShouldBe((PlanningPolicy.MinHorizonWeeks, PlanningPolicy.MaxHorizonWeeks));
    }
}
