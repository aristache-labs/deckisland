using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using UI = DeckIsland.ModuleUi;

namespace DeckIsland.Timers;

// A countdown's border: a line round the whole card that is drawn out as time passes, clockwise from the top left.
// It is a dashed rounded rectangle, so only the dash changes per tick; nothing here owns a timer.
internal sealed class TimerBorder : Grid
{
    private const double Thickness = 2.5;
    private readonly Rectangle _line;
    private double _remaining = 1;
    private string _color = "";
    private bool _dim;

    internal TimerBorder(double radius)
    {
        IsHitTestVisible = false;
        _line = new Rectangle { RadiusX = radius, RadiusY = radius, Margin = new Thickness(Thickness / 2), StrokeThickness = Thickness,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false, Visibility = Visibility.Collapsed };
        Children.Add(_line);
        SizeChanged += (_, _) => Draw();
    }

    // remaining: the share of the line still drawn (1 full, 0 gone). dim: the idle look, a quiet full line.
    internal void Set(double remaining, string color, bool dim)
    {
        remaining = double.IsFinite(remaining) ? Math.Clamp(remaining, 0, 1) : 0;
        if (remaining == _remaining && color == _color && dim == _dim) return;
        if (color != _color || dim != _dim) _line.Stroke = UI.Brush(dim ? TimerVisuals.Tint(color, 0x66) : color);
        _remaining = remaining; _color = color; _dim = dim;
        Draw();
    }

    private void Draw()
    {
        double width = ActualWidth - Thickness, height = ActualHeight - Thickness;
        if (width <= 0 || height <= 0) return;
        double radius = Math.Min(_line.RadiusX, Math.Min(width, height) / 2);
        double perimeter = 2 * (width + height) - 8 * radius + 2 * Math.PI * radius;
        double length = _remaining * perimeter;
        if (length < 1) { _line.Visibility = Visibility.Collapsed; return; }
        _line.Visibility = Visibility.Visible;
        // Dash units are stroke widths. The dash starts where the time already spent ends and runs to the end of the path.
        _line.StrokeDashArray = new DoubleCollection { length / Thickness, 2 * perimeter / Thickness };
        _line.StrokeDashOffset = -(perimeter - length) / Thickness;
    }
}
