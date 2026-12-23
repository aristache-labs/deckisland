using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DeckIsland.Core;

namespace DeckIsland;

// The Weather widget's Weather Conditions style: a card with the conditions in words, the city, the temperature and the condition's picture, on a sky
// that follows the weather (the colours of the weather page's own sky).
internal sealed partial class DockReplacementBar
{
    // The least width, so short words do not shrink the card; long ones widen it, up to ConditionsWords for them.
    private const double ConditionsWidth = 124, ConditionsWords = 104;
    // White's contrast on the sky: under the words, and under the large figure at the far end.
    private const double WordsContrast = 4.5, FigureContrast = 3;

    // The sky's own hue, darkened only as far as white text needs: a bright fog or snow would swallow it.
    private static Color SkyFor(string hex, double contrast)
    {
        var c = (Color)ColorConverter.ConvertFromString(hex);
        double by = 1;
        while (by > 0.2 && GlassReadability.Contrast(1, GlassReadability.Luminance((c.R / 255.0 * by, c.G / 255.0 * by, c.B / 255.0 * by))) < contrast) by -= 0.02;
        return Color.FromRgb((byte)(c.R * by), (byte)(c.G * by), (byte)(c.B * by));
    }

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
        var left = new StackPanel { MaxWidth = ConditionsWords, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        var words = CardText(condition, 12.5, ink, FontWeights.Bold);
        words.TextTrimming = TextTrimming.CharacterEllipsis;
        left.Children.Add(words);
        var city = CardText(place, 10.5, ink, FontWeights.Medium);
        city.Opacity = 0.92; city.TextTrimming = TextTrimming.CharacterEllipsis;
        left.Children.Add(city);
        var degrees = CardText(temperature, 22, ink, FontWeights.Normal);
        degrees.VerticalAlignment = VerticalAlignment.Center; degrees.Margin = new Thickness(10, 0, 2, 0);
        var (icon, set) = DockShared.StaticWeatherPicture(30);
        set(r.Code, r.Daylight);
        var row = new Grid { Margin = new Thickness(10, 0, 5, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        Grid.SetColumn(degrees, 1); Grid.SetColumn(icon, 2);
        row.Children.Add(left); row.Children.Add(degrees); row.Children.Add(icon);
        var card = Card(double.NaN, row);
        card.MinWidth = ConditionsWidth;
        if (!_highContrast)
        {
            var (top, bottom) = WeatherSkyArt.Colors(SkyOf(r.Code), r.Daylight);
            var sky = new LinearGradientBrush(SkyFor(top, WordsContrast), SkyFor(bottom, FigureContrast), new Point(.3, 0), new Point(1, .4));
            sky.Freeze();
            card.Background = sky;
            card.BorderBrush = Frozen(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF));
        }
        return (card, Loc.T($"{condition}，{place}，{temperature}", $"{condition}, {place}, {temperature}"));
    }
}
