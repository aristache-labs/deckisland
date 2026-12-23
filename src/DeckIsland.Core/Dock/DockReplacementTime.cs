namespace DeckIsland.Core;

// The time widgets (Step 27), after Crest's progress.ts, zones.ts, looks.ts and calendar model.ts: how much of the day, the month or
// the year has gone, this week's days, another zone's difference and city, the clock's text and hands, the timer's ring and the
// stopwatch's text.
public static class DockReplacementTime
{
    /// <summary>Most cities the Cities version shows; the analog dial, a city's dial, the timer's ring, at scale 1.</summary>
    public const int MaxCities = 3;
    public const double Analog = 22, CityDial = 18, TimerRing = 16;

    /// <summary>The share of the day, the month or the year gone at `now`, 0 to 1.</summary>
    public static double ShareOf(DateTime now, string span)
    {
        double day = now.TimeOfDay.TotalSeconds / 86400;
        return span switch
        {
            "month" => (now.Day - 1 + day) / DateTime.DaysInMonth(now.Year, now.Month),
            "year" => (now.DayOfYear - 1 + day) / (DateTime.IsLeapYear(now.Year) ? 366 : 365),
            _ => day,
        };
    }

    /// <summary>The whole percent gone, never rounded up: 99 % until the very end.</summary>
    public static int PercentOf(double share) => (int)Math.Floor(share * 100 + 1e-9);

    /// <summary>This week's seven days from `first`, the week's first day in the language.</summary>
    public static IReadOnlyList<DateTime> WeekOf(DateTime now, DayOfWeek first)
    {
        var start = now.Date.AddDays(-(((int)now.DayOfWeek - (int)first + 7) % 7));
        return [.. Enumerable.Range(0, 7).Select(i => start.AddDays(i))];
    }

    /// <summary>How far ahead of `here` the zone is at `utc`, in minutes.</summary>
    public static int ZoneDiff(DateTime utc, TimeZoneInfo zone, TimeZoneInfo here) =>
        (int)Math.Round((zone.GetUtcOffset(utc) - here.GetUtcOffset(utc)).TotalMinutes);

    /// <summary>The Two time zones clock's second city: the one chosen, else the first world clock, else London.</summary>
    public static string SecondCity(string chosen, IEnumerable<string> world) =>
        world.Prepend(chosen).FirstOrDefault(c => c.Length > 0 && WorldClocks.Zone(c) is not null) ?? "London";

    /// <summary>"+5:30 h", "-6 h", "0 h".</summary>
    public static string FormatDiff(int minutes)
    {
        int a = Math.Abs(minutes);
        string sign = minutes > 0 ? "+" : minutes < 0 ? "-" : "";
        return $"{sign}{a / 60}{(a % 60 != 0 ? $":{a % 60:00}" : "")} h";
    }

    /// <summary>An IANA-style name's city ("America/New_York" → "New York"); a name without a slash stays as it is.</summary>
    public static string CityName(string zone) => zone.Split('/')[^1].Replace('_', ' ');

    /// <summary>"9:05" on a 12-hour clock, "09:05" on a 24-hour one.</summary>
    public static string ClockText(int hours, int minutes, bool h12) => $"{(h12 ? (hours % 12 == 0 ? 12 : hours % 12).ToString() : hours.ToString("00"))}:{minutes:00}";

    /// <summary>The hour and minute hands' angles, degrees clockwise from 12.</summary>
    public static (double Hour, double Minute) HandAngles(int hours, int minutes) => ((hours % 12) * 30 + minutes * 0.5, minutes * 6);

    /// <summary>What is left of the timer, 0 to 1, emptying as it runs.</summary>
    public static double TimerShare(TimeSpan remaining, TimeSpan duration) =>
        duration > TimeSpan.Zero ? Math.Clamp(remaining / duration, 0, 1) : 0;

    /// <summary>"4:07", "1:04:07": the hours only once there are some.</summary>
    public static string Elapsed(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        return t.TotalHours >= 1 ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}" : $"{t.Minutes}:{t.Seconds:00}";
    }

    /// <summary>The text with every digit an 8, for a room that does not move as it counts.</summary>
    public static string Widest(string text) => new([.. text.Select(c => char.IsDigit(c) ? '8' : c)]);
}
