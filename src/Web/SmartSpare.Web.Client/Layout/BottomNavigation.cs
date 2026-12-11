namespace SmartSpare.Web.Client.Layout;

/// <summary>
/// The phone's bottom navigation (#604, Adaptive UI): home and the first areas the user may work in, in the menu's
/// order, within thumb reach; every other area stays in the drawer, which keeps all of them.
/// </summary>
public static class BottomNavigation
{
    /// <summary>At most five places fit a 390 px phone with 44 px targets and readable labels: home and four areas.</summary>
    public const int MaxAreas = 4;

    public static IReadOnlyList<NavigationArea> Pick(IReadOnlyList<NavigationArea> visible)
    {
        ArgumentNullException.ThrowIfNull(visible);
        return visible.Take(MaxAreas).ToList();
    }
}
