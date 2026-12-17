using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using G = DeckIsland.Core.DockReplacementGithub;

namespace DeckIsland;

// The GitHub widget's two faces, drawn the same on the bar and on Settings → Dock → Widgets' version cards (with a sample there):
// today's square in its shade beside the count, and the Overview's star, pull request and issue each beside its count.
internal static class DockGithubFaces
{
    // GitHub's greens for the four shades.
    private static readonly Brush[] Shades = [.. new[] { 0x0E4429, 0x006D32, 0x26A641, 0x39D353 }.Select(c =>
    {
        var b = new SolidColorBrush(Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c)); b.Freeze(); return (Brush)b;
    })];

    private static TextBlock Figure(string text, Brush ink, double k)
    {
        var t = new TextBlock { Text = text, FontSize = 12.5 * k, FontWeight = FontWeights.SemiBold, Foreground = ink, VerticalAlignment = VerticalAlignment.Center };
        t.Typography.NumeralAlignment = FontNumeralAlignment.Tabular;
        return t;
    }

    private static StackPanel Pair(FrameworkElement glyph, string text, Brush ink, double k, double gap) => new()
    {
        Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center,
        Children = { glyph, Figure(text, ink, k).Also(t => t.Margin = new Thickness(gap * k, 0, 0, 0)) },
    };

    internal static FrameworkElement Today(int count, int level, Brush ink, double k, bool highContrast)
    {
        var square = new Rectangle { Width = 10 * k, Height = 10 * k, RadiusX = 2.5 * k, RadiusY = 2.5 * k, VerticalAlignment = VerticalAlignment.Center };
        if (level == 0) { square.Fill = ink; square.Opacity = 0.18; } else square.Fill = highContrast ? ink : Shades[Math.Clamp(level, 1, 4) - 1];
        return Pair(square, count.ToString(CultureInfo.CurrentCulture), ink, k, 5);
    }

    internal static FrameworkElement Overview(long stars, long prs, long issues, Brush ink, double k)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        FrameworkElement[] glyphs = [Star(ink, k), Pull(ink, k), Issue(ink, k)];
        long[] counts = [stars, prs, issues];
        for (int i = 0; i < 3; i++)
        {
            var pair = Pair(glyphs[i], G.CompactCount(counts[i]), ink, k, 3);
            if (i > 0) pair.Margin = new Thickness(8 * k, 0, 0, 0);
            row.Children.Add(pair);
        }
        return row;
    }

    // Each glyph drawn on a 12 x 12 grid, scaled to the widget's size.
    private static Viewbox Glyph(double k, params UIElement[] parts)
    {
        var canvas = new Canvas { Width = 12, Height = 12 };
        foreach (var p in parts) canvas.Children.Add(p);
        return new Viewbox { Width = 12 * k, Height = 12 * k, Child = canvas, VerticalAlignment = VerticalAlignment.Center };
    }

    private static System.Windows.Shapes.Path Stroke(string data, Brush ink) => new()
    {
        Data = Geometry.Parse(data), Stroke = ink, StrokeThickness = 1.25, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
    };

    private static System.Windows.Shapes.Path Ring(double cx, double cy, double r, Brush ink) => Stroke($"M{cx - r},{cy} a{r},{r} 0 1 0 {2 * r},0 a{r},{r} 0 1 0 {-2 * r},0", ink);

    // A filled five-pointed star.
    private static Viewbox Star(Brush ink, double k)
    {
        var points = string.Join(" ", Enumerable.Range(0, 10).Select(i =>
        {
            double r = i % 2 == 0 ? 5.8 : 2.6, a = -Math.PI / 2 + i * Math.PI / 5;
            return $"{(6 + r * Math.Cos(a)).ToString("0.##", CultureInfo.InvariantCulture)},{(6.4 + r * Math.Sin(a)).ToString("0.##", CultureInfo.InvariantCulture)}";
        }));
        return Glyph(k, new System.Windows.Shapes.Path { Data = Geometry.Parse($"M{points}Z"), Fill = ink, Stroke = ink, StrokeThickness = 0.8, StrokeLineJoin = PenLineJoin.Round });
    }

    // An open pull request: the branch on the left, the merge arrow coming over from the right.
    private static Viewbox Pull(Brush ink, double k) => Glyph(k,
        Ring(3, 2.5, 1.5, ink), Ring(3, 9.5, 1.5, ink), Stroke("M3,4 V8", ink), Ring(9, 9.5, 1.5, ink),
        Stroke("M9,8 V5.5 A2,2 0 0 0 7,3.5 H5.5 M6.75,2.25 L5.5,3.5 L6.75,4.75", ink));

    // An open issue: a ring with a dot.
    private static Viewbox Issue(Brush ink, double k) => Glyph(k,
        Ring(6, 6, 4.9, ink), new Ellipse { Width = 2.8, Height = 2.8, Fill = ink }.Also(e => { Canvas.SetLeft(e, 4.6); Canvas.SetTop(e, 4.6); }));

    internal static T Also<T>(this T value, Action<T> act) { act(value); return value; }
}
