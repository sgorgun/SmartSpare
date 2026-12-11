using SmartSpare.Web.Client.Layout;

namespace SmartSpare.Web.Tests;

/// <summary>The in-app text scale (#604): its stored names, its root sizes and the default for anything unknown.</summary>
public sealed class TextScaleTests
{
    [Theory]
    [InlineData(TextScale.Small, "small", 0.875)]
    [InlineData(TextScale.Normal, "normal", 1.0)]
    [InlineData(TextScale.Large, "large", 1.25)]
    public void Each_scale_round_trips_through_its_stored_name_and_has_its_root_size(TextScale scale, string name, double root)
    {
        TextScales.Name(scale).ShouldBe(name);
        TextScales.Parse(name).ShouldBe(scale);
        TextScales.RootSize(scale).ShouldBe((decimal)root);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("huge")]
    [InlineData("LARGE")]
    public void Anything_not_stored_by_the_app_is_the_normal_scale(string? stored) =>
        TextScales.Parse(stored).ShouldBe(TextScale.Normal);

    [Fact]
    public void The_menu_offers_the_scales_from_small_to_large() =>
        TextScales.All.ShouldBe([TextScale.Small, TextScale.Normal, TextScale.Large]);
}
