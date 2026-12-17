using System.Globalization;
using DeckIsland.Core;

internal static class DockReplacementWeatherTests
{
    public static void Run(Action<string, bool> check)
    {
        var en = CultureInfo.GetCultureInfo("en-US");
        string T(string zh, string e) => e;
        var now = new DateTime(2026, 12, 17, 14, 20, 0);

        check("Dock weather: temperatures", DockReplacementWeather.Temp(21.6, TemperatureUnit.Celsius) == "22°"
            && DockReplacementWeather.Temp(0, TemperatureUnit.Fahrenheit) == "32°" && DockReplacementWeather.Temp(null, TemperatureUnit.Celsius) == "–");

        var hours = Enumerable.Range(-2, 12).Select(i => new WeatherHour(now.Date.AddHours(14 + i), 5, 3, true, 0)).ToList();
        var next = DockReplacementWeather.Hours(hours, now);
        check("Dock weather: the next eight hours from the one begun", next.Count == 8 && next[0].Time == now.Date.AddHours(14));
        check("Dock weather: hour labels", DockReplacementWeather.HourLabel(now, true, en, T) == "Now"
            && DockReplacementWeather.HourLabel(now.Date.AddHours(16), false, en, T) == "4 PM");

        var days = new[] { Day(0, 10), Day(5, 20), Day(null, null), Day(10, 10) };
        var bars = DockReplacementWeather.WeekBars(days);
        check("Dock weather: week bars on the week's scale", bars[0] == (0, 0.5) && bars[1] == (0.25, 0.75) && bars[2] == (0, 0) && bars[3] == (0.5, 0.04));
        check("Dock weather: no days, no bars", DockReplacementWeather.WeekBars([Day(null, null)]) is [(0, 0)]);

        check("Dock weather: heat colours", DockReplacementWeather.Heat(-20) == DockReplacementWeather.Heat(-5) && DockReplacementWeather.Heat(40) == DockReplacementWeather.Heat(35)
            && DockReplacementWeather.Heat(-5).B > DockReplacementWeather.Heat(-5).R && DockReplacementWeather.Heat(30).R > DockReplacementWeather.Heat(30).B);
        check("Dock weather: skies", DockReplacementWeather.Sky(0, false).From == "#1D2450" && DockReplacementWeather.Sky(1, true).From == "#1C5593"
            && DockReplacementWeather.Sky(45, true).From == "#3F4F61" && DockReplacementWeather.Sky(81, true).From == "#2D4561"
            && DockReplacementWeather.Sky(75, true).From == "#3F5877" && DockReplacementWeather.Sky(95, true).From == "#362C5C");
        check("Dock weather: rain", DockReplacementWeather.Mm(3.25, en) == "3.3 mm" && DockReplacementWeather.Mm(12.4, en) == "12 mm"
            && DockReplacementWeather.ShowsRain(0.05) && !DockReplacementWeather.ShowsRain(0.04) && !DockReplacementWeather.ShowsRain(null));
        check("Dock weather: sun", DockReplacementWeather.ShowsSun(Day(0, 1) with { Sunrise = now, Sunset = now.AddHours(8) })
            && !DockReplacementWeather.ShowsSun(Day(0, 1) with { Sunrise = now, Sunset = now }) && !DockReplacementWeather.ShowsSun(null));
        check("Dock weather: wind arrow", DockReplacementWeather.WindArrow(270) == 90 && DockReplacementWeather.WindArrow(90) == 270);
    }

    private static WeatherDay Day(double? low, double? high) => new(new DateOnly(2026, 12, 17), 1, high, low);
}
