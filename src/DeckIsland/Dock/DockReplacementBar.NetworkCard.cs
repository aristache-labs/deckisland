using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DeckIsland.Core;
using H = DeckIsland.Core.DockReplacementHardware;

namespace DeckIsland;

// System load's Card Network style: the download and upload speed over a chart of the last readings, which slides on with each one.
internal sealed partial class DockReplacementBar
{
    private const double NetworkCardWidth = 146, NetChartHeight = 15;
    private const int NetChartPoints = 60;
    // The chart moves under 3 px a second, so a low rate still looks smooth and spares the bar's redraws.
    private const int NetChartFrameRate = 20;
    private DateTimeOffset _netReading;
    private TimeSpan _netPace = TimeSpan.FromSeconds(1);

    private (FrameworkElement?, string?) NetworkCard(MonitorSnapshot s)
    {
        string down = Speed(s.Network.OrDefault?.DownBytesPerSecond), up = Speed(s.Network.OrDefault?.UpBytesPerSecond);
        // The card's inside, within its border.
        double w = NetworkCardWidth - 2, h = CardHeight - 2;
        Brush downInk = LoadInk("↓"), upInk = LoadInk("M");

        var left = CardText("", 9.5, _ink, FontWeights.Bold);
        left.Inlines.Add(new Run("↓ ") { Foreground = downInk }); left.Inlines.Add(down);
        var right = CardText("", 9.5, _ink, FontWeights.Bold);
        right.Inlines.Add(up); right.Inlines.Add(new Run(" ↑") { Foreground = upInk });
        right.HorizontalAlignment = HorizontalAlignment.Right; right.Margin = new Thickness(5, 0, 0, 0);
        Grid.SetColumn(right, 1);
        var line = new Grid { MinWidth = w - 14, ColumnDefinitions = { new() { Width = GridLength.Auto }, new() }, Children = { left, right } };
        // Two very fast rates ("940.2 Mbps") are drawn a little smaller rather than over each other.
        var figures = new Viewbox { Width = w - 14, Height = 13, StretchDirection = StretchDirection.DownOnly, Child = line };

        // One step wider than the card, so its left edge stays covered while it slides.
        double step = w / (NetChartPoints - 2);
        var downs = H.Filled(s.DownHistory, NetChartPoints);
        var ups = H.Filled(s.UpHistory, NetChartPoints);
        double max = H.NetMax(downs, ups);
        var chart = new Canvas { Width = w + step, Height = NetChartHeight };
        chart.Children.Add(Curve(H.LinePoints(ups, max, w + step, NetChartHeight), upInk));
        chart.Children.Add(Curve(H.LinePoints(downs, max, w + step, NetChartHeight), downInk));
        Slide(chart, s.Time, step);

        var body = new Canvas { Width = w, Height = h, Clip = new RectangleGeometry(new Rect(0, 0, w, h), 8, 8) };
        body.Children.Add(Placed(figures, 7, 4));
        body.Children.Add(Placed(chart, -step, h - NetChartHeight));
        return (Card(NetworkCardWidth, body), $"{Loc.T("下载", "Download")} {down}, {Loc.T("上传", "Upload")} {up}");
    }

    private static string Speed(double? bytes) => bytes is { } b && MonitorFormat.Rate(b) is var rate ? $"{rate.Number} {rate.Unit}" : "–";

    // The newest reading enters from the right over the time one takes; a face drawn again between two readings goes on where it was.
    private void Slide(UIElement chart, DateTimeOffset reading, double step)
    {
        if (_sample || ReducedMotion) return;
        if (reading != _netReading)
        {
            if (_netReading != default) _netPace = TimeSpan.FromSeconds(Math.Clamp((reading - _netReading).TotalSeconds, 0.5, 3));
            _netReading = reading;
        }
        double rest = 1 - Math.Clamp((DateTimeOffset.UtcNow - reading) / _netPace, 0, 1);
        if (rest <= 0) return;
        var shift = new TranslateTransform();
        chart.RenderTransform = shift;
        var slide = new DoubleAnimation(step * rest, 0, _netPace * rest);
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
