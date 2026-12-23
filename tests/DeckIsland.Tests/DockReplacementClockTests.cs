using System.Globalization;
using DeckIsland.Core;

internal static class DockReplacementClockTests
{
    public static void Run(Action<string, bool> check)
    {
        var en = CultureInfo.GetCultureInfo("en-US");
        string T(string zh, string e) => e;
        var now = new DateTime(2026, 12, 16, 17, 18, 42, 300);

        string At(CultureInfo c, ClockTimeFormat f, bool s) => DockReplacementClock.TimeText(now, s, DockReplacementClock.Culture(c, f)).Replace('\u202f', ' ');
        var de = CultureInfo.GetCultureInfo("de-DE");
        check("Dock clock: Settings' time format", At(en, ClockTimeFormat.Hour24, false) == "17:18" && At(en, ClockTimeFormat.Hour24, true) == "17:18:42"
            && At(de, ClockTimeFormat.Hour12, false) == "5:18 PM" && At(de, ClockTimeFormat.System, false) == "17:18");
        check("Dock clock: the second city is the chosen one, else a world clock, else London", DockReplacementTime.SecondCity("Tokyo", ["Paris"]) == "Tokyo"
            && DockReplacementTime.SecondCity("", ["", "Paris"]) == "Paris" && DockReplacementTime.SecondCity("Nowhere", []) == "London");
        check("Dock clock: city search", WorldClocks.Search("tok").First().City == "Tokyo" && WorldClocks.Search("new y").First().City == "New York"
            && !WorldClocks.Search(" ").Any() && !WorldClocks.Search("zzzz").Any());
        check("Dock clock: which versions show seconds", new[] { "digital", "cardclock", "cardtoday" }.All(DockReplacementWidgetGallery.ShowsSeconds)
            && !new[] { "analog", "zones", "flip", "segment", "weather", "cardflip" }.Any(DockReplacementWidgetGallery.ShowsSeconds));
        check("Dock clock: time and date", DockReplacementClock.TimeText(now, false, en) == "5:18 PM"
            && DockReplacementClock.TimeText(now, true, en) == "5:18:42 PM" && DockReplacementClock.DateText(now, en) == "Wed, Dec 16");
        check("Dock clock: date samples cover the year", DockReplacementClock.DateSamples(2026, en).Count() == 84);
        check("Dock clock: ticks at the next second or minute", DockReplacementClock.NextTick(now, true) == TimeSpan.FromMilliseconds(700)
            && DockReplacementClock.NextTick(now, false) == TimeSpan.FromMilliseconds(60_000 - 42_300 + 50));

        check("Dock clock: short times", DockReplacementClock.ShortTime(now.AddSeconds(-20), now, en, T) == "Now"
            && DockReplacementClock.ShortTime(now.AddMinutes(-5), now, en, T) == "5 min"
            && DockReplacementClock.ShortTime(now.AddHours(-3), now, en, T) == "2:18 PM"
            && DockReplacementClock.ShortTime(now.AddDays(-1), now, en, T) == "Yesterday 5:18 PM"
            && DockReplacementClock.ShortTime(now.AddDays(-3), now, en, T) == "12/13 5:18 PM");

        var grid = DockReplacementClock.MonthGrid(new DateOnly(2026, 12, 16), DayOfWeek.Monday);
        check("Dock clock: month grid", grid.Count == 42 && grid[0].Day == new DateOnly(2026, 11, 30) && !grid[0].InMonth
            && grid[1] == (new DateOnly(2026, 12, 1), true) && grid.Count(d => d.InMonth) == 31);
        check("Dock clock: month shift stays in the read span", DockReplacementClock.Shift(0, -3) == -1 && DockReplacementClock.Shift(1, 5) == 2);

        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        var day = new DateOnly(2026, 12, 16);
        CalendarEvent E(Guid source, int dayOffset, int hour, bool allDay = false) =>
            new($"{source}{dayOffset}{hour}", source, "x", new DateTime(2026, 12, 16 + dayOffset, hour, 0, 0), new DateTime(2026, 12, 16 + dayOffset, hour, 30, 0), allDay, "", null);
        var events = new[] { E(a, 0, 9), E(b, 0, 12), E(a, 0, 15), E(b, 2, 10) };
        check("Dock clock: a dot per source", DockReplacementClock.Dots(events, day).SequenceEqual([a, b]));
        var agenda = DockReplacementClock.Agenda(events, day);
        check("Dock clock: agenda keeps the day and later busy days", agenda.Count == 2 && agenda[0].Events.Count == 3 && agenda[1].Day == day.AddDays(2));
        check("Dock clock: an empty picked day still shows", DockReplacementClock.Agenda(events, day.AddDays(1)) is [{ Events.Count: 0 }, { Events.Count: 1 }]);
        check("Dock clock: day labels", DockReplacementClock.DayLabel(day, day, en, T) == "Today · Wed, Dec 16"
            && DockReplacementClock.DayLabel(day.AddDays(1), day, en, T) == "Tomorrow · Thu, Dec 17" && DockReplacementClock.DayLabel(day.AddDays(2), day, en, T) == "Fri, Dec 18");
        check("Dock clock: past events", DockReplacementClock.Past(E(a, 0, 9), now) && !DockReplacementClock.Past(E(a, 0, 18), now));

        check("Dock clock: panel fits", DockReplacementClock.Fit(900) == ((640, 580), false) && DockReplacementClock.Fit(500) == ((640, 500), false)
            && DockReplacementClock.Fit(460) == ((640, 360), true) && DockReplacementClock.Fit(300) == ((640, 300), true));
    }
}
