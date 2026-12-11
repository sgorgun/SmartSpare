namespace SmartSpare.Web.Client.Layout;

/// <summary>What the browser reports about the screen (wwwroot/js/device.js): the CSS viewport, the device pixel ratio,
/// the orientation and whether the primary pointer is coarse (a finger).</summary>
public sealed record DeviceReading(double Width, double Height, double PixelRatio, bool Portrait, bool Coarse);

/// <summary>The form factor the layout adapts to.</summary>
public enum FormFactor
{
    Phone,
    Tablet,
    Desktop,
}

/// <summary>
/// The device as the layout uses it (#604, Adaptive UI): its form factor, orientation, aspect ratio and pixel density. The
/// layout uses it explicitly: the bottom navigation is shown on a phone in portrait only, and <c>data-density</c> on
/// <c>&lt;html&gt;</c> lets app.css draw hairlines at the device's real pixel on a high-density screen.
/// </summary>
public sealed record DeviceProfile(FormFactor FormFactor, bool Portrait, double AspectRatio, double PixelRatio, bool Touch)
{
    /// <summary>The phone's bottom navigation: a phone held upright, the thumb at the bottom of the screen.</summary>
    public bool BottomNavigation => FormFactor == FormFactor.Phone && Portrait;

    /// <summary>"high" from two device pixels per CSS pixel (phones, tablets, most laptops), otherwise "standard".</summary>
    public string Density => PixelRatio >= 2 ? "high" : "standard";

    /// <summary>The data attributes written onto &lt;html&gt; (data-form-factor, data-orientation, data-density, data-bottom-nav).</summary>
    public IReadOnlyDictionary<string, string> Attributes => new Dictionary<string, string>
    {
        ["formFactor"] = FormFactor.ToString().ToLowerInvariant(),
        ["orientation"] = Portrait ? "portrait" : "landscape",
        ["density"] = Density,
        ["bottomNav"] = BottomNavigation ? "true" : "false",
    };
}

/// <summary>Decides the <see cref="DeviceProfile"/> of a <see cref="DeviceReading"/>; pure, so it is unit-tested.</summary>
public static class DeviceProfiles
{
    /// <summary>MudBlazor's sm breakpoint: below it the layout is a phone's.</summary>
    public const double Small = 600;

    /// <summary>MudBlazor's md breakpoint: from it the drawer is docked beside the content.</summary>
    public const double Medium = 960;

    /// <summary>MudBlazor's lg breakpoint: a touch screen narrower than this is a tablet, not a desktop.</summary>
    public const double Large = 1280;

    public static DeviceProfile Classify(DeviceReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        var width = Math.Max(reading.Width, 1);
        var height = Math.Max(reading.Height, 1);
        var shortSide = Math.Min(width, height);
        var pixelRatio = reading.PixelRatio > 0 ? reading.PixelRatio : 1;
        return new DeviceProfile(Form(width, shortSide, reading.Coarse), reading.Portrait, Math.Round(width / height, 3), pixelRatio, reading.Coarse);
    }

    private static FormFactor Form(double width, double shortSide, bool coarse)
    {
        if (width < Small || (coarse && shortSide < Small))
        {
            return FormFactor.Phone;    // narrow, or a touch screen whose short side is a phone's (a phone turned)
        }

        return width < Medium || (coarse && width < Large)
            ? FormFactor.Tablet         // the drawer over the content, or a touch screen below lg
            : FormFactor.Desktop;
    }
}
