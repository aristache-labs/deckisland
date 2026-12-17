namespace DeckIsland.Core;

// The weather versions and productivity widgets (Step 28), after Crest's WeatherFaces, hours.ts, awake.ts, NextEventPart and
// ProductivityFaces: where the sun stands between sunrise and sunset, Keep awake's durations and time left, the next event's caption
// and the to-do ring's share.
public static class DockReplacementProductivity
{
    /// <summary>Keep awake's durations in its menu, in minutes; null (Until turned off) follows them.</summary>
    public static readonly int[] AwakeMinutes = [30, 60, 120];
    /// <summary>Room for the next event's or the note's text, as Crest's titleMax.</summary>
    public const double TextMax = 160;

    /// <summary>
    /// The sunrise and sunset the sun face shows at `now`: today's while the sun has yet to set, else tomorrow's; `Share` how far the sun
    /// has gone from rise to set, null before it rises. Null on polar night (no rise) and midnight sun (a day or more of light).
    /// </summary>
    public static (DateTime Rise, DateTime Set, double? Share)? SunNow(IEnumerable<(DateTime? Rise, DateTime? Set)> days, DateTime now)
    {
        foreach (var (rise, set) in days.Take(2))
        {
            if (rise is not { } r || set is not { } s || r == s) continue;
            if (s > now) return s - r >= TimeSpan.FromDays(1) ? null : (r, s, now < r ? null : (now - r) / (s - r));
        }
        return null;
    }

    /// <summary>The sun's place on an arc of radius `radius` about (cx, cy): left at sunrise, right at sunset.</summary>
    public static (double X, double Y) SunPoint(double share, double cx, double cy, double radius)
    {
        double a = Math.PI * (1 - Math.Clamp(share, 0, 1));
        return (cx + radius * Math.Cos(a), cy - radius * Math.Sin(a));
    }

    /// <summary>"1:05", "0:30": the minutes left, rounded up, so it never shows 0:00 while still on.</summary>
    public static string LeftMinutes(TimeSpan left)
    {
        int m = (int)Math.Ceiling(Math.Max(0, left.TotalMinutes));
        return $"{m / 60}:{m % 60:00}";
    }

    /// <summary>"14:30 Standup": the next timed event's start before its title.</summary>
    public static string EventCaption(DateTime start, string title, string time) => $"{time} {title.Trim()}".Trim();

    /// <summary>The to-do ring's share done, 0 to 1; full once every task is done, empty with none.</summary>
    public static double TodoShare(int done, int total) => total > 0 ? Math.Clamp((double)done / total, 0, 1) : 0;

    /// <summary>A note's first line that has words, without list or heading marks; empty when it has none.</summary>
    public static string NoteLine(string? text) =>
        (text ?? "").Split('\n').Select(l => l.Trim().TrimStart('#', '-', '*', '>', ' ', '\t').Trim()).FirstOrDefault(l => l.Length > 0) ?? "";
}
