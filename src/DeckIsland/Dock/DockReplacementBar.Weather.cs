using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DeckIsland.Core;
using DeckIsland.Core.Notices;

namespace DeckIsland;

// The weather item and its panel (Step 22), after Crest's WeatherPart.tsx and WeatherView.tsx: the condition's icon and the temperature
// on the bar; a click opens now over a sky like it, the next eight hours and the week. The readings are DeckIsland's own (App.Weather):
// the bar asks for them while the item is on it, and Settings → Weather keeps the place and the units.
internal sealed partial class DockReplacementBar
{
    private Button? _weatherButton;
    private Action? _weatherFace;
    // The warning whose whole text the panel shows; null shows the forecast.
    private int? _weatherWarning;
    // The rain map while it is open, and the place it is of.
    private (RainMapView View, WeatherPoint Place)? _weatherMap;
    private const double SkyWidth = 272;

    private FrameworkElement WeatherItem()
    {
        if (WeatherVersion() is { } version) return version;
        var (icon, setIcon) = DockShared.StaticWeatherPicture(20 * _widgetFactor);
        var temp = Text("–", 14 * _widgetFactor);
        temp.FontWeight = FontWeights.SemiBold;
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
            if (Panel.OpenKey == "weather") Panel.Refresh();
        }
        _weatherFace = Show;
        var face = new Border
        {
            Padding = new Thickness(10, 0, 10, 0), Height = _tiles ? Height : Math.Round(Height * 0.68), VerticalAlignment = VerticalAlignment.Center,
            CornerRadius = new CornerRadius(_tiles ? 12 : Height / 2), Child = row,
        };
        _weatherButton = BarButton(Loc.T("天气", "Weather"), face);
        void Changed() => Dispatcher.BeginInvoke(Show);
        // The readings run while some bar shows the item, as the island's do while it shows the weather.
        _weatherButton.Loaded += (_, _) => { Host.WeatherChanged += Changed; Host.PresentWeather(this, true); Show(); };
        _weatherButton.Unloaded += (_, _) => { Host.WeatherChanged -= Changed; Host.PresentWeather(this, false); };
        Show();
        return _tiles ? Surface(_weatherButton, TileRadius()) : _weatherButton;
    }

    public bool HasWeather => _weatherButton is not null;

    public void ToggleWeather()
    {
        // The Time and weather clock has no weather widget of its own: its weather half opens the panel over the clock.
        if ((_weatherButton ?? _clockButton) is not { } from) return;
        _weatherWarning = null; _weatherMap = null;
        Panel.ToggleSized("weather", from, new(DockReplacementWeather.Size, (700, 320), size => WeatherView(size.H)), focus: from.IsKeyboardFocused);
    }

    private FrameworkElement WeatherView(double inner)
    {
        var s = Host.Settings;
        var r = Host.CurrentWeather;
        if (!s.WeatherEnabled || Host.WeatherNeedsLocation) return WeatherEmpty(inner, Loc.T("要显示哪里的天气？", "Which place should the weather be for?"), true);
        if (r is null) return WeatherEmpty(inner, Host.WeatherLoading ? Loc.T("正在读取预报…", "Loading forecast…") : Loc.T("暂时无法获取天气", "Weather unavailable right now"), false);

        var grid = new Grid { Height = inner };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SkyWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.Children.Add(WeatherNow(r));
        if (_weatherMap is { } map && map.Place == r.Place)
        {
            var page = map.View.Freed();
            Grid.SetColumn(page, 2);
            grid.Children.Add(page);
            return grid;
        }
        _weatherMap = null;
        var right = new DockPanel();
        var warnings = WeatherText.Active(Host.CurrentWarnings, DateTimeOffset.Now);
        if (_weatherWarning is { } index && warnings.Length > 0)
        {
            var detail = WeatherWarningDetail(warnings, Math.Min(index, warnings.Length - 1));
            Grid.SetColumn(detail, 2);
            grid.Children.Add(detail);
            return grid;
        }
        var hours = WeatherHours(r);
        if (hours is not null) { hours.Margin = new Thickness(0, 0, 0, 8); DockPanel.SetDock(hours, Dock.Top); right.Children.Add(hours); }
        right.Children.Add(WeatherWeek(r));
        Grid.SetColumn(right, 2);
        grid.Children.Add(right);
        return grid;
    }

    // The page's tone colours (WeatherView.ToneColor).
    private Color WeatherWarningColor(WarningItem warning) => _highContrast ? SystemColors.WindowTextColor
        : (Color)ColorConverter.ConvertFromString(WeatherText.Tone(warning) switch
        {
            WarningTone.Yellow => PanelTheme.Hex("caution"),
            WarningTone.Orange => NoticeTones.Warning,
            WarningTone.Red => PanelTheme.Hex("danger"),
            _ => AccentColor.ToString(),
        });

    private void ShowWeatherWarning(int? index)
    {
        _weatherWarning = index; _weatherMap = null;
        Panel.Refresh();
    }

    private static FrameworkElement WeatherStroke(string data, double size, Brush ink) => new System.Windows.Shapes.Path
    {
        Data = Geometry.Parse(data), Stretch = Stretch.Uniform, Width = size, Height = size, Stroke = ink, StrokeThickness = 1.4,
        StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
        VerticalAlignment = VerticalAlignment.Center,
    };

    // As the page's: the highest warning's name and how many more, over a tint of its colour; a click opens or shuts the text.
    private FrameworkElement WeatherWarningRow(WarningItem[] warnings)
    {
        var color = WeatherWarningColor(warnings[0]);
        var ink = new SolidColorBrush(color);
        string words = WeatherText.WarningName(warnings[0]) + WeatherText.WarningCount(warnings.Length);
        var row = new DockPanel();
        var icon = WeatherStroke(global::DeckIsland.WeatherView.WarningIcon, 13, ink);
        var chevron = WeatherStroke(global::DeckIsland.WeatherView.NextIcon, 9, ink);
        DockPanel.SetDock(icon, Dock.Left);
        DockPanel.SetDock(chevron, Dock.Right);
        var text = QuickText(words, 12.5, FontWeights.SemiBold, trim: true);
        text.Foreground = ink;
        text.Margin = new Thickness(6, 0, 6, 0);
        row.Children.Add(icon);
        row.Children.Add(chevron);
        row.Children.Add(text);
        var face = new Border
        {
            Height = 26, CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 0, 8, 0), Child = row,
            Background = new SolidColorBrush(Color.FromArgb(0x26, color.R, color.G, color.B)),
            BorderBrush = ink, BorderThickness = new Thickness(_weatherWarning is null ? 0 : 1),
        };
        var button = QuickButton(face, words, () => ShowWeatherWarning(_weatherWarning is null ? 0 : null));
        button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        button.Margin = new Thickness(0, 8, 0, 0);
        return button;
    }

    // The page's warning pane: back and the title, the counter and arrows for more than one, then the whole text.
    private FrameworkElement WeatherWarningDetail(WarningItem[] warnings, int index)
    {
        var warning = warnings[index];
        var ink = new SolidColorBrush(WeatherWarningColor(warning));
        Button Arrow(string data, string name, int? to, bool enabled)
        {
            var arrow = QuickButton(new Border { Width = 24, Height = 24, Background = Brushes.Transparent, Child = WeatherStroke(data, 11, QuickInk) },
                name, () => ShowWeatherWarning(to));
            arrow.IsEnabled = enabled;
            arrow.Opacity = enabled ? 1 : 0.35;
            return arrow;
        }
        var head = new DockPanel { Height = 24, LastChildFill = false };
        var back = Arrow(global::DeckIsland.WeatherView.BackIcon, Loc.T("返回", "Back"), null, true);
        back.Margin = new Thickness(-6, 0, 4, 0);
        head.Children.Add(back);
        head.Children.Add(QuickText(Loc.T("气象预警", "Weather warnings"), 15, FontWeights.SemiBold));
        if (warnings.Length > 1)
        {
            var counter = QuickText($"{index + 1} / {warnings.Length}", 11.5, opacity: 0.5);
            counter.Margin = new Thickness(0, 0, 4, 0);
            var turn = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children =
                {
                    counter,
                    Arrow(global::DeckIsland.WeatherView.BackIcon, Loc.T("上一条", "Previous"), index - 1, index > 0),
                    Arrow(global::DeckIsland.WeatherView.NextIcon, Loc.T("下一条", "Next"), index + 1, index < warnings.Length - 1),
                },
            };
            DockPanel.SetDock(turn, Dock.Right);
            head.Children.Add(turn);
        }

        var stack = new StackPanel();
        TextBlock Add(string words, double size, double top, FontWeight? weight = null, double opacity = 1)
        {
            var line = QuickText(words, size, weight, opacity);
            line.TextWrapping = TextWrapping.Wrap;
            line.Margin = new Thickness(0, top, 0, 0);
            stack.Children.Add(line);
            return line;
        }
        var named = QuickText(WeatherText.WarningName(warning), 15, FontWeights.SemiBold);
        named.Foreground = ink;
        var mark = WeatherStroke(global::DeckIsland.WeatherView.WarningIcon, 15, ink);
        mark.Margin = new Thickness(0, 0, 7, 0);
        stack.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { mark, named } });
        if (warning.Url.Length > 0)
        {
            var link = UI.Link(warning.Sender, warning.Url, 11.5, 17);
            link.HorizontalAlignment = HorizontalAlignment.Left;
            link.Margin = new Thickness(0, 2, 0, 0);
            stack.Children.Add(link);
        }
        else if (!string.IsNullOrWhiteSpace(warning.Sender)) Add(warning.Sender.Trim(), 11.5, 2, opacity: 0.5);
        var facts = WeatherText.WarningFacts(warning, Host.WeatherWarningOffset);
        if (facts is { } told)
        {
            if (told.Level.Length > 0) Add(told.Level, 12.5, 12, FontWeights.SemiBold).Foreground = ink;
            if (told.Period.Length > 0) Add(told.Period, 12, 2, opacity: 0.7);
        }
        var paragraphs = WeatherText.Paragraphs(warning.Text).ToArray();
        for (int i = 0; i < paragraphs.Length; i++)
            Add(paragraphs[i], i == 0 ? 14 : 12.5, i == 0 ? 12 : 6, i == 0 ? FontWeights.SemiBold : null);
        if (facts is { Areas.Length: > 0 } where) Add(where.Areas, 12, 8, opacity: 0.7);

        var panel = new DockPanel();
        DockPanel.SetDock(head, Dock.Top);
        panel.Children.Add(head);
        panel.Children.Add(new ScrollViewer { Content = stack, Margin = new Thickness(0, 10, 0, 0), VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        return panel;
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
            var (icon, setIcon) = DockShared.StaticWeatherPicture(18);
            setIcon(h.Code, h.Daylight);
            icon.Margin = new Thickness(0, 4, 0, 4);
            var label = QuickText(DockReplacementWeather.HourLabel(h.Time, i == 0, ClockCulture, Loc.T), 10.5, opacity: 0.5);
            var temp = QuickText(DockReplacementWeather.Temp(h.Temperature, unit), 11, FontWeights.SemiBold);
            foreach (var t in new[] { label, temp }) t.HorizontalAlignment = HorizontalAlignment.Center;
            string tip = MainWindow.WeatherCondition(h.Code, h.Daylight).Condition + (h.Chance is { } c and > 0 ? $" · {WeatherText.Percent(c)}" : "");
            grid.Children.Add(new StackPanel { Children = { label, icon, temp }, ToolTip = tip, Background = Brushes.Transparent });
        }
        return new Border { Background = QuickTile, CornerRadius = new CornerRadius(14), Padding = new Thickness(4, 6, 4, 6), Child = grid };
    }

    // Now, as the island's left column: the place, the animated icon, the temperature with the condition and today's range, over the
    // island's animated sky; at the foot feels like, humidity, wind and precipitation, and when it was read.
    private FrameworkElement WeatherNow(WeatherReading r)
    {
        var unit = Host.Settings.Weather.Temperature;
        var today = r.Days.FirstOrDefault(d => d.Date == DateOnly.FromDateTime(DateTime.Today)) ?? r.Days.FirstOrDefault();
        var look = PanelLook.Of(_weatherButton ?? (FrameworkElement)this);
        bool motion = Soft.For(Host.Settings);
        int code = r.Code ?? 3;
        string kind = code switch
        {
            0 => "clear", 1 or 2 => "partly", 45 or 48 => "fog", 95 or 96 or 97 or 99 => "storm",
            _ when WeatherText.Snow(code) => "snow", _ when WeatherText.Precipitation(code) => "rain", _ => "cloudy",
        };
        var sky = WeatherSkyArt.Build(kind, r.Daylight, look, motion);

        var card = new DockPanel { Margin = new Thickness(14, 10, 14, 10) };
        var placeRow = new StackPanel { Orientation = Orientation.Horizontal };
        var pin = QuickGlyph(Host.Settings.ManualWeatherLocation ? "\uE707" : "\uE81D", 11, QuickInk);
        pin.Margin = new Thickness(0, 0, 6, 0);
        placeRow.Children.Add(pin);
        placeRow.Children.Add(QuickText(r.Place.Name.Length > 0 ? r.Place.Name : Loc.T("当前位置", "Current location"), 13, FontWeights.SemiBold, trim: true));
        var chevron = QuickGlyph("\uE70D", 8, QuickInk);
        chevron.Margin = new Thickness(6, 2, 0, 0);
        chevron.Opacity = 0.7;
        placeRow.Children.Add(chevron);
        var place = QuickButton(placeRow, Loc.T("更改地点", "Change place"), () => Host.OpenSettingsPage(SettingsWindow.WeatherSettingsPage));
        place.HorizontalAlignment = HorizontalAlignment.Left;
        DockPanel.SetDock(place, Dock.Top);
        card.Children.Add(place);

        var head = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition());
        var icon = MainWindow.WeatherGlyph(r.Code, r.Daylight, 64, QuickInk, _highContrast, animate: motion);
        icon.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(icon);
        var temp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        var figure = QuickText(WeatherText.Figure(r.Temperature, unit) ?? "–", 54, FontWeights.Light);
        var degree = QuickText(WeatherText.Unit(unit), 20, FontWeights.Light);
        degree.VerticalAlignment = VerticalAlignment.Top;
        degree.Margin = new Thickness(2, 10, 0, 0);
        temp.Children.Add(figure);
        temp.Children.Add(degree);
        Grid.SetColumn(temp, 1);
        head.Children.Add(temp);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(QuickText(MainWindow.WeatherCondition(r.Code, r.Daylight).Condition, 15, FontWeights.SemiBold, trim: true));
        if (today is not null && WeatherText.Range(today.Low, today.High, unit) is { } range) words.Children.Add(QuickText(range, 12, opacity: 0.6));
        Grid.SetColumn(words, 2);
        head.Children.Add(words);
        DockPanel.SetDock(head, Dock.Top);
        card.Children.Add(head);

        var warnings = WeatherText.Active(Host.CurrentWarnings, DateTimeOffset.Now);
        if (warnings.Length > 0)
        {
            var warning = WeatherWarningRow(warnings);
            DockPanel.SetDock(warning, Dock.Top);
            card.Children.Add(warning);
        }

        // At the foot: when it was read, over the four readings.
        var stamp = QuickText(Host.WeatherStale ? Loc.T("上次更新 · Open-Meteo", "Last available · Open-Meteo") : "Open-Meteo", 11, opacity: 0.5);
        stamp.Margin = new Thickness(0, 8, 0, 0);
        DockPanel.SetDock(stamp, Dock.Bottom);
        card.Children.Add(stamp);
        var readings = new UniformGrid { Rows = 1 };
        void Reading(string label, string? value)
        {
            if (value is null) return;
            var cell = new StackPanel();
            cell.Children.Add(QuickText(label, 11, opacity: 0.6, trim: true));
            cell.Children.Add(QuickText(value, 13, FontWeights.SemiBold, trim: true));
            readings.Children.Add(cell);
        }
        Reading(Loc.T("体感", "Feels like"), r.FeelsLike is { } f ? WeatherText.Degree(f, unit) : null);
        Reading(Loc.T("湿度", "Humidity"), r.Humidity is { } h ? WeatherText.Percent(h) : null);
        Reading(Loc.T("风", "Wind"), WeatherText.Wind(r.WindSpeed, null, r.WindDirection, null, Host.Settings.Weather.Wind));
        Reading(Loc.T("降水", "Precip."), today?.PrecipitationMillimetres is { } mm ? DockReplacementWeather.Mm(mm, CultureInfo.CurrentCulture) : null);
        DockPanel.SetDock(readings, Dock.Bottom);
        card.Children.Add(readings);
        card.Children.Add(new Border());

        return new Grid { Children = { sky, card } };
    }

    // The days, as the island's: the weekday, the date, the icon, the weather, the chance of rain from 30 %, the low, the range bar
    // (the days' span, the accent to the caution colour, today's dot at now) and the high.
    private FrameworkElement WeatherWeek(WeatherReading r)
    {
        var unit = Host.Settings.Weather.Temperature;
        var look = PanelLook.Of(_weatherButton ?? (FrameworkElement)this);
        var days = r.Days.Take(7).ToList();
        double min = days.Select(d => d.Low ?? d.High).OfType<double>().DefaultIfEmpty(0).Min();
        double max = days.Select(d => d.High ?? d.Low).OfType<double>().DefaultIfEmpty(1).Max();
        var today = DateOnly.FromDateTime(DateTime.Today);
        var list = new StackPanel();
        var title = QuickText(Loc.T($"未来 {days.Count} 天", $"Next {days.Count} days"), 15, FontWeights.SemiBold);
        title.Margin = new Thickness(8, 0, 0, 4);
        var openWords = QuickText(Loc.T("降雨地图", "Rain map"), 12, opacity: .85);
        openWords.Margin = new Thickness(5, 0, 0, 0);
        var open = QuickButton(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 3, 8, 3), Children = { AgendaDraw.Icon(RainMapView.Icon, 14, look.Secondary, 1.8), openWords } }, Loc.T("降雨地图", "Rain map"), () =>
        {
            _weatherWarning = null;
            _weatherMap = (new RainMapView(look, r.Place, Host.Settings.Weather.MapTiles, () => { _weatherMap = null; Panel.Refresh(); }), r.Place);
            Panel.Refresh();
        });
        open.HorizontalAlignment = HorizontalAlignment.Right; open.VerticalAlignment = VerticalAlignment.Top; open.Margin = new Thickness(0, -2, 0, 0);
        list.Children.Add(new Grid { Children = { title, open } });
        foreach (var d in days)
        {
            bool isToday = d.Date == today;
            var row = new Grid { Height = 28 };
            foreach (var w in new[] { 46.0, 40, 26, -1, 40, 44, 96, 44 })
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = w < 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) });
            var date = d.Date.ToDateTime(TimeOnly.MinValue);
            var name = QuickText(isToday ? Loc.T("今天", "Today") : date.ToString("ddd", CultureInfo.CurrentCulture).TrimEnd('.'), 12.5, FontWeights.SemiBold);
            var day = QuickText(date.ToString("M/d", CultureInfo.InvariantCulture), 11.5, opacity: 0.5);
            var icon = MainWindow.WeatherGlyph(d.Code, true, 18, QuickInk, _highContrast, animate: false);
            icon.HorizontalAlignment = HorizontalAlignment.Left;
            var words = QuickText(MainWindow.WeatherCondition(d.Code, true).Condition, 12.5, opacity: 0.85, trim: true);
            var chance = QuickText(d.PrecipitationProbability is { } c and >= 30 ? WeatherText.Percent(c) : "", 12);
            chance.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(look.Accent));
            chance.HorizontalAlignment = HorizontalAlignment.Right;
            var low = QuickText(WeatherText.Degree(d.Low, unit) ?? "", 12, opacity: 0.6);
            low.HorizontalAlignment = HorizontalAlignment.Right;
            var bar = RangeBar(d.Low, d.High, isToday ? r.Temperature : null, min, max, 80, look);
            bar.Margin = new Thickness(8, 0, 8, 0);
            var high = QuickText(WeatherText.Degree(d.High, unit) ?? "", 12, FontWeights.SemiBold);
            high.HorizontalAlignment = HorizontalAlignment.Right;
            var cells = new FrameworkElement[] { name, day, icon, words, chance, low, bar, high };
            for (int i = 0; i < cells.Length; i++) { Grid.SetColumn(cells[i], i); row.Children.Add(cells[i]); }
            var face = new Border { CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 0, 8, 0), Child = row, Background = Brushes.Transparent };
            face.MouseEnter += (_, _) => face.Background = QuickTile;
            face.MouseLeave += (_, _) => face.Background = Brushes.Transparent;
            list.Children.Add(face);
        }
        return new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
    }

    // The island's range bar: a track, the day's span on it in a gradient over the whole track, today's dot at the temperature now.
    private FrameworkElement RangeBar(double? low, double? high, double? now, double min, double max, double width, PanelLook look)
    {
        var grid = new Grid { Width = width, Height = 8, VerticalAlignment = VerticalAlignment.Center };
        grid.Children.Add(new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = MediaFill(0.1) });
        if ((low ?? high) is not { } lo || (high ?? low) is not { } hi) return grid;
        double span = Math.Max(1, max - min), left = (lo - min) / span * width, right = Math.Max(left + 4, (hi - min) / span * width);
        var cold = (Color)ColorConverter.ConvertFromString(look.Accent);
        var warm = (Color)ColorConverter.ConvertFromString(look.Hex("caution"));
        var brush = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(-left, 0), EndPoint = new Point(width - left, 0) };
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(cold.R, cold.G, cold.B), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(warm.R, warm.G, warm.B), 1));
        grid.Children.Add(new Border
        {
            Height = 4, Width = right - left, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(left, 0, 0, 0),
            CornerRadius = new CornerRadius(2), Background = brush,
        });
        if (now is { } n)
            grid.Children.Add(new Border
            {
                Width = 8, Height = 8, CornerRadius = new CornerRadius(4), Background = Brushes.White, BorderBrush = new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1E)),
                BorderThickness = new Thickness(1.5), HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(Math.Clamp((n - min) / span * width - 4, 0, width - 8), 0, 0, 0),
            });
        return grid;
    }
}