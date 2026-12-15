using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using DeckIsland.Core;

namespace DeckIsland;

public partial class MainWindow
{
    private const double MoonSize = 27;

    // Sunrise and sunset where the weather is read, and tonight's moon with the name of its phase. The times are worked out on the
    // PC (SunMoon) and shown in its time format and zone; without a location the card offers Weather settings. Redrawn when the place, the
    // minute, the format or the moon's look changes.
    private Border SunMoonWidget(Border frame)
    {
        frame.CornerRadius = new CornerRadius(Corner(16));
        frame.Padding = new Thickness(15, 6, 15, 6);
        string? drawn = null;
        _widgetUpdates.Add(() =>
        {
            var now = DateTime.Now;
            var place = _app.CurrentWeather?.Place;
            var phase = SunMoon.Phase(now.ToUniversalTime());
            string key = $"{now:yyyyMMddHHmm}:{place?.Latitude}:{place?.Longitude}:{Settings.TimePattern}:{(int)(phase.Cycle * 200)}:{Loc.Language}:{Look.Generation}";
            if (key == drawn && frame.Child is not null) return;
            drawn = key;
            frame.Child = SunMoonContent(now, place, phase);
        });
        return frame;
    }

    private FrameworkElement SunMoonContent(DateTime now, WeatherPoint? place, MoonPhase phase)
    {
        (DateTime Rise, DateTime Set)? sun = place is null ? null : SunMoon.Sun(DateOnly.FromDateTime(now), place.Latitude, place.Longitude);
        string Clock(DateTime? utc) => utc is { } value ? value.ToLocalTime().ToString(Settings.TimePattern, Loc.Culture) : "—";
        string rise = Clock(sun?.Rise), set = Clock(sun?.Set);

        var dawn = Look.Readable("#FFBD59");
        var dusk = Look.Readable("#FF8875");
        var lunar = Look.Readable("#B4A3FF");
        FrameworkElement Line(string geometry, string time, string color, string label)
        {
            var icon = new Path
            {
                Data = Geometry.Parse(geometry), Stroke = UI.Brush(color), StrokeThickness = 1.5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round, Width = 18, Height = 18, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0)
            };
            var text = WeatherText(time, Settings.Uses24HourClock ? 16 : 13);
            text.FontWeight = FontWeights.SemiBold;
            text.VerticalAlignment = VerticalAlignment.Center;
            Typography.SetNumeralAlignment(text, FontNumeralAlignment.Tabular);
            return new StackPanel { Orientation = Orientation.Horizontal, ToolTip = label, Children = { icon, text } };
        }
        var grid = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        if (sun is { } daylight)
        {
            var morning = Line("M1 15H17 M4.5 15A4.5 4.5 0 0 1 13.5 15 M9 6V1 M6 4L9 1L12 4", rise, dawn, Loc.T("日出", "Sunrise"));
            var evening = Line("M1 15H17 M4.5 15A4.5 4.5 0 0 1 13.5 15 M9 1V6 M6 3L9 6L12 3", set, dusk, Loc.T("日落", "Sunset"));
            evening.HorizontalAlignment = HorizontalAlignment.Right;
            grid.Children.Add(new Grid { Children = { morning, evening } });

            var duration = daylight.Set - daylight.Rise;
            var arc = new Grid { Height = 34, Margin = new Thickness(3, 0, 3, 5) };
            var path = new Path
            {
                Data = Geometry.Parse("M0 24 Q100 -18 200 24"), Stretch = Stretch.Fill,
                Stroke = new LinearGradientBrush(((SolidColorBrush)UI.Brush(dawn)).Color, ((SolidColorBrush)UI.Brush(dusk)).Color, 0),
                StrokeThickness = 1.6, Margin = new Thickness(0, 5, 0, 6), Opacity = .8
            };
            arc.Children.Add(path);
            double fraction = (now.ToUniversalTime() - daylight.Rise) / duration;
            if (fraction is >= 0 and <= 1)
            {
                var sunDot = new Ellipse { Width = 8, Height = 8, Fill = UI.Brush(dawn),
                    HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
                arc.SizeChanged += (_, _) => sunDot.Margin = new Thickness(
                    .8 + (arc.ActualWidth - 1.6) * fraction - 4, 1.8 + 21.4 * Math.Pow(2 * fraction - 1, 2), 0, 0);
                arc.Children.Add(sunDot);
            }
            var length = WeatherText(Loc.T($"日照 {duration.Hours} 小时 {duration.Minutes} 分", $"{duration.Hours}h {duration.Minutes:00}m daylight"), 11);
            length.Foreground = UI.Brush(Look.Secondary);
            length.HorizontalAlignment = HorizontalAlignment.Center;
            length.VerticalAlignment = VerticalAlignment.Bottom;
            arc.Children.Add(length);
            grid.Children.Add(arc);
        }
        else
        {
            var hint = WeatherText(place is null ? Loc.T("设置天气位置", "Set weather location")
                : Loc.T("今天没有日出或日落", "No sunrise or sunset today"), 13);
            hint.Foreground = UI.Brush(place is null ? dawn : Look.Secondary);
            hint.HorizontalAlignment = HorizontalAlignment.Center;
            var placeholder = new Grid { Height = 48 };
            placeholder.Children.Add(place is null ? WidgetSurface(hint, hint.Text, () => _app.OpenSettingsPage(SettingsWindow.WeatherSettingsPage)) : hint);
            grid.Children.Add(placeholder);
        }

        var moon = Moon(phase, MoonSize, UI.Brush(lunar), UI.Brush(Look.Hex("ringTrack")));
        moon.Margin = new Thickness(0, 0, 8, 0);
        var name = WeatherText(phase.Name, 12);
        var lit = WeatherText(Loc.T($"受光 {phase.Lit:P0}", $"{phase.Lit:P0} lit"), 12);
        lit.Foreground = UI.Brush(lunar);
        lit.FontWeight = FontWeights.SemiBold;
        lit.Margin = new Thickness(6, 0, 0, 0);
        DockPanel.SetDock(lit, System.Windows.Controls.Dock.Right);
        grid.Children.Add(new DockPanel { ToolTip = phase.Detail, Children = { moon, lit, name } });
        AutomationProperties.SetName(grid, $"{WidgetLayout.Name(WidgetKind.SunMoon)} · {Loc.T("日出", "Sunrise")} {rise} · {Loc.T("日落", "Sunset")} {set} · {phase.Detail}");
        return grid;
    }

