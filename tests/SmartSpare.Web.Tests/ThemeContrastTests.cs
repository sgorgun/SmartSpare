using System.Globalization;
using MudBlazor;
using SmartSpare.Web.Client.Layout;

namespace SmartSpare.Web.Tests;

/// <summary>
/// WCAG 2.1 AA contrast of both themes (#587): every text colour on the background it is drawn on, and every contrast text
/// on its coloured surface, at least 4.5:1 (relative luminance, WCAG 2.1 1.4.3).
/// </summary>
public sealed class ThemeContrastTests
{
    public static TheoryData<string, string, string> Pairs()
    {
        var light = SmartSpareTheme.Theme.PaletteLight;
        var dark = SmartSpareTheme.Theme.PaletteDark;
        var data = new TheoryData<string, string, string>();
        foreach (var (name, palette) in new (string, Palette)[] { ("light", light), ("dark", dark) })
        {
            data.Add($"{name}: text on background", Hex(palette.TextPrimary), Hex(palette.Background));
            data.Add($"{name}: text on surface", Hex(palette.TextPrimary), Hex(palette.Surface));
            data.Add($"{name}: secondary text on surface", Hex(palette.TextSecondary), Hex(palette.Surface));
            data.Add($"{name}: app bar", Hex(palette.AppbarText), Hex(palette.AppbarBackground));
            data.Add($"{name}: primary as text (links, text buttons) on surface", Hex(palette.Primary), Hex(palette.Surface));
            data.Add($"{name}: on primary", Hex(palette.PrimaryContrastText), Hex(palette.Primary));
            data.Add($"{name}: on secondary", Hex(palette.SecondaryContrastText), Hex(palette.Secondary));
            data.Add($"{name}: on error", Hex(palette.ErrorContrastText), Hex(palette.Error));
            data.Add($"{name}: on success", Hex(palette.SuccessContrastText), Hex(palette.Success));
            data.Add($"{name}: on warning", Hex(palette.WarningContrastText), Hex(palette.Warning));
            data.Add($"{name}: on info", Hex(palette.InfoContrastText), Hex(palette.Info));
        }

        data.Add("dark: drawer text", Hex(dark.DrawerText), Hex(dark.DrawerBackground));
        return data;
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void Every_text_meets_AA_contrast(string pair, string foreground, string background) =>
        Ratio(foreground, background).ShouldBeGreaterThanOrEqualTo(4.5, $"{pair}: {foreground} on {background}");

    private static string Hex(MudBlazor.Utilities.MudColor color) => color.Value[..7];

    private static double Ratio(string a, string b)
    {
        var (la, lb) = (Luminance(a), Luminance(b));
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static double Luminance(string hex)
    {
        double Channel(int offset)
        {
            var c = int.Parse(hex.AsSpan(1 + offset, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture) / 255.0;
            return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }

        return (0.2126 * Channel(0)) + (0.7152 * Channel(2)) + (0.0722 * Channel(4));
    }
}
