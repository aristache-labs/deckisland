using DeckIsland.Core;

internal static class ScreenTimeReportTests
{
    internal static void Run(Action<string, bool> check)
    {
        var now = new DateTime(2026, 12, 7, 11, 0, 0);
        var settings = new DeckSettings();
        var report = new ScreenTimeReport(settings, now);
        var month = report.Days(ScreenTimeRange.Month);
        check("Screen Time 30 days rolls across months and ends today",
            month.Length == 30 && month[0].Date == new DateOnly(2026, 11, 8) && month[^1].Date == report.Today);
        check("Screen Time has no average or chart data on empty history",
            report.Average(month) is null && month.All(day => day.Seconds is null) && report.Read(report.Today).Hours.Count == 0);
        check("Screen Time date navigation stops at each end",
            report.Clamp(report.Oldest.AddDays(-1)) == report.Oldest && report.Clamp(report.Today.AddDays(1)) == report.Today);
        settings.ScreenTimeDate = "2026-12-07";
        settings.ScreenTimeApps["Editor"] = 900;
        var hours = new List<int>(new int[24]);
        hours[10] = 1800;
        settings.ScreenTimeHours = hours;
        settings.ScreenTimeHistory["2026-12-06"] = new() { Apps = new() { ["Browser"] = 7200 } };
        settings.ScreenTimeHistory["2026-12-05"] = new();
        var week = report.Days(ScreenTimeRange.Week);
        check("Screen Time week marks a missing day separately from an explicit zero and excludes today from the average",
            week.Length == 7 && week[0].Date == new DateOnly(2026, 12, 1)
            && week[^1].Seconds == 1800 && week[^3].Seconds == 0 && week[^4].Seconds is null && report.Average(week) == 3600);
        check("Screen Time Day comparison uses only recorded days before the selected date and skips today",
            report.PreviousWeekAverage(report.Today) is null && report.PreviousWeekAverage(report.Today.AddDays(-1)) == 0
            && report.PreviousWeekAverage(report.Today.AddDays(-2)) is null);
        check("Screen Time daily app totals alone leave hourly data unavailable",
            report.Read(report.Today.AddDays(-1)) is { Total: 7200, Hours.Count: 0, AppHours.Count: 0 });
        check("Screen Time combined hours remain available without per-app detail",
            report.Read(report.Today).Hours[10] == 1800 && report.Read(report.Today).AppHours.Count == 0);
        var appHours = new List<int>(new int[24]);
        appHours[10] = 300;
        settings.ScreenTimeDetails["2026-12-07"] = new() { AppHours = new() { ["editor"] = appHours } };
        var partial = report.Read(report.Today);
        check("Screen Time partial app attribution uses the actual sample and preserves the combined hour",
            partial.AppHours["Editor"][10] == 300 && partial.Hours[10] == 1800 && partial.Apps[0].Value == 900);
        appHours[10] = 2400;
        check("Screen Time inconsistent app detail cannot overflow the combined hour",
            report.Read(report.Today).AppHours["Editor"][10] == 0 && report.Read(report.Today).Hours[10] == 1800);
        settings.ScreenTimeHours = [];
        check("Screen Time surviving per-app samples can establish an hour",
            report.Read(report.Today).Hours[10] == 2400 && report.Days(ScreenTimeRange.Month)[^1].Seconds == 2400);
    }
}
