using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DeckIsland.Core;

namespace DeckIsland;

public partial class MainWindow
{
    private Border ScreenTimeWidget(Border frame)
    {
        frame.CornerRadius = new CornerRadius(Corner(16));
        frame.Padding = new Thickness(0);
        var body = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var button = WidgetSurface(body, ScreenTimeTitle, () =>
        {
            if (!DeckPages.Shown(Settings, DeckPage.ScreenTime))
            {
                _app.OpenSettingsPage(2); // Expanded panel visibility
                return;
            }
            _screenTime.Grouping = ScreenTimeGrouping.Apps;
            SwitchPanelPage(DeckPage.ScreenTime, remember: true, screenTimeDay: DateOnly.FromDateTime(DateTime.Now));
        }, frame.CornerRadius);
        button.Padding = new Thickness(16, 6, 16, 6);
        frame.Child = button;

        // Counting replaces both collections. Skip unchanged ticks.
        object? apps = null, hours = null;
        DateTime drawn = default;
        _widgetUpdates.Add(() =>
        {
            var settings = _app.Settings;
            var now = DateTime.Now;
            if (ReferenceEquals(apps, settings.ScreenTimeApps) && ReferenceEquals(hours, settings.ScreenTimeHours)
                && drawn.Date == now.Date && drawn.Hour == now.Hour) return;
            apps = settings.ScreenTimeApps;
            hours = settings.ScreenTimeHours;
            drawn = now;
            var report = new ScreenTimeReport(settings, now);
            var today = report.Read(report.Today);
            body.Children.Clear();
            var total = WeatherText(ScreenTimeView.Duration(today.Total ?? 0), 19);
            total.FontWeight = FontWeights.SemiBold;
            var title = WeatherText(Loc.T("今天", "Today"), 12);
            title.Foreground = UI.Brush(Look.Secondary);
            title.HorizontalAlignment = HorizontalAlignment.Right;
            body.Children.Add(new Grid { Children = { total, title } });

            if (today.Hours.Count == 24)
            {
                var mint = UI.Brush(Look.Readable(ScreenTimeView.Mint));
                var chart = new UniformGrid { Rows = 1, Columns = 24, Height = 30, Margin = new Thickness(0, 3, 0, 5) };
                for (int hour = 0; hour < 24; hour++)
                {
                    int seconds = today.Hours[hour];
                    var bar = new Border
                    {
                        Height = Math.Clamp(seconds / 3600d * chart.Height, seconds > 0 ? 3 : 2, chart.Height),
                        VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(1, 0, 1, 0),
                        CornerRadius = new CornerRadius(1.5), Background = seconds > 0 ? mint : UI.Brush(Look.Hex("track"))
                    };
                    if (hour == now.Hour)
                    {
                        bar.BorderBrush = mint;
                        bar.BorderThickness = new Thickness(1);
                        bar.Background = UI.Brush(Look.Fill);
                    }
                    chart.Children.Add(bar);
                }
                body.Children.Add(chart);
            }

            string label = $"{ScreenTimeTitle} · {title.Text} · {total.Text}";
            foreach (var (name, seconds) in today.Apps.Take(2))
            {
                var row = new DockPanel { Height = 19 };
                var time = WeatherText(ScreenTimeView.Duration(seconds), 12);
                time.Foreground = UI.Brush(Look.Secondary);
                DockPanel.SetDock(time, System.Windows.Controls.Dock.Right);
                row.Children.Add(time);
                if (App.ScreenTimeIcon(settings, name) is { } icon)
                    row.Children.Add(new Image { Source = icon, Width = 14, Height = 14, Margin = new Thickness(0, 0, 6, 0) });
                var app = WeatherText(name, 12);
                app.Margin = new Thickness(0, 0, 6, 0);
                row.Children.Add(app);
                body.Children.Add(row);
                label += $" · {name} {time.Text}";
            }
            if (today.Apps.Count == 0)
                body.Children.Add(WeatherText(Loc.T("今天还没有应用记录。", "No apps recorded today."), 12));
            AutomationProperties.SetName(button, label);
        });
        return frame;
    }
}
