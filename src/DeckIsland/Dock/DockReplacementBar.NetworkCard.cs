using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DeckIsland.Core;
using DeckIsland.Native;
using H = DeckIsland.Core.DockReplacementHardware;

namespace DeckIsland;

// System load's Card Network style: the download and upload speed over a chart of the last readings, which slides on with each one.
internal sealed partial class DockReplacementBar
{
    private const double NetworkCardWidth = 146, NetChartHeight = 15, NetSpeedSize = 11, NetArrowSize = 15, NetFiguresHeight = 17;
    // The chart moves about 5 px a second, so a low rate still looks smooth and spares the bar's redraws.
    private const int NetChartFrameRate = 20;

    private (FrameworkElement?, string?) NetworkCard()
    {
        var now = !_sample ? NetworkPulse.Latest : new(default, SampleMonitor.Network.OrDefault?.DownBytesPerSecond, SampleMonitor.Network.OrDefault?.UpBytesPerSecond,
            SampleMonitor.DownHistory, SampleMonitor.UpHistory);
        string down = Speed(now.Down), up = Speed(now.Up);
        // The card's inside, within its border.
        double w = NetworkCardWidth - 2, h = CardHeight - 2;
        Brush downInk = LoadInk("↓"), upInk = LoadInk("M");

        var left = CardText("", NetSpeedSize, _ink, FontWeights.Bold);
        left.Inlines.Add(new Run("↓") { Foreground = downInk, FontSize = NetArrowSize }); left.Inlines.Add(" " + down);
        var right = CardText("", NetSpeedSize, _ink, FontWeights.Bold);
        right.Inlines.Add(up + " "); right.Inlines.Add(new Run("↑") { Foreground = upInk, FontSize = NetArrowSize });
        foreach (var figure in new[] { left, right }) { figure.LineHeight = NetFiguresHeight; figure.LineStackingStrategy = LineStackingStrategy.BlockLineHeight; }
        right.HorizontalAlignment = HorizontalAlignment.Right; right.Margin = new Thickness(5, 0, 0, 0);
        Grid.SetColumn(right, 1);
        var line = new Grid { MinWidth = w - 14, ColumnDefinitions = { new() { Width = GridLength.Auto }, new() }, Children = { left, right } };
        // Two very fast rates ("940.2 Mbps") are drawn a little smaller rather than over each other.
        var figures = new Viewbox { Width = w - 14, Height = NetFiguresHeight, StretchDirection = StretchDirection.DownOnly, Child = line };

        // One step wider than the card, so its left edge stays covered while it slides.
        double step = w / (NetworkPulse.Points - 2);
        var downs = H.Filled(now.Downs, NetworkPulse.Points);
        var ups = H.Filled(now.Ups, NetworkPulse.Points);
        double max = H.NetMax(downs, ups);
        var chart = new Canvas { Width = w + step, Height = NetChartHeight };
        chart.Children.Add(Curve(H.LinePoints(ups, max, w + step, NetChartHeight), upInk));
        chart.Children.Add(Curve(H.LinePoints(downs, max, w + step, NetChartHeight), downInk));
        Slide(chart, now.Time, step);

        var body = new Canvas { Width = w, Height = h, Clip = new RectangleGeometry(new Rect(0, 0, w, h), 8, 8) };
        body.Children.Add(Placed(figures, 7, 2));
        body.Children.Add(Placed(chart, -step, h - NetChartHeight));
        return (Card(NetworkCardWidth, body), $"{Loc.T("下载", "Download")} {down}, {Loc.T("上传", "Upload")} {up}");
    }

    private static string Speed(double? bytes) => bytes is { } b && MonitorFormat.Rate(b) is var rate ? $"{rate.Number} {rate.Unit}" : "–";

    // The newest reading enters from the right over the time one takes; a face drawn again between two readings goes on where it was.
    private void Slide(UIElement chart, DateTimeOffset reading, double step)
    {
        if (_sample || ReducedMotion) return;
        double rest = 1 - Math.Clamp((DateTimeOffset.UtcNow - reading) / NetworkPulse.Interval, 0, 1);
        if (rest <= 0) return;
        var shift = new TranslateTransform();
        chart.RenderTransform = shift;
        var slide = new DoubleAnimation(step * rest, 0, NetworkPulse.Interval * rest);
        Timeline.SetDesiredFrameRate(slide, NetChartFrameRate);
        shift.BeginAnimation(TranslateTransform.XProperty, slide);
    }

    // A smooth line that is level at every reading, so it never dips under the floor between two.
    private static System.Windows.Shapes.Path Curve(IReadOnlyList<(double X, double Y)> points, Brush ink)
    {
        var shape = new StreamGeometry();
        using (var pen = shape.Open())
        {
            pen.BeginFigure(new Point(points[0].X, points[0].Y), false, false);
            for (int i = 1; i < points.Count; i++)
            {
                double middle = (points[i - 1].X + points[i].X) / 2;
                pen.BezierTo(new Point(middle, points[i - 1].Y), new Point(middle, points[i].Y), new Point(points[i].X, points[i].Y), true, true);
            }
        }
        shape.Freeze();
        return new() { Data = shape, Stroke = ink, StrokeThickness = 1.2, StrokeLineJoin = PenLineJoin.Round };
    }
}
