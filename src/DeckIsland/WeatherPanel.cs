using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using DeckIsland.Core;

namespace DeckIsland;

public partial class MainWindow
{
    private const string RainIcon = "rain";
    private const string WaterIcon = "water";
    private const string PartlyCloudyNight = "partly-cloudy-night";
    // How much smaller the clear-night moon is drawn in the collapsed row (CompactWeather).
    private const double MoonShrink = .8;
    private const string RainCloud = "M 5.5,15 A 3.5,3.5 0 0 1 5,8 A 5,5 0 0 1 14.6,7 A 4.1,4.1 0 0 1 18,15";
    private static readonly string[] RainDrops = ["M 8,15 L 6.5,19", "M 12.5,16 L 11,20", "M 17,15 L 15.5,19"];
    // The weather page, ported from BrimDeck (WeatherView draws it). The collapsed part, the widgets and the dock keep reading
    // App.CurrentWeather as before; the page fetches its own place through WeatherData.
    private WeatherView? _weatherView;

    private void InitializeWeather()
    {
        _app.WeatherChanged += RenderWeatherChange;
        Closed += (_, _) =>
        {
            _app.WeatherChanged -= RenderWeatherChange;
            _app.PresentWeather(this, false);
            ReleaseWeatherView();
        };
    }

    private void RenderWeatherChange()
    {
        if (_expanded && CurrentPage == DeckPage.Weather) return;
        if (!_expanded && Settings.ShowsWeather(EffectiveStyle)) RenderCompact();
    }

    private void WeatherPage_Click(object sender, RoutedEventArgs e) => SelectPage(DeckPage.Weather);

    private string WeatherTemperature(double? value, bool unit = false)
    {
        if (value is not { } temperature) return "—";
        bool fahrenheit = Settings.WeatherFahrenheit;
        // Rounded to a whole degree as an integer: -0.3 is 0°, never "-0°" (a double formats its negative zero with the sign).
        int degrees = (int)Math.Round(fahrenheit ? temperature * 1.8 + 32 : temperature, MidpointRounding.AwayFromZero);
        return $"{degrees}°{(unit ? fahrenheit ? "F" : "C" : "")}";
    }

    private static string WeatherPlace(WeatherReading reading) => reading.Place.Name.Length == 0
        ? Loc.T("当前位置", "Current location") : reading.Place.Name;

    internal static (string Icon, string Condition) WeatherCondition(int? code, bool daylight) => code switch
    {
        0 => daylight ? ("☀", Loc.T("晴朗", "Sunny")) : ("☾", Loc.T("晴朗", "Clear")),
        1 or 2 => (daylight ? "⛅" : PartlyCloudyNight, Loc.T("局部多云", "Partly cloudy")),
        3 => ("☁", Loc.T("阴天", "Overcast")),
        45 or 48 => ("≋", Loc.T("雾", "Fog")),
        51 or 53 or 55 or 56 or 57 or 61 or 63 or 65 or 66 or 67 or 80 or 81 or 82 => (RainIcon, Loc.T("雨", "Rain")),
        71 or 73 or 75 or 77 or 85 or 86 => ("❄", Loc.T("雪", "Snow")),
        95 or 96 or 97 or 99 => ("ϟ", Loc.T("雷暴", "Thunderstorm")),
        _ => ("–", Loc.T("未知天气", "Unknown conditions"))
    };

    // The collapsed part's words (Settings > Weather > When collapsed): the place's first level apart, in the secondary color, when
    // switched on; the condition before the temperature when switched on; the temperature as measured or as it feels.
    internal static (string? Place, string Words) CompactWeatherWords(WeatherSettings weather, string place, int? code, bool day, double temperature, double? feels)
    {
        double shown = weather.CompactFeelsLike ? feels ?? temperature : temperature;
        int degrees = (int)Math.Round(weather.Temperature == TemperatureUnit.Fahrenheit ? shown * 1.8 + 32 : shown, MidpointRounding.AwayFromZero);
        string words = weather.CompactCondition && code is not null ? $"{WeatherCondition(code, day).Condition} {degrees}°" : $"{degrees}°";
        return (weather.CompactCity && City.FirstOf(place).Split(',')[0].Trim() is { Length: > 0 } first ? first : null, words);
    }