    // The moon as a disc: its dark side, and over it the lit part. The lit part's edge on the sun's side is the disc's own rim; its
    // other edge is the terminator, half an ellipse as wide as the cosine of the phase says, bulging toward the lit side for a
    // crescent and toward the dark side for a gibbous. Drawn for a waxing moon (lit on the right, as in the northern sky) and
    // mirrored while it wanes.
    internal static FrameworkElement Moon(MoonPhase phase, double size, Brush lit, Brush dark)
    {
        double r = size / 2, cos = Math.Cos(2 * Math.PI * phase.Cycle), rx = Math.Max(r * Math.Abs(cos), .01);
        var figure = new PathFigure { StartPoint = new Point(r, 0), IsClosed = true };
        figure.Segments.Add(new ArcSegment(new Point(r, size), new Size(r, r), 0, false, SweepDirection.Clockwise, true));
        figure.Segments.Add(new ArcSegment(new Point(r, 0), new Size(rx, r), 0, false, cos > 0 ? SweepDirection.Counterclockwise : SweepDirection.Clockwise, true));
        var shape = new Path { Data = new PathGeometry([figure]), Fill = lit, Width = size, Height = size };
        if (!phase.Waxing) { shape.RenderTransformOrigin = new Point(.5, .5); shape.RenderTransform = new ScaleTransform(-1, 1); }
        var disc = new Ellipse { Width = size, Height = size, Fill = dark };
        return new Grid { Width = size, Height = size, Children = { disc, shape } };
    }
}
