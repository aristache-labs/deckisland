using System.Globalization;

namespace DeckIsland.Core;

// The bar's weather item and its panel (Step 22), after Crest's WeatherPart.tsx and WeatherView.tsx: the icon and the temperature on
// the bar; the panel shows now over a sky like it, the next eight hours and the week, each day's low to high on the week's own scale.
// Pure: the readings are DeckIsland's own (Weather.cs), every rule takes `now`.
public static class DockReplacementWeather
{
    /// <summary>The island's expanded weather page's size (Crest's panel is 640 x 284), at the user's request.</summary>
    public static readonly (double W, double H) Size = (760, 340);
    public const int HourCount = 8;

    /// <summary>A temperature as the bar writes it, a whole number with a degree sign: "22°".</summary>
    public static string Temp(double? celsius, TemperatureUnit unit) => WeatherText.Figure(celsius, unit) is { } figure ? figure + "°" : "–";

    /// <summary>The next eight hours from the one now begun; hours already past are left out.</summary>
    public static IReadOnlyList<WeatherHour> Hours(IEnumerable<WeatherHour> hours, DateTime now) =>
        [.. hours.Where(h => h.Time > now.AddHours(-1)).Take(HourCount)];

    /// <summary>An hour's label: "Now" for the first, else its time without ":00" ("4 PM", "16").</summary>
    public static string HourLabel(DateTime time, bool first, CultureInfo culture, Func<string, string, string> t) =>
        first ? t("现在", "Now") : time.ToString("t", culture).Replace(":00", "", StringComparison.Ordinal);

    /// <summary>Each day's bar on the week's own scale: where the low starts and how wide to the high, as shares of the track (at least 4 %).</summary>
    public static IReadOnlyList<(double Left, double Width)> WeekBars(IReadOnlyList<WeatherDay> days)
    {
        var lows = days.Select(d => d.Low ?? d.High).OfType<double>().ToList();
        var highs = days.Select(d => d.High ?? d.Low).OfType<double>().ToList();
        if (lows.Count == 0) return [.. days.Select(_ => (0.0, 0.0))];
        double lo = lows.Min(), span = Math.Max(1, highs.Max() - lo);
        return [.. days.Select(d => (d.Low ?? d.High) is not { } low ? (0.0, 0.0)
            : ((low - lo) / span, Math.Max(0.04, ((d.High ?? low) - low) / span)))];
    }

    /// <summary>A temperature as a colour: blue in the cold, teal, yellow, orange in the heat (hsl(h 85% 62%)).</summary>
    public static (byte R, byte G, byte B) Heat(double celsius) => Hsl(Math.Clamp(215 - (celsius + 5) * 5.5, 15, 215), 0.85, 0.62);

    /// <summary>The sky behind now: clear by day, cloud, rain, snow, a storm, or night; dark enough for white text on it.</summary>
    public static (string From, string To) Sky(int? code, bool day) => code switch
    {
        _ when !day => ("#1D2450", "#2C3A6E"),
        null or <= 2 => ("#1C5593", "#2A63A0"),
        <= 48 => ("#3F4F61", "#4D5D6F"),
        <= 67 or (>= 80 and <= 82) => ("#2D4561", "#44607E"),
        <= 77 or 85 or 86 => ("#3F5877", "#4E6A88"),
        _ => ("#362C5C", "#5A4688"),
    };

    /// <summary>Rain in millimetres: one decimal under 10, none from 10.</summary>
    public static string Mm(double mm, CultureInfo culture) => mm.ToString(mm >= 10 ? "0" : "0.#", culture) + " mm";

    /// <summary>Whether a day's rain is worth a figure in the week (Crest leaves out under 0.05 mm).</summary>
    public static bool ShowsRain(double? mm) => mm is >= 0.05;

    /// <summary>Sunrise and sunset worth showing: both known and apart (polar night and midnight sun give the same instant).</summary>
    public static bool ShowsSun(WeatherDay? day) => day is { Sunrise: { } rise, Sunset: { } set } && rise != set;

    /// <summary>Where the arrow points: away from where the wind comes from.</summary>
    public static double WindArrow(double from) => (from + 180) % 360;

    private static (byte, byte, byte) Hsl(double h, double s, double l)
    {
        double c = (1 - Math.Abs(2 * l - 1)) * s, x = c * (1 - Math.Abs(h / 60 % 2 - 1)), m = l - c / 2;
        var (r, g, b) = h switch { < 60 => (c, x, 0d), < 120 => (x, c, 0d), < 180 => (0d, c, x), < 240 => (0d, x, c), < 300 => (x, 0d, c), _ => (c, 0d, x) };
        static byte B(double v) => (byte)Math.Round(Math.Clamp(v, 0, 1) * 255);
        return (B(r + m), B(g + m), B(b + m));
    }
}
