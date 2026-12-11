using SmartSpare.Web.Client.Layout;

namespace SmartSpare.Web.Tests;

/// <summary>Device detection (#604): the form factor, orientation, aspect ratio and density the layout uses.</summary>
public sealed class DeviceProfileTests
{
    [Theory]
    [InlineData(390, 844, 3, true, true, FormFactor.Phone, true)]        // phone in portrait
    [InlineData(844, 390, 3, false, true, FormFactor.Phone, false)]      // the same phone turned: still a phone, no bottom bar
    [InlineData(820, 1180, 2, true, true, FormFactor.Tablet, false)]     // tablet in portrait
    [InlineData(1180, 820, 2, false, true, FormFactor.Tablet, false)]    // tablet in landscape: a touch screen below lg
    [InlineData(1440, 900, 2, false, false, FormFactor.Desktop, false)]  // desktop with a mouse
    [InlineData(720, 450, 4, false, false, FormFactor.Tablet, false)]    // that desktop at 200 % zoom
    [InlineData(500, 800, 1, true, false, FormFactor.Phone, true)]       // a narrow desktop window takes the phone layout
    [InlineData(344, 882, 2.625, true, true, FormFactor.Phone, true)]    // Galaxy Z Fold5 folded
    [InlineData(690, 829, 2.625, true, true, FormFactor.Tablet, false)]  // Galaxy Z Fold5 unfolded
    [InlineData(1114, 720, 2.5, false, true, FormFactor.Tablet, false)]  // Surface Duo spanned
    public void The_form_factor_follows_the_width_the_pointer_and_the_short_side(
        double width, double height, double ratio, bool portrait, bool coarse, FormFactor expected, bool bottomNavigation)
    {
        var profile = DeviceProfiles.Classify(new DeviceReading(width, height, ratio, portrait, coarse));

        profile.FormFactor.ShouldBe(expected);
        profile.BottomNavigation.ShouldBe(bottomNavigation);
        profile.Touch.ShouldBe(coarse);
    }

    [Fact]
    public void The_profile_carries_the_aspect_ratio_and_the_density_onto_the_page()
    {
        var phone = DeviceProfiles.Classify(new DeviceReading(390, 844, 3, true, true));
        var screen = DeviceProfiles.Classify(new DeviceReading(2560, 1440, 1, false, false));

        phone.AspectRatio.ShouldBe(0.462);
        phone.Density.ShouldBe("high");
        screen.Density.ShouldBe("standard");
        phone.Attributes.ShouldBe(new Dictionary<string, string>
        {
            ["formFactor"] = "phone",
            ["orientation"] = "portrait",
            ["density"] = "high",
            ["bottomNav"] = "true",
        });
        screen.Attributes["formFactor"].ShouldBe("desktop");
        screen.Attributes["orientation"].ShouldBe("landscape");
    }

    [Fact]
    public void A_reading_without_a_size_or_ratio_still_gives_a_profile()
    {
        var profile = DeviceProfiles.Classify(new DeviceReading(0, 0, 0, true, false));

        profile.FormFactor.ShouldBe(FormFactor.Phone);
        profile.PixelRatio.ShouldBe(1);
        profile.AspectRatio.ShouldBe(1);
    }
}
