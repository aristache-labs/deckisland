using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using DeckIsland.Core;

namespace DeckIsland;

// Native backdrop for surfaces that have their own HWND, using the island's glass recipe.
internal static class FloatingGlass
{
    internal static bool Show(GlassSurface surface, FrameworkElement element, Rect body, CornerRadius corners,
        double shoulder, PanelLook look, double opacity, int clarity)
    {
        if (!PanelTheme.GlassAvailable || look.Current.Effects.Glass is null || body.Width < 2 || body.Height < 2
            || PresentationSource.FromVisual(element) is not HwndSource source)
        { surface.Hide(); return false; }
        Point origin = element.PointToScreen(body.TopLeft), along = element.PointToScreen(body.TopRight);
        Point depth = element.PointToScreen(body.BottomLeft), end = element.PointToScreen(body.BottomRight);
        int x = (int)Math.Floor(Math.Min(Math.Min(origin.X, along.X), Math.Min(depth.X, end.X)));
        int y = (int)Math.Floor(Math.Min(Math.Min(origin.Y, along.Y), Math.Min(depth.Y, end.Y)));
        int right = (int)Math.Ceiling(Math.Max(Math.Max(origin.X, along.X), Math.Max(depth.X, end.X)));
        int bottom = (int)Math.Ceiling(Math.Max(Math.Max(origin.Y, along.Y), Math.Max(depth.Y, end.Y)));
        var layout = GlassBoundaryMath.Measure(body.Width, body.Height, shoulder,
            corners.TopLeft, corners.TopRight, corners.BottomRight, corners.BottomLeft, 0);
        var at = (X: origin.X - x, Y: origin.Y - y);
        var clip = GlassBoundaryMath.TryRoundedClip(layout, at, (along.X - x, along.Y - y), (depth.X - x, depth.Y - y), out var rounded)
            ? rounded : (GlassBoundaryMath.GlassClip?)null;
        Vector u = (along - origin) / body.Width, v = (depth - origin) / body.Height;
        var outline = new GlassSurface.Outline(layout, new((float)u.X, (float)u.Y, (float)v.X, (float)v.Y, (float)at.X, (float)at.Y));
        return surface.Show(source.Handle, new Int32Rect(x, y, right - x, bottom - y), clip, outline, opacity,
            MaterialFor(look.Current.IsDark, clarity), out _);
    }

    internal static GlassSurface.Material MaterialFor(bool dark, int clarity)
    {
        double u = GlassClarityPolicy.Unit(clarity);
        // Floating surfaces have no backdrop sample; use the same clarity weighting as the island with unknown tails.
        var night = GlassClarityPolicy.For(u, true, 1, 0, confidence: 0, openness: 0);
        var day = GlassClarityPolicy.For(u, false, 1, 0, confidence: 0, openness: 0);
        return new(night.Veil, day.Veil, dark ? 0 : 1, night.Tint, night.Saturation);
    }

    internal static Action? Attach(Border? chrome, FrameworkElement? anchor)
    {
        if (chrome is null || anchor is null || !PanelTheme.GlassAvailable) return null;
        var look = PanelLook.Of(anchor);
        if (look.Current.Effects.Glass is null) return null;
        var surface = new GlassSurface();
        Brush? background = chrome.Background;
        bool clear = false;
        (Point Position, Point End, CornerRadius Corners, double Opacity, int Look, int Clarity)? last = null;
        void Restore()
        {
            if (clear) chrome.SetCurrentValue(Border.BackgroundProperty, background);
            clear = false;
        }
        void Update(object? sender, EventArgs args)
        {
            if (!chrome.IsVisible || PresentationSource.FromVisual(chrome) is null)
            {
                last = null;
                surface.Hide();
                Restore();
                return;
            }
            int clarity = (Window.GetWindow(anchor) as MainWindow)?.PanelSettings.GlassTransparency
                ?? Soft.ActiveSettings?.Invoke()?.GlassTransparency ?? GlassMaterial.DefaultTransparency;
            var frame = (chrome.PointToScreen(new Point()), chrome.PointToScreen(new Point(chrome.ActualWidth, chrome.ActualHeight)),
                chrome.CornerRadius, chrome.Opacity, look.Generation, clarity);
            if (last == frame) return;
            last = frame;
            bool shown = Show(surface, chrome, new Rect(chrome.RenderSize), chrome.CornerRadius, 0, look, chrome.Opacity, clarity);
            if (shown && !clear)
            {
                chrome.SetCurrentValue(Border.BackgroundProperty, Brushes.Transparent);
                clear = true;
            }
            else if (!shown) Restore();
        }
        surface.Lost += Restore;
        CompositionTarget.Rendering += Update;
        return () =>
        {
            CompositionTarget.Rendering -= Update;
            surface.Dispose();
            Restore();
        };
    }
}
