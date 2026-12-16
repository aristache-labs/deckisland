using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DeckIsland.Core;

namespace DeckIsland;

// The weather item and its panel (Step 22), after Crest's WeatherPart.tsx and WeatherView.tsx: the condition's icon and the temperature
// on the bar; a click opens now over a sky like it, the next eight hours and the week. The readings are DeckIsland's own (App.Weather):
// the bar asks for them while the item is on it, and Settings → Weather keeps the place and the units.
internal sealed partial class DockReplacementBar
{
    private Button? _weatherButton;
    private Action? _weatherFace;
    private const double SkyWidth = 212;

    private FrameworkElement WeatherItem()
    {
        var (icon, setIcon) = DockWindow.StaticWeatherPicture(16 * _widgetFactor);
        var temp = Text("–", 12 * _widgetFactor);
        temp.Typography.NumeralAlignment = FontNumeralAlignment.Tabular;
        temp.Margin = new Thickness(4, 0, 0, 0);
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { icon, temp } };
        void Show()
        {
            var r = Host.CurrentWeather;
            setIcon(r?.Code ?? 2, r?.Daylight ?? true);
            temp.Text = r is null ? "–" : DockReplacementWeather.Temp(r.Temperature, Host.Settings.Weather.Temperature);
            string words = r is null ? Loc.T("天气", "Weather") : $"{Loc.T("天气", "Weather")}, {temp.Text}, {MainWindow.WeatherCondition(r.Code, r.Daylight).Condition}";
            if (_weatherButton is not null) System.Windows.Automation.AutomationProperties.SetName(_weatherButton, words);
            if (Panel.OpenKey == "weather") Panel.Swap(DockReplacementWeather.Size, WeatherView(), quiet: true);
        }
        _weatherFace = Show;
        var face = new Border
        {
            Padding = new Thickness(10, 0, 10, 0), Height = _tiles ? Height : Math.Round(Height * 0.68), VerticalAlignment = VerticalAlignment.Center,
            CornerRadius = new CornerRadius(_tiles ? 12 : Height / 2), Child = row,
        };
        _weatherButton = PreviewButton(Loc.T("天气", "Weather"), face);
        void Changed() => Dispatcher.BeginInvoke(Show);
        // The readings run while some bar shows the item, as the island's do while it shows the weather.
        _weatherButton.Loaded += (_, _) => { Host.WeatherChanged += Changed; Host.PresentWeather(this, true); Show(); };
        _weatherButton.Unloaded += (_, _) => { Host.WeatherChanged -= Changed; Host.PresentWeather(this, false); };
        Show();
        return _tiles ? Surface(_weatherButton, TileRadius()) : _weatherButton;
    }

    public void ToggleWeather()
    {
        if (_weatherButton is null) return;
        Panel.Toggle("weather", _weatherButton, DockReplacementWeather.Size, WeatherView, focus: _weatherButton.IsKeyboardFocused);
    }

    private FrameworkElement WeatherView()
    {
        double inner = DockReplacementWeather.Size.H - 2 * DockReplacementPanels.Pad - 2;
        var s = Host.Settings;
        var r = Host.CurrentWeather;
        if (!s.WeatherEnabled || Host.WeatherNeedsLocation) return WeatherEmpty(inner, Loc.T("要显示哪里的天气？", "Which place should the weather be for?"), true);
        if (r is null) return WeatherEmpty(inner, Host.WeatherLoading ? Loc.T("正在读取预报…", "Loading forecast…") : Loc.T("暂时无法获取天气", "Weather unavailable right now"), false);

        var grid = new Grid { Height = inner };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SkyWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(WeatherNow(r));
        var right = new DockPanel();
        var hours = WeatherHours(r);
        if (hours is not null) { hours.Margin = new Thickness(0, 0, 0, 8); DockPanel.SetDock(hours, Dock.Top); right.Children.Add(hours); }
        right.Children.Add(WeatherWeek(r));
        Grid.SetColumn(right, 2);
        grid.Children.Add(right);
        return grid;
    }

    private FrameworkElement WeatherEmpty(double height, string title, bool settings)
    {
        var stack = (StackPanel)Empty("", title, settings ? Loc.T("在设置中选择地点。", "Pick a place in Settings.") : "");
        if (settings)
        {
            var open = PillButton(Loc.T("设置", "Settings"), () => Host.OpenSettingsPage(SettingsWindow.WeatherSettingsPage));
            open.Margin = new Thickness(0, 10, 0, 0);
            open.HorizontalAlignment = HorizontalAlignment.Center;
            stack.Children.Add(open);
        }
        return new Grid { Height = height, Children = { stack } };
    }

    // Now over its sky: the place, the icon and temperature, what it is like, then the wind, humidity and rain today, and the sun.
    private FrameworkElement WeatherNow(WeatherReading r)
    {
        var unit = Host.Settings.Weather.Temperature;
        var today = r.Days.FirstOrDefault(d => d.Date == DateOnly.FromDateTime(DateTime.Today)) ?? r.Days.FirstOrDefault();
        var (from, to) = DockReplacementWeather.Sky(r.Code, r.Daylight);
        var white = Brushes.White;
        TextBlock W(string text, double size, FontWeight? weight = null, double opacity = 1)
        {
            var t = QuickText(text, size, weight, opacity, trim: true);
            t.Foreground = white;
            return t;
        }

        var card = new DockPanel();
        var placeRow = new StackPanel { Orientation = Orientation.Horizontal };
        var pin = QuickGlyph(Host.Settings.ManualWeatherLocation ? "" : "", 11, white);
        pin.Margin = new Thickness(0, 0, 4, 0);
        placeRow.Children.Add(pin);
        placeRow.Children.Add(W(r.Place.Name.Length > 0 ? r.Place.Name : Loc.T("当前位置", "Current location"), 12, FontWeights.SemiBold));
        var place = QuickButton(placeRow, Loc.T("更改地点", "Change place"), () => Host.OpenSettingsPage(SettingsWindow.WeatherSettingsPage));
        place.HorizontalAlignment = HorizontalAlignment.Left;
        place.ToolTip = Loc.T("更改地点", "Change place");
        DockPanel.SetDock(place, Dock.Top);
        card.Children.Add(place);

        var (icon, setIcon) = DockWindow.StaticWeatherPicture(40);
        setIcon(r.Code, r.Daylight);
        var big = W(DockReplacementWeather.Temp(r.Temperature, unit), 36, FontWeights.SemiBold);
        big.Margin = new Thickness(8, 0, 0, 0);
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 2), Children = { icon, big } };
        DockPanel.SetDock(head, Dock.Top);
        card.Children.Add(head);
        var condition = W(MainWindow.WeatherCondition(r.Code, r.Daylight).Condition, 12.5, FontWeights.SemiBold);
        DockPanel.SetDock(condition, Dock.Top);
        card.Children.Add(condition);
        string feel = Host.WeatherStale ? Loc.T("上次更新", "Last available")
            : r.FeelsLike is { } f ? Loc.T($"体感 {DockReplacementWeather.Temp(f, unit)}", $"Feels {DockReplacementWeather.Temp(f, unit)}") : "";
        if (today is not null) feel += (feel.Length > 0 ? " · " : "") + $"{DockReplacementWeather.Temp(today.Low, unit)}…{DockReplacementWeather.Temp(today.High, unit)}";
        var line = W(feel, 11, opacity: 0.85);
        DockPanel.SetDock(line, Dock.Top);
        card.Children.Add(line);

        // Bottom up: the sun, then the chips above it.
        if (DockReplacementWeather.ShowsSun(today))
        {
            var sun = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
            var rise = W($"☀ {today!.Sunrise!.Value.ToString("t", CultureInfo.CurrentCulture)}", 11, opacity: 0.85);
            rise.ToolTip = Loc.T("日出", "Sunrise");
            var set = W($"☾ {today.Sunset!.Value.ToString("t", CultureInfo.CurrentCulture)}", 11, opacity: 0.85);
            set.ToolTip = Loc.T("日落", "Sunset");
            set.Margin = new Thickness(12, 0, 0, 0);
            sun.Children.Add(rise);
            sun.Children.Add(set);
            DockPanel.SetDock(sun, Dock.Bottom);
            card.Children.Add(sun);
        }
        var chips = new WrapPanel();
        void Chip(string tip, FrameworkElement content)
        {
            chips.Children.Add(new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)), CornerRadius = new CornerRadius(8), Padding = new Thickness(6, 3, 6, 3),
                Margin = new Thickness(0, 0, 6, 0), Child = content, ToolTip = tip,
            });
        }
        if (WeatherText.WindStrength(r.WindSpeed, null, Host.Settings.Weather.Wind) is { } wind)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { W(wind, 11, FontWeights.SemiBold) } };
            if (r.WindDirection is { } dir)
            {
                var arrow = QuickGlyph("", 9, white);
                arrow.Margin = new Thickness(4, 0, 0, 0);
                arrow.RenderTransformOrigin = new Point(0.5, 0.5);
                arrow.RenderTransform = new RotateTransform(DockReplacementWeather.WindArrow(dir));
                row.Children.Add(arrow);
            }
            Chip(Loc.T("风", "Wind"), row);
        }
        if (r.Humidity is { } humidity) Chip(Loc.T("湿度", "Humidity"), W($"💧 {WeatherText.Percent(humidity)}", 11, FontWeights.SemiBold));
        if (today?.PrecipitationMillimetres is { } mm) Chip(Loc.T("降水", "Precipitation"), W($"☂ {DockReplacementWeather.Mm(mm, CultureInfo.CurrentCulture)}", 11, FontWeights.SemiBold));
        DockPanel.SetDock(chips, Dock.Bottom);
        card.Children.Add(chips);
        card.Children.Add(new Border());

        return new Border
        {
            CornerRadius = new CornerRadius(16), Padding = new Thickness(12), Child = card,
            Background = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(from), (Color)ColorConverter.ConvertFromString(to), 70),
        };
    }

    // The next eight hours: the time, the icon and the temperature, the chance of rain in the tooltip.
    private Border? WeatherHours(WeatherReading r)
    {
        var hours = DockReplacementWeather.Hours(r.Hours, DateTime.Now);
        if (hours.Count == 0) return null;
        var unit = Host.Settings.Weather.Temperature;
        var grid = new UniformGrid { Rows = 1 };
        for (int i = 0; i < hours.Count; i++)
        {
            var h = hours[i];
            var (icon, setIcon) = DockWindow.StaticWeatherPicture(18);
            setIcon(h.Code, h.Daylight);
            icon.Margin = new Thickness(0, 4, 0, 4);
            var label = QuickText(DockReplacementWeather.HourLabel(h.Time, i == 0, CultureInfo.CurrentCulture, Loc.T), 10.5, opacity: 0.5);
            var temp = QuickText(DockReplacementWeather.Temp(h.Temperature, unit), 11, FontWeights.SemiBold);
            foreach (var t in new[] { label, temp }) t.HorizontalAlignment = HorizontalAlignment.Center;
            string tip = MainWindow.WeatherCondition(h.Code, h.Daylight).Condition + (h.Chance is { } c and > 0 ? $" · {WeatherText.Percent(c)}" : "");
            grid.Children.Add(new StackPanel { Children = { label, icon, temp }, ToolTip = tip, Background = Brushes.Transparent });
        }
        return new Border { Background = QuickTile, CornerRadius = new CornerRadius(14), Padding = new Thickness(4, 6, 4, 6), Child = grid };
    }

    // The week: the day, its icon, the low, a bar from low to high on the week's own scale, the high and the rain.
    private FrameworkElement WeatherWeek(WeatherReading r)
    {
        var unit = Host.Settings.Weather.Temperature;
        var days = r.Days.Take(7).ToList();
        var bars = DockReplacementWeather.WeekBars(days);
        var today = DateOnly.FromDateTime(DateTime.Today);
        var rows = new UniformGrid { Columns = 1, Rows = Math.Max(1, days.Count) };
        for (int i = 0; i < days.Count; i++)
        {
            var d = days[i];
            var row = new Grid();
            foreach (var w in new[] { 48.0, 26, 34, -1, 34, 50 })
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = w < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
            bool isToday = d.Date == today;
            var name = QuickText(isToday ? Loc.T("今天", "Today") : d.Date.ToDateTime(TimeOnly.MinValue).ToString("ddd", CultureInfo.CurrentCulture).TrimEnd('.'),
                11.5, isToday ? FontWeights.SemiBold : FontWeights.Normal, isToday ? 1 : 0.75);
            var (icon, setIcon) = DockWindow.StaticWeatherPicture(15);
            setIcon(d.Code, true);
            var low = QuickText(DockReplacementWeather.Temp(d.Low, unit), 11.5, opacity: 0.5);
            low.HorizontalAlignment = HorizontalAlignment.Right;
            low.Margin = new Thickness(0, 0, 8, 0);
            var high = QuickText(DockReplacementWeather.Temp(d.High, unit), 11.5, FontWeights.SemiBold);
            high.Margin = new Thickness(8, 0, 0, 0);
            var rain = QuickText(DockReplacementWeather.ShowsRain(d.PrecipitationMillimetres) ? DockReplacementWeather.Mm(d.PrecipitationMillimetres!.Value, CultureInfo.CurrentCulture) : "", 11);
            rain.Foreground = new SolidColorBrush(Color.FromRgb(0x64, 0xB5, 0xFF));
            rain.HorizontalAlignment = HorizontalAlignment.Right;
            var cells = new FrameworkElement[] { name, icon, low, HeatBar(d, bars[i]), high, rain };
            for (int c = 0; c < cells.Length; c++) { Grid.SetColumn(cells[c], c); row.Children.Add(cells[c]); }
            row.ToolTip = MainWindow.WeatherCondition(d.Code, true).Condition;
            row.Background = Brushes.Transparent;
            rows.Children.Add(row);
        }
        return new Border { Background = QuickTile, CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 4, 12, 4), Child = rows };
    }

    private FrameworkElement HeatBar(WeatherDay d, (double Left, double Width) bar)
    {
        var track = new Grid { Height = 6, VerticalAlignment = VerticalAlignment.Center };
        track.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)) });
        if (bar.Width <= 0) return track;
        Color C((byte R, byte G, byte B) c) => Color.FromRgb(c.R, c.G, c.B);
        var fill = new Border
        {
            CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left,
            Background = new LinearGradientBrush(C(DockReplacementWeather.Heat(d.Low ?? d.High ?? 0)), C(DockReplacementWeather.Heat(d.High ?? d.Low ?? 0)), 0),
        };
        track.SizeChanged += (_, e) =>
        {
            double width = e.NewSize.Width;
            fill.Margin = new Thickness(Math.Min(bar.Left, 1 - bar.Width) * width, 0, 0, 0);
            fill.Width = bar.Width * width;
        };
        track.Children.Add(fill);
        return track;
    }
}
