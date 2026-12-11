namespace SmartSpare.Web.Client.Layout;

/// <summary>The in-app text scale (#604, Adaptive UI): the root font size, which every rem size of the layout follows.</summary>
public enum TextScale
{
    Small,
    Normal,
    Large,
}

/// <summary>The stored names and root sizes of <see cref="TextScale"/>; anything unknown is <see cref="TextScale.Normal"/>.</summary>
public static class TextScales
{
    public static IReadOnlyList<TextScale> All { get; } = [TextScale.Small, TextScale.Normal, TextScale.Large];

    public static string Name(TextScale scale) => scale switch
    {
        TextScale.Small => "small",
        TextScale.Large => "large",
        _ => "normal",
    };

    public static TextScale Parse(string? stored) => stored switch
    {
        "small" => TextScale.Small,
        "large" => TextScale.Large,
        _ => TextScale.Normal,
    };

    /// <summary>The root font size as a share of the browser's own (app.css): 87.5 %, 100 % and 125 %.</summary>
    public static decimal RootSize(TextScale scale) => scale switch
    {
        TextScale.Small => 0.875m,
        TextScale.Large => 1.25m,
        _ => 1m,
    };
}
