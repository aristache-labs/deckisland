namespace DeckIsland.Core;

public static class DockReplacementLayout
{
    // Measurements are in WPF device-independent units.
    public const int FloatingGap = 4;
    public const int BarPadding = 4;
    public const int ItemGap = 6;
    public const int MinWidgetSpacing = 0, MaxWidgetSpacing = 24;
    public const int MinHeight = 32, MaxHeight = 64;
    public const int MinIconSize = 16, MaxIconSize = 40;
    public const int MinWidgetScale = 75, MaxWidgetScale = 125;

    public static int FitIcon(int height, int requested) => Math.Min(requested, height - 12);

    public static double WidgetFactor(int height, int iconSize, int scale)
    {
        double iconFactor = FitIcon(height, iconSize) / 24.0;
        double minimum = Math.Min(0.75, iconFactor);
        double maximum = FitIcon(height, MaxIconSize) / 24.0;
        return Math.Clamp(iconFactor * scale / 100, minimum, maximum);
    }

    /// <summary>The hover fill's distance from a bar item's sides and ends: 4 round it, or a 2 ring where what it shows (8 in from the sides) nearly fills the bar.</summary>
    public static (double X, double Y) StateInset(double height, double body)
    {
        double room = Math.Max(0, (height - body) / 2);
        return room < 6 ? (6, Math.Max(0, room - 2)) : (4, 4);
    }

    public static int EdgeGap(DockBarShape shape) => shape == DockBarShape.Docked ? 0 : FloatingGap;
    public static int SideGap(DockBarShape shape) => shape == DockBarShape.Capsule ? 0 : EdgeGap(shape);
    public static double CornerRadius(DockBarShape shape, int height) => shape switch
    {
        DockBarShape.Docked => 0,
        DockBarShape.Capsule => height / 2.0,
        _ => 12,
    };

    // Hold the center at the physical midpoint until a side needs that space.
    // The WPF panel clips the row if the measured items cannot all fit.
    public static double CenterStart(double width, double left, double center, double right)
    {
        double latest = width - right - center;
        return Math.Clamp((width - center) / 2, left, Math.Max(left, latest));
    }
}