    private TextBlock WeatherText(string text, double size) => new()
    {
        Text = text, FontSize = size, Foreground = UI.Brush(Look.Primary),
        TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center
    };

    // vertical: on a side edge the temperature stands under the icon.
    private FrameworkElement? CompactWeather(double scale, bool vertical = false)
    {
        if (!Settings.ShowsWeather(EffectiveStyle) || _app.CurrentWeather is not { } reading) return null;
        var (icon, condition) = WeatherCondition(reading.Code, reading.Daylight);
        var (place, words) = CompactWeatherWords(Settings.Weather, WeatherPlace(reading), reading.Code, reading.Daylight, reading.Temperature, reading.FeelsLike);
        var text = WeatherText($"{words}{(_app.WeatherStale ? "*" : "")}",
            CompactMusicLayout.CollapsedTextSize(Settings.QuotaRingStyle, scale, CompactFigureSize));
        bool nested = Settings.QuotaRingStyle == QuotaRingStyle.Nested && icon != "–";
        double statusSize = CompactMusicLayout.StatusRingSize(Settings.QuotaRingStyle, scale);
        double iconHeight = nested ? CompactMusicLayout.Whole(statusSize * .9) : 14 * scale;
        // The crescent fills its whole box where the other marks leave air around them (the sun's rays, a cloud's curves), so at
        // the same height it read larger than the rings and text beside it.
        if (icon == "☾") iconHeight = CompactMusicLayout.Whole(iconHeight * MoonShrink);
        var picture = Settings.ColourfulWeatherCard && !Look.HighContrast ? ColourfulWeatherIcon(icon, animate: false) : null;
        var mark = picture is not null
            ? new Viewbox { Width = iconHeight, Height = iconHeight, VerticalAlignment = VerticalAlignment.Center, Child = picture }
            : WeatherLineIcon(icon, iconHeight, text.Foreground, matchHeight: nested);
        if (nested && mark is Path path && path.Data.Bounds is { Height: > 0 } bounds)
            path.Width = Math.Min(statusSize, path.StrokeThickness + (iconHeight - path.StrokeThickness) * bounds.Width / bounds.Height);
        mark.Margin = vertical ? new Thickness(0, 0, 0, 2 * scale) : new Thickness(0, 0, (Settings.QuotaRingStyle == QuotaRingStyle.Nested ? 5 : 3) * scale, 0);
        if (!vertical) CenterDigits(text, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        var content = new StackPanel { Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal, Children = { mark, text } };
        if (place is not null && !vertical)
        {
            var name = WeatherText(place, text.FontSize * .96);
            name.Foreground = UI.Brush(Look.Secondary);
            name.Margin = new Thickness(0, 0, 5 * scale, 0);
            CenterDigits(name, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            content.Children.Insert(0, name);
        }
        if (vertical) { mark.HorizontalAlignment = text.HorizontalAlignment = HorizontalAlignment.Center; }
        content.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        content.Width = Math.Ceiling(content.DesiredSize.Width + 2 * scale);
        content.Height = Math.Ceiling(content.DesiredSize.Height);
        string label = $"{condition} · {WeatherTemperature(reading.Temperature, true)} · {WeatherPlace(reading)}";
        if (_app.WeatherStale) label += $" · {Loc.T("数据未更新", "Weather data is stale")}";
        AutomationProperties.SetName(text, label);
        return content;
    }

    private void RenderWeather()
    {
        RefreshStatus();
        ShowPageContent(DeckPage.Weather);
        ModelToolbar.Visibility = ApplicationPages.Visibility = Visibility.Collapsed;
        double width = ContentCanvas.Width, height = ContentCanvas.Height;
        if (!double.IsFinite(width) || !double.IsFinite(height)) return;
        ApplyHeader(PanelHeader.For(ToolbarFor(height), height < 170 ? 14 : 20));
        WeatherContent.Margin = new Thickness(_header.Side, WeatherView.Top(height), _header.Side, WeatherView.Bottom);
        if (_weatherView is null)
        {
            if (!_expanded && !_preview) return;
            _weatherView = new WeatherView(_app, this);
            WeatherContent.Children.Clear();
            WeatherContent.Children.Add(_weatherView);
        }
        // The page is built again for each size, and building and laying it out takes several frames (about 20 ms to build, more
        // to lay out): while a drag resizes the panel the page keeps its last build, and is built at the new size once the drag
        // stops or holds still for WeatherResizeSettle.
        if (Resizing)
        {
            _weatherResizeSettle ??= new System.Windows.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(WeatherResizeSettle), System.Windows.Threading.DispatcherPriority.Render,
                (_, _) => { _weatherResizeSettle!.Stop(); if (CurrentPage == DeckPage.Weather) RenderWeatherView(); }, Dispatcher);
            _weatherResizeSettle.Stop(); _weatherResizeSettle.Start();
            return;
        }
        _weatherResizeSettle?.Stop();
        RenderWeatherView();
    }

    private const int WeatherResizeSettle = 140;
    private System.Windows.Threading.DispatcherTimer? _weatherResizeSettle;

    private void RenderWeatherView()
    {
        double width = ContentCanvas.Width, height = ContentCanvas.Height;
        if (_weatherView is null || !double.IsFinite(width) || !double.IsFinite(height)) return;
        _weatherView.Render(width, height, width - 2 * _header.Side, height - _header.Row - WeatherView.Top(height) - WeatherView.Bottom);
    }

    // source is the view that changed the city: it fetches the new one itself. Other views, and changes in the settings, fetch again.
    internal void WeatherSelectionChanged(WeatherView? source = null)
    {
        _app.WeatherSettingsChanged();
        if (_weatherView is { } view && !ReferenceEquals(view, source) && IsVisible) view.ReloadSettings();
    }

    private void ReleaseWeatherView()
    {
        if (_weatherView is null) return;
        _weatherView.Cancel();
        WeatherContent.Children.Clear();
        _weatherView = null;
    }

    // What the page asks of the panel.
    internal void OpenWeatherSettings(bool addCity = false)
    {
        _app.OpenSettingsPage(SettingsWindow.WeatherSettingsPage);
        if (addCity) _app.OpenWeatherAddCity();
    }

    internal void ShowWeatherMenu(Button anchor, ContextMenu menu)
    {
        if (AnchorMenu is { IsOpen: true } && ReferenceEquals(_menuAnchor, anchor)) { CloseSourceMenu(); return; }
        CloseSourceMenu();
        WatchSourceMenu(menu);
        _menuAnchor = anchor; _menuPage = CurrentPage; AnchorMenu = menu;
        menu.PlacementTarget = anchor; menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        UI.Scale(menu, _scale); menu.VerticalOffset = 4 * _scale;
        menu.IsOpen = true;
    }
    internal void CloseWeatherMenu() => CloseSourceMenu();

    private Border ForecastCard(FrameworkElement body, Thickness padding) => new()
    {
        Child = body, Padding = padding, Background = UI.Brush(Look.Hex("fill")), CornerRadius = new CornerRadius(Corner(10))
    };

    private FrameworkElement ForecastIcon(string icon, double size, Brush ink, bool animate = false)
    {
        var picture = Look.HighContrast ? null : ColourfulWeatherIcon(icon, animate);
        return new Viewbox { Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, Child = picture ?? WeatherLineIcon(icon, size, ink) };
    }

    internal static FrameworkElement WeatherLineIcon(string icon, double size, Brush ink, bool matchHeight = false)
    {
        if (icon == RainIcon && !matchHeight) return WeatherRainIcon(size, ink);
        const string cloud = "M 5,19 A 3.5,3.5 0 0 1 5,12 A 5,5 0 0 1 14.8,11 A 4,4 0 1 1 17,19 Z";
        return new Path
        {
            Data = Geometry.Parse(icon switch
            {
                "☀" => "M 12,7 A 5,5 0 1 0 12,17 A 5,5 0 1 0 12,7 M 12,2 V 4 M 12,20 V 22 M 2,12 H 4 M 20,12 H 22 M 5,5 L 6.4,6.4 M 17.6,17.6 L 19,19 M 19,5 L 17.6,6.4 M 6.4,17.6 L 5,19",
                "☾" => "M 19.5,15 A 8,8 0 0 1 9,4.5 A 8.4,8.4 0 1 0 19.5,15 Z",
                "⛅" => cloud + " M 8,8 A 3,3 0 0 1 13,6 M 10,2 V 3 M 4.5,4.5 L 5.5,5.5 M 15.5,4.5 L 14.5,5.5",
                PartlyCloudyNight => cloud + " M 7,8 A 5,5 0 0 1 11,2 A 4,4 0 0 0 15,7",
                "☁" => cloud,
                RainIcon => RainCloud + " " + string.Join(" ", RainDrops),
                "≋" => "M 4,7 H 18 M 7,12 H 21 M 3,17 H 17",
                "❄" => "M 12,3 V 21 M 4.2,7.5 L 19.8,16.5 M 4.2,16.5 L 19.8,7.5 M 9,5 L 12,8 L 15,5 M 9,19 L 12,16 L 15,19",
                WaterIcon => "M 12,2 C 10,6 5,10 5,15 A 7,7 0 0 0 19,15 C 19,10 14,6 12,2 Z",
                "ϟ" => "M 13,2 L 5,14 H 11 L 10,22 L 19,10 H 13 Z",
                _ => "M 7,12 H 17"
            }),
            Width = matchHeight ? size * 1.25 : size, Height = size, Stretch = Stretch.Uniform, Stroke = ink, StrokeThickness = 1.6,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
            VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false
        };
    }

    private static Viewbox WeatherRainIcon(double size, Brush ink)
    {
        Path Stroke(string data) => new()
        {
            Data = Geometry.Parse(data), Stroke = ink, StrokeThickness = 1.65,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round
        };
        var drawing = new Canvas { Width = 24, Height = 27, Children = { Stroke(RainCloud) } };
        foreach (var drop in RainDrops) drawing.Children.Add(Stroke(drop));
        return new Viewbox { Child = drawing, Width = size, Height = size, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center };
    }

    private (Brush Background, Brush Foreground) WeatherCardColours(string? icon)
    {
        var surface = Look.Current.Surface;
        var tint = icon switch
        {
            "☀" => "#C88216",
            "☾" => "#46469A",
            "⛅" => "#AF782C",
            PartlyCloudyNight => "#565597",
            "☁" => "#687582",
            "≋" => "#648785",
            RainIcon => "#236BAB",
            "❄" => "#5396B9",
            "ϟ" => "#8C49AB",
            _ => null
        };
        var baseBrush = new SolidColorBrush(PanelTheme.ToColor(surface));
        if (tint is null) return (baseBrush, UI.Brush(Look.Primary));

        var hue = ThemeColor.Parse(tint) with { A = Look.Current.IsDark ? (byte)166 : (byte)70 };
        var highlight = hue.Over(surface);
        var midpoint = (hue with { A = (byte)(hue.A / 3) }).Over(surface);
        var ink = Look.Current["textPrimary"].EnsureContrast([highlight, midpoint, surface], 4.5);
        var wash = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0), EndPoint = new Point(1, .8),
            GradientStops =
            {
                new GradientStop(PanelTheme.ToColor(highlight), 0),
                new GradientStop(PanelTheme.ToColor(midpoint), .52),
                new GradientStop(PanelTheme.ToColor(surface), 1)
            }
        };
        return (wash, new SolidColorBrush(PanelTheme.ToColor(ink)));
    }

    private string WeatherExtremes(WeatherDay? day, bool abbreviated = false) =>
        $"{(abbreviated ? Loc.T("低", "L") : Loc.T("最低", "Low"))} {WeatherTemperature(day?.Low)}  " +
        $"{(abbreviated ? Loc.T("高", "H") : Loc.T("最高", "High"))} {WeatherTemperature(day?.High)}";
}
