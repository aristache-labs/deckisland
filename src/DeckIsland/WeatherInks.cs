using System.Windows.Media;
using DeckIsland.Core;

namespace DeckIsland;

// Ported from BrimDeck (WeatherIcons.cs): only the theme colors of the weather's parts. The page draws DeckIsland's own animated
// icons (WeatherSprites) rather than BrimDeck's static ones.
// The parts of a weather icon that take a color of their own.
public enum WeatherInk { Cloud, Sun, Moon, Rain, Snow, Mist, Dust }

// The colors of the weather icons' parts, from the panel's theme: the cloud in the primary text color, the sun and lightning in the
// caution color, the moon in an indigo night blue (#9B9DF4, moved just far enough to read on the theme's surface), rain drops in the accent, snow and hail half way between the accent and the
// primary text, fog and haze in the secondary text, dust half way between the caution color and the secondary text. Under high
// contrast every part is the primary text.
internal sealed class WeatherInks
{
    private readonly Brush[] _brushes;
    private readonly string[] _colors;
    public WeatherInks(PanelLook look)
    {
        string primary = look.Primary, sun = look.Hex("caution"), accent = look.Accent, secondary = look.Secondary;
        // A see-through theme color (the dark theme's secondary text is #9EEBEBF5) as it shows on the surface: mixing it as it is
        // would drop its transparency and take the bright color under it.
        string Solid(string color) => Flat(look, color);
        string[] colors = look.HighContrast ? [primary, primary, primary, primary, primary, primary, primary]
            : [primary, sun, look.Readable(Moon), accent, AgendaDraw.Mix(accent, primary, .5), Solid(secondary), AgendaDraw.Mix(sun, Solid(secondary), .5)];
        _colors = colors;
        _brushes = [.. colors.Select(color => (Brush)UI.Brush(color))];
    }
    public Brush this[WeatherInk ink] => _brushes[(int)ink];
    // A theme color as it shows on the theme's surface, without transparency.
    internal static string Flat(PanelLook look, string color)
    {
        var c = (Color)ColorConverter.ConvertFromString(color);
        var s = (Color)ColorConverter.ConvertFromString(look.Hex("surface"));
        double a = c.A / 255.0;
        byte Part(byte over, byte under) => (byte)Math.Round(under + (over - under) * a);
        return Color.FromRgb(Part(c.R, s.R), Part(c.G, s.G), Part(c.B, s.B)).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }
    public string Hex(WeatherInk ink) => _colors[(int)ink];
    // The moon's own color: neither a theme color nor yellow, a night blue clearly apart from the rain's accent.
    private const string Moon = "#9B9DF4";
}
