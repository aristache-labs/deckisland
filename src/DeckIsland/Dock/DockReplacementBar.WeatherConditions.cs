using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DeckIsland.Core;

namespace DeckIsland;

// The Weather Conditions widget: a card with the conditions in words, the city, the temperature and the condition's picture, on a sky
// that follows the weather (the colours of the weather page's own sky). Its click opens the same weather panel as the Weather widget.
internal sealed partial class DockReplacementBar
{
    private const double ConditionsCardWidth = 184;

    // The sky behind the card, by the weather code: the kinds the weather page draws (WeatherView.Sky).
    private static string SkyOf(int? code) => (code ?? 3) switch
    {
        0 => "clear",
        1 or 2 => "partly",
        45 or 48 => "fog",
        95 or 96 or 97 or 99 => "storm",
        var c when WeatherText.Snow(c) => "snow",
        var c when WeatherText.Precipitation(c) => "rain",
        _ => "cloudy",
    };

    private (FrameworkElement?, string?) WeatherConditionsCard()
    {
        if (WeatherReadingNow is not { } r) return (null, null);
        string condition = MainWindow.WeatherCondition(r.Code, r.Daylight).Condition, temperature = Deg(r.Temperature);
        string place = r.Place.Name.Length == 0 ? Loc.T("当前位置", "Current location") : City.FirstOf(r.Place.Name).Split(',')[0].Trim();
        // White on the sky whatever the theme, as the weather page's own sky card; high contrast keeps the bar's ink and surface.
        Brush ink = _highContrast ? _ink : Brushes.White;
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(CardText(condition, 12.5, ink, FontWeights.Bold));
        var city = CardText(place, 10.5, ink, FontWeights.Normal);
        city.Opacity = 0.8; city.TextTrimming = TextTrimming.CharacterEllipsis;
        left.Children.Add(city);
        var degrees = CardText(temperature, 22, ink, FontWeights.Light);
        degrees.VerticalAlignment = VerticalAlignment.Center; degrees.Margin = new Thickness(6, 0, 2, 0);
        var (icon, set) = DockShared.StaticWeatherPicture(30);
        set(r.Code, r.Daylight);
        var row = new Grid { Margin = new Thickness(10, 0, 5, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(degrees, 1); Grid.SetColumn(icon, 2);
        row.Children.Add(left); row.Children.Add(degrees); row.Children.Add(icon);
        var card = Card(ConditionsCardWidth, row);
        if (!_highContrast)
        {
            var (top, bottom) = WeatherSkyArt.Colors(SkyOf(r.Code), r.Daylight);
            var sky = new LinearGradientBrush((Color)ColorConverter.ConvertFromString(top), (Color)ColorConverter.ConvertFromString(bottom), new Point(0, 0), new Point(.4, 1));
            sky.Freeze();
            card.Background = sky;
            card.BorderBrush = Frozen(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
        }
        return (card, Loc.T($"{condition}，{place}，{temperature}", $"{condition}, {place}, {temperature}"));
    }

    // The weather panel from this widget's own button (ToggleWeather opens it from the Weather widget's).
    public void ToggleWeatherFrom(FrameworkElement from)
    {
        _weatherWarning = null;
        Panel.Toggle("weather", from, DockReplacementWeather.Size, WeatherView, focus: from.IsKeyboardFocused);
    }
}
