using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DeckIsland.Core;

namespace DeckIsland;

internal sealed record UsageHistoryPoint((string Colour, double Value)[] Parts, double? Line, string Tip);

internal sealed class UsageHistoryChart(DateTime start, UsageHistoryPoint[] days, Func<double, string> format,
    string axis, string rule, string line, bool performance = false, double? baseline = null) : FrameworkElement
{
    private int _hover = -1;
    private int _selected = -1;
    private readonly ToolTip _keyTip = new() { Placement = System.Windows.Controls.Primitives.PlacementMode.Relative };
    private double Left => performance ? 30 : 39;
    private double Right => performance ? 4 : 30;
    private double Slot => Math.Max(0, ActualWidth - Left - Right) / Math.Max(1, days.Length);

    // The inspected day (Left and Right move it, a click sets it), and a day chosen with a click or Enter.
    internal event Action<int>? SelectionChanged;
    internal event Action<int>? Activated;

    internal int Selected
    {
        get => _selected;
        set { _selected = value >= 0 && value < days.Length ? value : -1; InvalidateVisual(); }
    }

    private int IndexAt(double x) => Slot > 0 && x >= Left && x < ActualWidth - Right ? Math.Min(days.Length - 1, (int)((x - Left) / Slot)) : -1;

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var index = IndexAt(e.GetPosition(this).X);
        if (index == _hover) return;
        _hover = index;
        // The tip follows the hovered day at once, as agent-speed's does; WPF's own tooltip would wait and keep the first day's text.
        if (index >= 0) ShowTip(index); else _keyTip.IsOpen = false;
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = -1;
        if (!IsKeyboardFocused) _keyTip.IsOpen = false;
        InvalidateVisual();
    }

    // The day's figures beside its bar, kept inside the chart's width.
    private void ShowTip(int index)
    {
        _keyTip.PlacementTarget = this;
        _keyTip.Content = days[index].Tip;
        _keyTip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var width = _keyTip.DesiredSize.Width;
        var right = Left + (index + 1) * Slot + 6;
        // A tip that would leave the chart on the right goes to the bar's left instead.
        _keyTip.HorizontalOffset = right + width <= ActualWidth ? right : Math.Max(0, Left + index * Slot - width - 6);
        _keyTip.VerticalOffset = 12;
        _keyTip.IsOpen = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (performance || IndexAt(e.GetPosition(this).X) is not (>= 0 and var index)) return;
        Focus();
        Select(index, showTip: false);
        Activated?.Invoke(index);
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (performance || days.Length == 0) return;
        var from = _selected >= 0 ? _selected : days.Length;
        switch (e.Key)
        {
            case Key.Left: Select(Math.Max(0, from - 1), showTip: true); break;
            case Key.Right: Select(_selected >= 0 ? Math.Min(days.Length - 1, _selected + 1) : days.Length - 1, showTip: true); break;
            case Key.Home: Select(0, showTip: true); break;
            case Key.End: Select(days.Length - 1, showTip: true); break;
            case Key.Enter or Key.Space when _selected >= 0: Activated?.Invoke(_selected); break;
            default: return;
        }
        e.Handled = true;
    }

    protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnGotKeyboardFocus(e);
        InvalidateVisual();
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        _keyTip.IsOpen = false;
        InvalidateVisual();
    }

    // Keyboard inspection shows the day's figures beside its bar and tells a screen reader the same.
    private void Select(int index, bool showTip)
    {
        Selected = index;
        System.Windows.Automation.AutomationProperties.SetHelpText(this, days[index].Tip);
        SelectionChanged?.Invoke(index);
        _keyTip.IsOpen = false;
        if (showTip) ShowTip(index);
    }

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        if (days.Length == 0 || Slot <= 0 || ActualHeight < 42) return;
        const double top = 18;
        var bottom = ActualHeight - 18;
        var right = ActualWidth - Right;
        var axisBrush = UI.Brush(axis);
        var lineBrush = UI.Brush(line);
        var rulePen = new Pen(UI.Brush(rule), 1);
        var max = NiceMax(days.Max(d => d.Parts.Sum(p => p.Value)));
        var lineMax = NiceMax(days.Max(d => d.Line ?? 0));
        var perfMax = Math.Max(4000, Math.Max(days.Max(d => d.Line ?? 0), baseline ?? 0));
        var ticks = performance ? new double[] { 500, 1000, 2000, 4000 } : [0, max / 3, max * 2 / 3, max];
        double Y(double value) => performance
            ? bottom - (bottom - top) * Math.Clamp(Math.Log2(Math.Max(250, value) / 250) / Math.Log2(perfMax / 250), 0, 1)
            : bottom - (bottom - top) * value / max;
        double LineY(double value) => performance ? Y(value) : bottom - (bottom - top) * value / lineMax;
        double X(int index) => Left + (index + .5) * Slot;

        if (_selected >= 0 && _selected < days.Length)
            dc.DrawRectangle(UI.Brush("#22888888"), IsKeyboardFocused ? new Pen(lineBrush, 1) : null, new Rect(Left + _selected * Slot, top, Slot, bottom - top));
        if (_hover >= 0 && _hover < days.Length && _hover != _selected)
            dc.DrawRectangle(UI.Brush("#11888888"), null, new Rect(Left + _hover * Slot, top, Slot, bottom - top));
        if (IsKeyboardFocused && _selected < 0)
            dc.DrawRectangle(null, new Pen(lineBrush, 1) { DashStyle = DashStyles.Dot }, new Rect(Left, top, right - Left, bottom - top));
        foreach (var tick in ticks)
        {
            var y = Y(tick);
            dc.DrawLine(performance && tick == 1000 ? new Pen(axisBrush, 0.6) : rulePen, new Point(Left, y), new Point(right, y));
            Label(dc, format(tick), Left - 7, y - 6, 1, axisBrush);
            if (!performance && days.Any(d => d.Line.HasValue))
                Label(dc, (tick / max * lineMax).ToString("0.#"), right + 6, y - 6, 0, axisBrush);
        }
        if (!performance && days.Any(d => d.Line.HasValue)) Label(dc, "tok/s", right + 4, 0, 0, axisBrush);
        if (performance && baseline is > 0)
        {
            var y = Y(baseline.Value);
            dc.DrawLine(new Pen(lineBrush, .7) { DashStyle = DashStyles.Dash }, new Point(Left, y), new Point(right, y));
        }

        // Day labels as agent-speed's HistoryChartMath.Marks thins them: every 1, 2, 7 or 14 days counted back from the last, so
        // neighbours stay ~33 px apart; "Nov 21" when a day is 44 px wide, else the day of the month.
        var labelStep = new[] { 1, 2, 7, 14 }.FirstOrDefault(step => step * Slot >= 33, 0);
        var wide = Slot >= 44;
        var lastLabelRight = double.NegativeInfinity;
        var monthLabelEnd = double.NegativeInfinity;
        for (var i = 0; i < days.Length; i++)
        {
            var date = start.AddDays(i);
            var x = X(i);
            if (i == 0 || date.Day == 1)
            {
                var boundary = Left + i * Slot;
                if (i > 0 && Slot >= 1) dc.DrawLine(rulePen, new Point(boundary, top), new Point(boundary, bottom));
                if (boundary >= monthLabelEnd && boundary + 24 <= right)
                {
                    Label(dc, date.ToString("MMM"), boundary + 2, 0, 0, axisBrush);
                    monthLabelEnd = boundary + 40;
                }
            }

            var today = date == DateTime.Today;
            if (labelStep > 0 && (days.Length - 1 - i) % labelStep == 0)
                lastLabelRight = DayLabel(dc, wide ? date.ToString("MMM d") : date.Day.ToString(CultureInfo.CurrentCulture), x, bottom + 4,
                    today ? lineBrush : axisBrush, today, lastLabelRight);
            if (performance) continue;
            var parts = days[i].Parts.Where(p => p.Value > 0).ToArray();
            var width = Math.Min(28, Math.Max(.2, Slot * .72));
            var value = 0.0;
            for (var j = 0; j < parts.Length; j++)
            {
                var (colour, amount) = parts[j];
                var next = Y(value + amount);
                var rect = new Rect(x - width / 2, next, width, Y(value) - next);
                var brush = today ? Hatch(colour) : UI.Brush(colour);
                var radius = j == parts.Length - 1 ? 3 : 0;
                dc.DrawRoundedRectangle(brush, null, rect, radius, radius);
                if (radius > 0 && j > 0 && rect.Height > 3)
                    dc.DrawRectangle(brush, null, new Rect(rect.X, rect.Bottom - 3, rect.Width, 3));
                value += amount;
            }
            if (today && value > 0 && Y(value) > top + 12)
                Label(dc, Loc.T("进行中", "In progress"), x, Y(value) - 14, .5, axisBrush, 10);
        }

        var points = new List<Point>();
        var pen = new Pen(lineBrush, performance ? 1.8 : 1.4);
        for (var i = 0; i <= days.Length; i++)
        {
            if (i < days.Length && days[i].Line is { } value)
            {
                points.Add(new Point(X(i), LineY(value)));
                continue;
            }
            DrawTrend(dc, points, pen, bottom, performance);
            points.Clear();
        }
    }

    internal static void DrawTrend(DrawingContext dc, List<Point> points, Pen pen, double bottom, bool shade, bool markAll = true, bool smooth = true, double dot = 1.8)
    {
        if (points.Count == 0) return;
        if (points.Count > 1)
        {
            if (shade)
            {
                var colour = ((SolidColorBrush)pen.Brush).Color;
                var area = new LinearGradientBrush(Color.FromArgb(48, colour.R, colour.G, colour.B), Colors.Transparent, 90);
                dc.DrawGeometry(area, null, Geometry(true));
            }
            dc.DrawGeometry(null, pen, Geometry(false));
        }
        if (!markAll && dot > 1.8)
        {
            // The end dot glows, like agent-speed's sparklines.
            var c = ((SolidColorBrush)pen.Brush).Color;
            dc.DrawEllipse(new RadialGradientBrush(Color.FromArgb(110, c.R, c.G, c.B), Colors.Transparent), null, points[^1], dot * 2.4, dot * 2.4);
        }
        foreach (var point in markAll ? points : [points[^1]])
            dc.DrawEllipse(pen.Brush, null, point, dot, dot);

        StreamGeometry Geometry(bool area)
        {
            var path = new StreamGeometry();
            using (var ctx = path.Open())
            {
                ctx.BeginFigure(points[0], area, area);
                for (var i = 1; i < points.Count; i++)
                {
                    var previous = points[i - 1];
                    var next = points[i];
                    var offset = smooth ? (next.X - previous.X) / 3 : 0;
                    if (!smooth) { ctx.LineTo(next, true, true); continue; }
                    ctx.BezierTo(new Point(previous.X + offset, previous.Y), new Point(next.X - offset, next.Y), next, true, true);
                }
                if (area)
                {
                    ctx.LineTo(new Point(points[^1].X, bottom), false, false);
                    ctx.LineTo(new Point(points[0].X, bottom), false, false);
                }
            }
            path.Freeze();
            return path;
        }
    }

    internal static Brush Hatch(string hex)
    {
        var colour = ((SolidColorBrush)UI.Brush(hex)).Color;
        var drawing = new DrawingGroup();
        drawing.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromArgb(110, colour.R, colour.G, colour.B)), null, new RectangleGeometry(new Rect(0, 0, 6, 6))));
        drawing.Children.Add(new GeometryDrawing(null, new Pen(UI.Brush(hex), 1.1), Geometry.Parse("M -1,1 L 1,-1 M -1,7 L 7,-1 M 5,7 L 7,5")));
        var brush = new DrawingBrush(drawing) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 6, 6), ViewportUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0, 0, 6, 6), ViewboxUnits = BrushMappingMode.Absolute, Stretch = Stretch.None };
        brush.Freeze();
        return brush;
    }

    internal static double NiceMax(double value)
    {
        if (value <= 0) return 3;
        var interval = value / 3;
        var unit = Math.Pow(10, Math.Floor(Math.Log10(interval)));
        return new[] { 1, 2, 2.5, 5, 10 }.First(step => step * unit >= interval) * unit * 3;
    }

    // A day label centred under its bar, skipped when it would touch the one before; returns the right edge drawn so far.
    private double DayLabel(DrawingContext dc, string text, double x, double y, Brush brush, bool bold, double lastRight)
    {
        var label = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, bold ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal),
            10.5, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        var left = Math.Clamp(x - label.Width / 2, 0, Math.Max(0, ActualWidth - label.Width));
        if (left < lastRight + 4) return lastRight;
        dc.DrawText(label, new Point(left, y));
        return left + label.Width;
    }

    private void Label(DrawingContext dc, string text, double x, double y, double align, Brush brush, double size = 10.5)
    {
        var label = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface("Segoe UI"), size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        dc.DrawText(label, new Point(Math.Clamp(x - align * label.Width, 0, Math.Max(0, ActualWidth - label.Width)), y));
    }
}

internal sealed class UsageHistorySpark : FrameworkElement
{
    private double?[] _values = [];
    private Brush _brush = Brushes.Gray;

    internal void Set(IEnumerable<double?> values, string colour)
    {
        _values = values.ToArray();
        _brush = UI.Brush(colour);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var values = _values.OfType<double>().ToArray();
        if (values.Length == 0 || ActualWidth < 4) return;
        var min = values.Min();
        var range = Math.Max(1e-9, values.Max() - min);
        var points = new List<Point>();
        var pen = new Pen(_brush, 1.2);
        for (var i = 0; i <= _values.Length; i++)
        {
            if (i < _values.Length && _values[i] is { } v)
            {
                points.Add(new Point(i * (ActualWidth - 4) / Math.Max(1, _values.Length - 1) + 2, 2 + (1 - (v - min) / range) * (ActualHeight - 5)));
                continue;
            }
            UsageHistoryChart.DrawTrend(dc, points, pen, ActualHeight - 2, true, false, dot: 2.6);
            points.Clear();
        }
    }
}
