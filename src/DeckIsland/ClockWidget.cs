using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using DeckIsland.Core;
using DeckIsland.Core.Agenda;

namespace DeckIsland;

public partial class MainWindow
{
    private Border ClockWidget(Border frame)
    {
        frame.CornerRadius = new CornerRadius(Corner(16));
        frame.Padding = new Thickness(0);
        var zones = Settings.WorldClocks.Where(city => city.Length > 0).Distinct()
            .Select(city => (City: city, Zone: WorldClocks.Zone(city))).Where(item => item.Zone is not null).ToList();
        string pattern = Settings.TimePattern;
        var button = WidgetSurface("", WidgetLayout.Name(WidgetKind.Clock), _app.OpenClockOptions, frame.CornerRadius);
        button.Padding = new Thickness(15, 5, 15, 5);
        button.ToolTip = Loc.T("设置时间格式和世界时钟", "Set time format and world clocks");
        frame.Child = button;
        long shown = -1;
        _widgetUpdates.Add(() =>
        {
            // UTC keeps the other cities current even when the local clock repeats an hour.
            var instant = DateTimeOffset.UtcNow;
            long minute = instant.Ticks / TimeSpan.TicksPerMinute;
            if (minute == shown) return;
            shown = minute;
            var content = ClockContent(instant, pattern, zones!);
            button.Content = content;
            AutomationProperties.SetName(button, AutomationProperties.GetName(content));
        });
        return frame;
    }

    private FrameworkElement ClockContent(DateTimeOffset instant, string pattern, List<(string City, TimeZoneInfo Zone)> zones)
    {
        var now = instant.LocalDateTime;
        var day = DateOnly.FromDateTime(now);
        var blue = Look.Readable("#62B5FF");
        var local = now.ToString(pattern, Loc.Culture);
        var date = AgendaText.DayTitle(day, day);
        var spoken = new List<string> { WidgetLayout.Name(WidgetKind.Clock), local, date };
        var body = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var time = WeatherText(local, zones.Count == 0 ? 30 : 21);
        time.FontWeight = FontWeights.SemiBold;
        Typography.SetNumeralAlignment(time, FontNumeralAlignment.Tabular);
        var digits = new Viewbox { StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, Child = time };
        var stamp = WeatherText(date, zones.Count == 0 ? 13 : 11.5);
        stamp.Foreground = UI.Brush(blue);
        var header = new DockPanel();
        if (zones.Count == 0)
        {
            header.Children.Add(WidgetDial(now, 78, blue));
            header.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { digits, stamp } });
        }
        else
        {
            DockPanel.SetDock(stamp, System.Windows.Controls.Dock.Right);
            stamp.Margin = new Thickness(5, 0, 0, 0);
            header.Children.Add(stamp);
            header.Children.Add(WidgetDial(now, 24, blue));
            header.Children.Add(digits);
        }
        body.Children.Add(header);
        if (zones.Count > 0)
            body.Children.Add(new Border { Background = UI.Brush(Look.Hairline), Height = 1, Margin = new Thickness(0, 4, 0, 3) });
        foreach (var (city, zone) in zones)
        {
            var there = TimeZoneInfo.ConvertTime(instant, zone);
            var delta = (there.Date - now.Date).Days;
            var row = new DockPanel { Height = 20 };
            var value = WeatherText(there.ToString(pattern, Loc.Culture), 12);
            value.FontWeight = FontWeights.SemiBold;
            Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular);
            DockPanel.SetDock(value, System.Windows.Controls.Dock.Right);
            row.Children.Add(value);
            string relative = delta < 0 ? Loc.T("昨天", "Yesterday") : delta > 0 ? Loc.T("明天", "Tomorrow") : "";
            if (delta != 0)
            {
                var tag = WeatherText(relative, 10.5);
                tag.Foreground = UI.Brush(Look.Readable(delta < 0 ? "#B4A3FF" : "#3AD6A0"));
                tag.Margin = new Thickness(0, 0, 7, 0);
                DockPanel.SetDock(tag, System.Windows.Controls.Dock.Right);
                row.Children.Add(tag);
            }
            var name = WeatherText(city, 12);
            name.Foreground = UI.Brush(Look.Secondary);
            name.Margin = new Thickness(0, 0, 5, 0);
            row.Children.Add(name);
            body.Children.Add(row);
            spoken.Add($"{city} {relative} {value.Text}");
        }
        AutomationProperties.SetName(body, string.Join(" · ", spoken));
        return body;
    }

    private Image WidgetDial(DateTime now, double size, string accent)
    {
        var face = new DrawingGroup();
        using (var dc = face.Open())
        {
            var center = new Point(40, 40);
            Point At(double minute, double radius)
            {
                double angle = minute * Math.PI / 30;
                return new Point(40 + radius * Math.Sin(angle), 40 - radius * Math.Cos(angle));
            }
            void Stroke(Point start, Point end, string color, double width) =>
                dc.DrawLine(new Pen(UI.Brush(color), width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, start, end);
            bool small = size < 40;
            dc.DrawEllipse(UI.Brush(Look.Hex("fillSelected")), null, center, 40, 40);
            for (int i = 0; i < 60; i += small ? 15 : 1)
            {
                bool major = i % 5 == 0;
                Stroke(At(i, major ? 30 : 34), At(i, 36), i % 15 == 0 ? accent : major ? Look.Secondary : Look.Tertiary,
                    small ? 4 : major ? 2 : 1);
            }
            Stroke(center, At(now.Hour * 5 + now.Minute / 12d, 19), Look.Primary, small ? 6 : 4);
            Stroke(center, At(now.Minute, 28), accent, small ? 5 : 2.5);
            dc.DrawEllipse(UI.Brush(accent), null, center, 3, 3);
        }
        face.Freeze();
        return new Image { Source = new DrawingImage(face), Width = size, Height = size, Margin = new Thickness(0, 0, size < 40 ? 7 : 14, 0) };
    }
}
