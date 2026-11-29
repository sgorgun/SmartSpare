namespace SmartSpare.SharedKernel;

/// <summary>
/// The one masking rule (STAGE_7_PLAN 14.7): initials, every word one letter and a full stop, never the full first name;
/// the same results as <c>util.mask_name</c> (T03 asserts "T. R." and "T. C." on the database side).
/// </summary>
public sealed class PersonalDataTests
{
    [Theory]
    [InlineData("Tomas Radzevičius", "T. R.")]
    [InlineData("Jonas Petraitis", "J. P.")]
    [InlineData("  Ona   Butkus ", "O. B.")]
    [InlineData("Žalioji Lanka ŽŪB", "Ž. L. Ž.")]
    [InlineData("Agro", "A.")]
    public void A_name_is_masked_to_initials(string name, string masked) => PersonalData.MaskName(name).ShouldBe(masked);

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void An_empty_name_stays_empty(string? name) => PersonalData.MaskName(name).ShouldBeNull();
}
