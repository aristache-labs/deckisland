namespace DeckIsland.Core;

public static class DockReplacementAppearance
{
    public static DockBarGlass EffectiveGlass(DockBarGlass selected, bool transparencyAllowed, bool refractionAvailable)
    {
        if (!transparencyAllowed) return DockBarGlass.Off;
        return selected == DockBarGlass.LiquidGlassPlus && !refractionAvailable ? DockBarGlass.Glass : selected;
    }

    public static double SurfaceOpacity(DockBarGlass glass, int transparency, bool transparencyAllowed, double backdropLight = 0)
    {
        if (!transparencyAllowed) return 1;
        double t = Math.Clamp(transparency, 0, 100) / 100.0;
        return glass switch
        {
            DockBarGlass.Off => 1 - t,
            DockBarGlass.Glass => 0.80 - 0.28 * t,
            DockBarGlass.LiquidGlassPlus => 0.34 + (0.44 - 0.19 * t) * Math.Clamp(backdropLight, 0, 1),
            _ => 1,
        };
    }

    /// <summary>How solid the background of a widget's expanded page is: its own setting, or as the bar's surface.</summary>
    public static double WidgetOpacity(DockReplacementSettings settings, DockBarGlass glass, bool transparencyAllowed) =>
        settings.WidgetOpacityFollowsBar ? SurfaceOpacity(glass, settings.Transparency, transparencyAllowed) : Math.Clamp(settings.WidgetOpacity, 0, 100) / 100.0;

    public static (int Width, int Height) AppMark(DockIndicator indicator, bool active) => indicator switch
    {
        DockIndicator.LargeDot => active ? (18, 4) : (6, 6),
        DockIndicator.Line => active ? (16, 3) : (8, 3),
        _ => active ? (16, 3) : (3, 3),
    };
}
