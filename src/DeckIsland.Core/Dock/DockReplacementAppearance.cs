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

// Liquid Glass +'s edge, after DeskBox's (MIT, github.com/revival0503/DeskBox): a bevel that bends what is behind it, splits
// its colours a little and catches a light from the top left. Depends on the pixel's place only, so it is worked out once.
public static class DockGlassEdge
{
    // edge: distance inside the outline, in DIPs; (nx, ny): its outward normal. Travel and Split are in DIPs (red reads at
    // Travel + Split, blue at Travel - Split); Light > 0 mixes toward white, < 0 toward black.
    public static (double Travel, double Split, double Light) At(double edge, double nx, double ny, double height, double corner,
        double refraction, double rim)
    {
        double bevel = Math.Min(height * .30, Math.Max(15, corner * 1.15));
        double t = Math.Clamp(1 - edge / Math.Max(1, bevel), 0, 1);
        double travel = 20 * refraction * t * t * (.4 + .6 * t);
        double split = 2.2 * refraction * t * t * t;

        double facing = -.707 * (nx + ny);
        double shine = 0;
        if (edge < 3)
        {
            double profile = Math.Exp(-Math.Pow((edge - .85) / .95, 2));
            double lit = Math.Pow(Math.Max(facing, 0), 1.8), back = .78 * Math.Pow(Math.Max(-facing, 0), 2.2);
            shine = .42 * rim * profile * (.24 + .76 * lit + .68 * back);
        }
        double depth = Math.Exp(-Math.Pow((edge - 5.5) / 4.2, 2)) * facing;
        double light = depth > 0 ? shine + .14 * rim * depth : shine > 0 ? shine : .10 * rim * depth;
        return (travel, split, Math.Min(light, .96));
    }
}
