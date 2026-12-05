using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DeckIsland.Core;

namespace DeckIsland;

// One bar per day of the range, stacked by source (largest at the bottom); hovering a bar shows its day in the tooltip.
internal sealed class UsageHistoryChart : FrameworkElement
{
    private DateTime _start;
    private List<(DateTime Date, (string Colour, double Value)[] Parts, string Tip)> _days = [];
    private Brush _axis = Brushes.Gray;
    private int _hover = -1;

    internal UsageHistoryChart() { MinHeight = 200; ToolTipService.SetInitialShowDelay(this, 0); ToolTipService.SetShowDuration(this, 60_000); }

    internal void Set(DateTime start, IEnumerable<(DateTime Date, (string Colour, double Value)[] Parts, string Tip)> days, string axisColour)
    {
        _start = start; _days = days.ToList(); _axis = UI.Brush(axisColour); _hover = -1; ToolTip = null; InvalidateVisual();
    }

    private int Slots => _days.Count == 0 ? 0 : (_days[^1].Date - _start).Days + 1;
    private int IndexAt(double x) => Slots == 0 ? -1 : Math.Clamp((int)(x / (ActualWidth / Slots)), 0, Slots - 1);

    protected override void OnMouseMove(System.Windows.Input.MouseEventArgs e)
    {
        var slot = IndexAt(e.GetPosition(this).X);
        var day = slot < 0 ? -1 : _days.FindIndex(d => (d.Date - _start).Days == slot);
        if (day == _hover) return;
        _hover = day; ToolTip = day < 0 ? null : _days[day].Tip; InvalidateVisual();
    }

    protected override void OnMouseLeave(System.Windows.Input.MouseEventArgs e) { _hover = -1; ToolTip = null; InvalidateVisual(); }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
        if (_days.Count == 0 || ActualWidth < 20) return;
        double top = 6, bottom = 18, plot = ActualHeight - top - bottom, slot = ActualWidth / Slots;
        double max = Math.Max(1, _days.Max(d => d.Parts.Sum(p => p.Value)));
        var pen = new Pen(_axis, 1) { DashStyle = DashStyles.Dot }; pen.Freeze();
        dc.DrawLine(pen, new Point(0, ActualHeight - bottom + .5), new Point(ActualWidth, ActualHeight - bottom + .5));
        for (int i = 0; i < _days.Count; i++)
        {
            var (date, parts, _) = _days[i];
            double x = (date - _start).Days * slot, width = Math.Max(1, slot - (slot > 6 ? 2 : 0)), y = ActualHeight - bottom;
            foreach (var (colour, value) in parts.OrderByDescending(p => p.Value))
            {
                double h = value / max * plot;
                if (h <= 0) continue;
                var brush = UI.Brush(colour);
                dc.DrawRectangle(i == _hover ? brush : Dim(colour), null, new Rect(x + (slot - width) / 2, y - h, width, h));
                y -= h;
            }
        }
        Label(dc, _start.ToString("d", CultureInfo.CurrentCulture), 0, false);
        Label(dc, _start.AddDays(Slots - 1).ToString("d", CultureInfo.CurrentCulture), ActualWidth, true);
        Label(dc, UsageHistory.Compact(max), 0, false, top);
    }

    private static Brush Dim(string colour)
    {
        var c = (Color)ColorConverter.ConvertFromString(colour); c.A = 205;
        var brush = new SolidColorBrush(c); brush.Freeze(); return brush;
    }

    private void Label(DrawingContext dc, string text, double x, bool right, double? y = null)
    {
        var label = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 10, _axis, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(label, new Point(right ? x - label.Width : x, y ?? ActualHeight - 14));
    }
}

// A line of values with its last point marked; the summary cards' trend.
internal sealed class UsageHistorySpark : FrameworkElement
{
    private double[] _values = [];
    private Brush _brush = Brushes.Gray;
    internal UsageHistorySpark() { Height = 22; }

    internal void Set(IEnumerable<double> values, string colour) { _values = values.ToArray(); _brush = UI.Brush(colour); InvalidateVisual(); }

    protected override void OnRender(DrawingContext dc)
    {
        if (_values.Length < 2 || ActualWidth < 4) return;
        double max = Math.Max(1e-9, _values.Max()), min = _values.Min(), range = Math.Max(1e-9, max - min);
        Point At(int i) => new(i * (ActualWidth - 3) / (_values.Length - 1) + 1.5, 2 + (1 - (_values[i] - min) / range) * (ActualHeight - 4));
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(At(0), false, false);
            for (int i = 1; i < _values.Length; i++) g.LineTo(At(i), true, true);
        }
        geometry.Freeze();
        dc.DrawGeometry(null, new Pen(_brush, 1.5) { LineJoin = PenLineJoin.Round }, geometry);
        dc.DrawEllipse(_brush, null, At(_values.Length - 1), 2, 2);
    }
}
