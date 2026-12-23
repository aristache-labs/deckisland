using System.Globalization;

namespace DeckIsland.Core;

// The bar's clock and its panel (Step 21), after Crest's BarClock.tsx, CalendarView.tsx, NoticesView.tsx, notices/format.ts and
// panelModel.ts (fitClock): the time over the date, and a click opens the notices over the month and the agenda. Pure: every rule takes
// `now` and the culture.
public static class DockReplacementClock
{
    // --- The clock ---

    /// <summary>`culture` with the time written as Settings' time format asks; System keeps the culture's own.</summary>
    public static CultureInfo Culture(CultureInfo culture, ClockTimeFormat format)
    {
        if (format == ClockTimeFormat.System) return culture;
        var asked = (CultureInfo)culture.Clone();
        var times = asked.DateTimeFormat;
        bool h12 = format == ClockTimeFormat.Hour12;
        (times.ShortTimePattern, times.LongTimePattern) = h12 ? ("h:mm tt", "h:mm:ss tt") : ("HH:mm", "HH:mm:ss");
        // A culture that writes 24 hours may have no words for the halves of the day.
        if (h12 && times.AMDesignator.Length == 0) (times.AMDesignator, times.PMDesignator) = ("AM", "PM");
        return asked;
    }

    /// <summary>The time as the culture writes it ("5:18 PM", "17:18"), with seconds when asked.</summary>
    public static string TimeText(DateTime now, bool seconds, CultureInfo culture) => now.ToString(seconds ? "T" : "t", culture);

    /// <summary>The date under the time, Crest's weekday, day and month, all short: "Wed, Dec 16" in English.</summary>
    public static string DateText(DateTime now, CultureInfo culture) =>
        now.ToString("ddd", culture) + ", " + now.ToString(culture.DateTimeFormat.MonthDayPattern.Replace("MMMM", "MMM", StringComparison.Ordinal), culture);

    /// <summary>Every date the clock may write this year, for the room it keeps so it never changes width.</summary>
    public static IEnumerable<string> DateSamples(int year, CultureInfo culture) =>
        Enumerable.Range(1, 12).SelectMany(m => Enumerable.Range(0, 7).Select(d => DateText(new DateTime(year, m, 28).AddDays(-d), culture)));

    /// <summary>How long until the clock next changes: the next second, or the next minute plus 50 ms, as Crest's tick.</summary>
    public static TimeSpan NextTick(DateTime now, bool seconds) => seconds
        ? TimeSpan.FromMilliseconds(1000 - now.Millisecond)
        : TimeSpan.FromMilliseconds(60_000 - (now.Second * 1000 + now.Millisecond) + 50);

    // --- The notices ---

    /// <summary>"Now", "5 min", the time today, "Yesterday 14:05", then the day and month with the time.</summary>
    public static string ShortTime(DateTime at, DateTime now, CultureInfo culture, Func<string, string, string> t)
    {
        var ago = now - at;
        if (ago < TimeSpan.FromMinutes(1)) return t("刚刚", "Now");
        if (ago < TimeSpan.FromHours(1)) return t($"{(int)ago.TotalMinutes} 分钟", $"{(int)ago.TotalMinutes} min");
        string time = at.ToString("t", culture);
        if (at.Date == now.Date) return time;
        if (at.Date == now.Date.AddDays(-1)) return t($"昨天 {time}", $"Yesterday {time}");
        return $"{at.ToString(culture.DateTimeFormat.ShortDatePattern.Replace("yyyy", "", StringComparison.Ordinal).Trim('/', '-', '.', ' '), culture)} {time}";
    }

    // --- The calendar ---

    /// <summary>The months the panel can show, from the last to two ahead: the span the calendar is read for.</summary>
    public const int ShiftBack = -1, ShiftAhead = 2;
    public static int Shift(int shift, int by) => Math.Clamp(shift + by, ShiftBack, ShiftAhead);

    /// <summary>The month around `month` as 6 weeks of 7 days from `first`, each with whether it is in the month.</summary>
    public static IReadOnlyList<(DateOnly Day, bool InMonth)> MonthGrid(DateOnly month, DayOfWeek first)
    {
        var one = new DateOnly(month.Year, month.Month, 1);
        var start = one.AddDays(-(((int)one.DayOfWeek - (int)first + 7) % 7));
        return [.. Enumerable.Range(0, 42).Select(i => start.AddDays(i)).Select(d => (d, d.Month == one.Month))];
    }

    /// <summary>The sources with events on `day`, in order of first appearance, at most three, for the dots under its number.</summary>
    public static IReadOnlyList<Guid> Dots(IEnumerable<CalendarEvent> events, DateOnly day) =>
        [.. CalendarFeed.On(events, day).Select(e => e.Source).Distinct().Take(3)];

    /// <summary>The agenda from `from`: that day always, the next `days - 1` only where something is on.</summary>
    public static IReadOnlyList<(DateOnly Day, IReadOnlyList<CalendarEvent> Events)> Agenda(IEnumerable<CalendarEvent> events, DateOnly from, int days = 7)
    {
        var list = events as IReadOnlyCollection<CalendarEvent> ?? [.. events];
        return [.. Enumerable.Range(0, days).Select(i => (Day: from.AddDays(i), Events: (IReadOnlyList<CalendarEvent>)CalendarFeed.On(list, from.AddDays(i))))
            .Where((d, i) => i == 0 || d.Events.Count > 0)];
    }

    /// <summary>"Today · Wed, Dec 16", "Tomorrow · …", or the date alone.</summary>
    public static string DayLabel(DateOnly day, DateOnly today, CultureInfo culture, Func<string, string, string> t)
    {
        string date = DateText(day.ToDateTime(TimeOnly.MinValue), culture);
        return day == today ? $"{t("今天", "Today")} · {date}" : day == today.AddDays(1) ? $"{t("明天", "Tomorrow")} · {date}" : date;
    }

    /// <summary>Past: ended, or a zero-length event already begun.</summary>
    public static bool Past(CalendarEvent e, DateTime now) => e.End <= now && !(e.End == e.Start && e.Start > now);

    // --- The panel ---

    /// <summary>The calendar half: Crest's Calendar panel (560 x 294), made larger at the user's request, its month and agenda side by side.</summary>
    public static readonly (double W, double H) CalendarSize = (640, 360);
    /// <summary>The least the notices keep, their title and one notice; below it the calendar shows alone.</summary>
    public const double NoticesMin = 120;
    /// <summary>Both: 220 for the notices over the calendar.</summary>
    public static readonly (double W, double H) Size = (640, 360 + 220);

    /// <summary>The panel in `room` px of height: only the notices give up height, and under their least the calendar is alone.</summary>
    public static ((double W, double H) Size, bool Alone) Fit(double room)
    {
        double h = Math.Min(Size.H, room);
        return h >= CalendarSize.H + NoticesMin ? ((Size.W, h), false) : ((CalendarSize.W, Math.Min(CalendarSize.H, room)), true);
    }
}
