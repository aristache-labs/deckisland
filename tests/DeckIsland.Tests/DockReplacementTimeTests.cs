using DeckIsland.Core;
using T = DeckIsland.Core.DockReplacementTime;

internal static class DockReplacementTimeTests
{
    public static void Run(Action<string, bool> check)
    {
        var noon = new DateTime(2026, 2, 15, 12, 0, 0);
        check("Dock time: day share", T.ShareOf(noon, "day") == 0.5 && T.PercentOf(T.ShareOf(new DateTime(2026, 1, 1, 23, 59, 59), "day")) == 99);
        check("Dock time: month and year share", Math.Abs(T.ShareOf(noon, "month") - 14.5 / 28) < 1e-9
            && Math.Abs(T.ShareOf(new DateTime(2024, 12, 31, 12, 0, 0), "year") - 365.5 / 366) < 1e-9);
        var week = T.WeekOf(new DateTime(2026, 12, 17), DayOfWeek.Monday);
        check("Dock time: the week from its first day", week.Count == 7 && week[0] == new DateTime(2026, 12, 14) && week[6] == new DateTime(2026, 12, 20)
            && T.WeekOf(new DateTime(2026, 12, 13), DayOfWeek.Monday)[0] == new DateTime(2026, 12, 7)
            && T.WeekOf(new DateTime(2026, 12, 17), DayOfWeek.Sunday)[0] == new DateTime(2026, 12, 13));
        check("Dock time: differences", T.FormatDiff(-360) == "-6 h" && T.FormatDiff(330) == "+5:30 h" && T.FormatDiff(0) == "0 h");
        var india = TimeZoneInfo.CreateCustomTimeZone("in", TimeSpan.FromMinutes(330), "India", "India");
        check("Dock time: zone difference", T.ZoneDiff(DateTime.UtcNow, india, TimeZoneInfo.Utc) == 330);
        check("Dock time: city names", T.CityName("America/New_York") == "New York" && T.CityName("Tokyo") == "Tokyo");
        check("Dock time: clock text", T.ClockText(0, 5, true) == "12:05" && T.ClockText(13, 5, true) == "1:05" && T.ClockText(9, 5, false) == "09:05");
        check("Dock time: hands", T.HandAngles(3, 0) == (90, 0) && T.HandAngles(15, 30) == (105, 180));
        check("Dock time: timer share", T.TimerShare(TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(20)) == 0.25 && T.TimerShare(TimeSpan.FromMinutes(1), TimeSpan.Zero) == 0);
        check("Dock time: stopwatch text", T.Elapsed(TimeSpan.FromSeconds(247)) == "4:07" && T.Elapsed(TimeSpan.FromSeconds(3847)) == "1:04:07"
            && T.Widest("1:04:07") == "8:88:88");
    }
}
