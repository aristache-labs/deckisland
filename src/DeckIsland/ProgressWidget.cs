using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using DeckIsland.Core;

namespace DeckIsland;

public partial class MainWindow
{
    // The local calendar determines the week boundary and the length of each period.
    private Border ProgressWidget(Border frame)
    {
        frame.CornerRadius = new CornerRadius(Corner(16));
        frame.Padding = new Thickness(14, 6, 16, 6);
        string? drawn = null;
        _widgetUpdates.Add(() =>
        {
            var now = DateTime.Now;
            var first = Loc.Culture.DateTimeFormat.FirstDayOfWeek;
            var shares = PeriodProgress.At(now, first);
            string key = $"{PeriodProgress.Shares.Percent(shares.Day)}:{PeriodProgress.Shares.Percent(shares.Week)}:{PeriodProgress.Shares.Percent(shares.Month)}:{PeriodProgress.Shares.Percent(shares.Year)}:{now.Year}:{first}";
            if (key == drawn && frame.Child is not null) return;
            drawn = key;
            frame.Child = ProgressContent(shares, now.Year);
        });
        return frame;
    }

    private FrameworkElement ProgressContent(PeriodProgress.Shares shares, int year)
    {
        var body = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
        string today = Loc.T("今天", "Today");
        int day = PeriodProgress.Shares.Percent(shares.Day);
        var drawing = new DrawingGroup();
        using (var context = drawing.Open())
            DevicesView.Ring(context, new Point(40, 40), 80, 5, shares.Day, Look.Readable("#3AD6A0"), look: Look);
        drawing.Freeze();
        var number = WeatherText($"{day}%", 19);
        number.FontWeight = FontWeights.SemiBold;
        number.TextAlignment = TextAlignment.Center;
        var caption = WeatherText(today, 11);
        caption.Foreground = UI.Brush(Look.Secondary);
        caption.TextAlignment = TextAlignment.Center;
        var dial = new Grid { Width = 80, Height = 80, Margin = new Thickness(0, 0, 16, 0) };
        dial.Children.Add(new Image { Source = new DrawingImage(drawing) });
        dial.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { number, caption } });
        body.Children.Add(dial);

        var rows = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        body.Children.Add(rows);
        var lines = new (string Label, double Share, string Color)[]
        {
            (Loc.T("本周", "Week"), shares.Week, "#62B5FF"),
            (Loc.T("本月", "Month"), shares.Month, "#B4A3FF"),
            (year.ToString(CultureInfo.InvariantCulture), shares.Year, "#FFB866")
        };
        var spoken = new List<string> { $"{today} {day}%" };
        foreach (var (label, share, color) in lines)
        {
            int percent = PeriodProgress.Shares.Percent(share);
            var name = WeatherText(label, 12);
            name.Foreground = UI.Brush(Look.Secondary);
            var value = WeatherText($"{percent}%", 12);
            value.FontWeight = FontWeights.SemiBold;
            Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular);
            DockPanel.SetDock(value, System.Windows.Controls.Dock.Right);
            rows.Children.Add(new DockPanel { Children = { value, name } });

            var track = new Grid { Height = 4, Margin = new Thickness(0, 3, 0, 4) };
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - share, GridUnitType.Star) });
            var rail = new Border { CornerRadius = new CornerRadius(2), Background = UI.Brush(Look.Hex("track")) };
            Grid.SetColumnSpan(rail, 2);
            track.Children.Add(rail);
            if (percent > 0)
                track.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = UI.Brush(Look.Readable(color)) });
            rows.Children.Add(track);
            spoken.Add($"{label} {percent}%");
        }
        AutomationProperties.SetName(body, $"{WidgetLayout.Name(WidgetKind.Progress)} · {string.Join(" · ", spoken)}");
        return body;
    }
}
