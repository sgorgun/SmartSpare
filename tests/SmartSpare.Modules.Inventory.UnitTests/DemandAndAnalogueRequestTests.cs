using SmartSpare.ApiContracts.Inventory;
using SmartSpare.Modules.Inventory.Features.PartAnalogues;

namespace SmartSpare.Modules.Inventory;

/// <summary>
/// The requests of exceptional demand (US08) and of the direct analogues lookup, checked before the database: a flag names
/// its movement and a reason of 5 to 300 characters; a lookup asks for 1 to 100 real parts at one real hub.
/// </summary>
public sealed class DemandAndAnalogueRequestTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(42, "One-off export order", true)]
    [InlineData(0, "One-off export order", false)]   // a movement id is positive
    [InlineData(42, "  ok  ", false)]                 // the trimmed reason has at least five characters
    [InlineData(42, "", false)]
    public void A_flag_names_its_movement_and_says_why(long movementId, string reason, bool valid)
    {
        new ExceptionalDemandChangeValidator().Validate(new ExceptionalDemandChange(movementId, At, reason)).IsValid.ShouldBe(valid);
    }

    [Fact]
    public void A_flag_reason_is_at_most_three_hundred_characters()
    {
        new ExceptionalDemandChangeValidator().Validate(new ExceptionalDemandChange(42, At, new string('r', 301))).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void A_direct_analogue_lookup_asks_for_one_to_a_hundred_real_parts_at_a_real_hub()
    {
        var validator = new GetDirectAnaloguesQueryValidator();

        validator.Validate(new GetDirectAnaloguesQuery([1, 2, 3], 3)).IsValid.ShouldBeTrue();
        validator.Validate(new GetDirectAnaloguesQuery([], 3)).IsValid.ShouldBeFalse();
        validator.Validate(new GetDirectAnaloguesQuery(Enumerable.Range(1, GetDirectAnaloguesQueryValidator.MaxParts + 1).Select(i => (long)i).ToList(), 3))
            .IsValid.ShouldBeFalse();
        validator.Validate(new GetDirectAnaloguesQuery([1, 0], 3)).IsValid.ShouldBeFalse();
        validator.Validate(new GetDirectAnaloguesQuery([1], 0)).IsValid.ShouldBeFalse();
    }
}
