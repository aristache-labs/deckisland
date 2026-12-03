using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;

namespace DeckIsland;

public partial class MainWindow
{
    // A weather code's icon at a size: the colour sprite (still when animate is off), or the line icon when not colourful or
    // under high contrast.
    internal static FrameworkElement WeatherGlyph(int? code, bool day, double size, Brush ink, bool highContrast, bool animate, bool colourful = true)
    {
        string icon = WeatherCondition(code, day).Icon;
        var picture = highContrast || !colourful ? null : ColourfulWeatherIcon(icon, animate);
        return new Viewbox { Width = size, Height = size, IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center, Child = picture ?? WeatherLineIcon(icon, size, ink) };
    }

    private static readonly Dictionary<string, (ImageSource Still, ObjectAnimationUsingKeyFrames Cycle)> SpriteCycles = [];

    internal static FrameworkElement? ColourfulWeatherIcon(string icon, bool animate)
    {
        if (icon == RainIcon) return ColourfulRainIcon(48, animate);
        // Sprite sheets sampled from the supplied SVG animations, 72 px per frame and 12 frames per row.
        var (name, frames, milliseconds) = icon switch
        {
            "☀" => ("sunny", 20, 1000),
            "☾" => ("clear-night", 120, 6000),
            "⛅" => ("partly-cloudy-day", 20, 1000),
            PartlyCloudyNight => ("partly-cloudy-night", 60, 3000),
            "☁" => ("cloudy", 40, 2000),
            "≋" => ("fog", 57, 2833),
            "❄" => ("snow", 20, 1000),
            "ϟ" => ("thunderstorm", 60, 3000),
            _ => ("", 0, 0)
        };
        if (frames == 0) return null;
        // Decoded and cut once per sheet: pages built again on every resize step would otherwise decode the PNG each time.
        if (!SpriteCycles.TryGetValue(name, out var sprite))
        {
            var sheet = new BitmapImage(new Uri($"pack://application:,,,/DeckIsland;component/Assets/Weather/{name}.png"));
            sheet.Freeze();
            var cut = new CroppedBitmap[frames];
            const int cell = 72;
            for (int index = 0; index < frames; index++)
            {
                cut[index] = new CroppedBitmap(sheet, new Int32Rect(index % 12 * cell, index / 12 * cell, cell, cell));
                cut[index].Freeze();
            }
            var made = new ObjectAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(milliseconds), RepeatBehavior = RepeatBehavior.Forever };
            for (int index = 0; index < frames; index++)
                made.KeyFrames.Add(new DiscreteObjectKeyFrame(cut[index], KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(index * milliseconds / (double)frames))));
            made.Freeze();
            SpriteCycles[name] = sprite = (cut[frames / 4], made);
        }
        var image = new Image { Width = 48, Height = 48, Source = sprite.Still,
            Stretch = Stretch.Uniform, IsHitTestVisible = false, VerticalAlignment = VerticalAlignment.Center };
        if (!animate) return image;
        var cycle = sprite.Cycle;
        image.IsVisibleChanged += (_, _) => image.BeginAnimation(Image.SourceProperty, image.IsVisible ? cycle : null);
        return image;
    }
}
