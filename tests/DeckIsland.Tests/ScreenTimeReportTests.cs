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

        var compared = new DeckSettings { ScreenTimeDate = "2026-12-07" };
        compared.ScreenTimeApps["Editor"] = 3600;
        var today = new List<int>(new int[24]);
        today[9] = 1800; today[10] = 1200; today[11] = 600;
        compared.ScreenTimeHours = today;
        var before = new List<int>(new int[24]);
        before[9] = 600; before[10] = 600; before[15] = 3000;
        compared.ScreenTimeHistory["2026-11-30"] = new() { Apps = new() { ["Browser"] = 4200 }, Hours = before };
        compared.ScreenTimeHistory["2026-12-02"] = new() { Apps = new() { ["Browser"] = 900 } };
        var withPrior = new ScreenTimeReport(compared, now);
        check("Screen Time compares today with the same weekday a week earlier, both cut at the start of the current hour",
            withPrior.Compare(withPrior.Today) is { Seconds: 3000, PriorSeconds: 1200, CutHour: 11 } cut && cut.Prior == new DateOnly(2026, 11, 30));
        check("Screen Time hides a comparison whose earlier day has no record",
            withPrior.Compare(withPrior.Today.AddDays(-1)) is null);
        check("Screen Time cannot cut a day kept without hours",
            withPrior.SecondsBefore(new DateOnly(2026, 12, 2), 11) is null && withPrior.SecondsBefore(new DateOnly(2026, 11, 30), 11) == 1200);
        check("Screen Time comparison stops where the history ends",
            withPrior.PriorDay(withPrior.Oldest.AddDays(6)) is null && withPrior.PriorDay(withPrior.Oldest.AddDays(7)) == withPrior.Oldest);
        check("Screen Time today cannot be compared before 01:00",
            new ScreenTimeReport(compared, new DateTime(2026, 12, 7, 0, 30, 0)).Compare(new DateOnly(2026, 12, 7)) is null);
        var early = withPrior.Days(ScreenTimeRange.Week, new DateOnly(2026, 11, 1));
        check("Screen Time week navigation stays whole inside the kept history and never passes today",
            early[0].Date == withPrior.Oldest && early.Length == 7
            && withPrior.Days(ScreenTimeRange.Week, withPrior.Today.AddDays(5))[^1].Date == withPrior.Today);
    }
}
