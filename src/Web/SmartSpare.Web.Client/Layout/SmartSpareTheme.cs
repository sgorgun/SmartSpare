using MudBlazor;

namespace SmartSpare.Web.Client.Layout;

/// <summary>
/// The MudBlazor theme, light and dark (#587). Every colour used for text or on coloured surfaces has a contrast ratio of
/// at least 4.5:1 against its background (WCAG 2.1 AA): on the light theme white on the primary (#0D47A1) is 8.6:1, on
/// secondary (#00695C) 6.3:1, on error (#B71C1C) 6.6:1, on success (#1B5E20) 7.9:1, and the warning text (#7A4100) on
/// white 7.4:1; on the dark theme the colours are light tints with near-black text on them, and the text is light on
/// #121212 and #1E1E1E. <c>ThemeContrastTests</c> computes every pair.
/// </summary>
public static class SmartSpareTheme
{
    public static MudTheme Theme { get; } = new()
    {
        PaletteLight = new PaletteLight
        {
            Primary = "#0D47A1",
            PrimaryContrastText = "#FFFFFF",
            Secondary = "#00695C",
            SecondaryContrastText = "#FFFFFF",
            AppbarBackground = "#0D47A1",
            AppbarText = "#FFFFFF",
            Error = "#B71C1C",
            ErrorContrastText = "#FFFFFF",
            Success = "#1B5E20",
            SuccessContrastText = "#FFFFFF",
            Warning = "#7A4100",
            WarningContrastText = "#FFFFFF",
            Info = "#01579B",
            InfoContrastText = "#FFFFFF",
            TextPrimary = "#1A1A1A",
            TextSecondary = "#4A4A4A",
        },
        PaletteDark = new PaletteDark
        {
            Primary = "#90CAF9",
            PrimaryContrastText = "#0A0A0A",
            Secondary = "#80CBC4",
            SecondaryContrastText = "#0A0A0A",
            Background = "#121212",
            Surface = "#1E1E1E",
            DrawerBackground = "#1A1A1A",
            DrawerText = "#E6E6E6",
            DrawerIcon = "#E6E6E6",
            AppbarBackground = "#102A43",
            AppbarText = "#FFFFFF",
            Error = "#EF9A9A",
            ErrorContrastText = "#0A0A0A",
            Success = "#A5D6A7",
            SuccessContrastText = "#0A0A0A",
            Warning = "#FFCC80",
            WarningContrastText = "#0A0A0A",
            Info = "#81D4FA",
            InfoContrastText = "#0A0A0A",
            TextPrimary = "#E6E6E6",
            TextSecondary = "#B3B3B3",
            ActionDefault = "#E0E0E0",
        },
        Typography = new Typography
        {
            // System fonts: no web-font download, so the CSP needs no font host (STAGE_3_PLAN 8.7).
            Default = new DefaultTypography { FontFamily = ["system-ui", "-apple-system", "Segoe UI", "Roboto", "Helvetica", "Arial", "sans-serif"] },
        },
    };
}
