namespace DeckIsland.Core;

public enum ScreenTimeRange { Month, Week, Day }

public sealed class ScreenTimeReport(DeckSettings settings, DateTime now)
{
    public DateOnly Today { get; } = DateOnly.FromDateTime(now);
    public DateOnly Oldest => Today.AddDays(1 - ScreenTime.KeepDays);
    public DateOnly Clamp(DateOnly day) => day < Oldest ? Oldest : day > Today ? Today : day;

    public (DateOnly Date, int? Seconds)[] Days(ScreenTimeRange range) =>
        Enumerable.Range(0, range == ScreenTimeRange.Week ? 7 : ScreenTime.KeepDays)
            .Reverse().Select(back => Today.AddDays(-back)).Select(day => (day, DayTotal(day))).ToArray();

    public double? Average(IEnumerable<(DateOnly Date, int? Seconds)> days) =>
        days.Where(day => day.Date < Today).Select(day => (double?)day.Seconds).Average();

    public double? PreviousWeekAverage(DateOnly day) => day >= Today ? null :
        Enumerable.Range(1, 7).Select(back => day.AddDays(-back)).Where(date => date >= Oldest)
            .Select(date => (double?)DayTotal(date)).Average();

    private int? DayTotal(DateOnly day)
    {
        var (key, apps, hours, extra) = Stored(day);
        int hourly = hours.Sum();
        return hourly == 0 && extra?.AppHours?.Count > 0 ? Read(day).Total : Total(key, apps, hourly);
    }

    public ScreenTimeReading Read(DateOnly day)
    {
        var (key, apps, hours, extra) = Stored(day);
        var byApp = (extra?.AppHours ?? [])
            .Where(app => app.Value is { Count: 24 } && app.Value.Any(seconds => seconds > 0))
            .GroupBy(app => app.Key, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(app => app.Key, app => app.First().Value.Select(seconds => Math.Clamp(seconds, 0, 3600)).ToArray(),
                StringComparer.OrdinalIgnoreCase);
        int[] appSums = Enumerable.Range(0, 24).Select(hour => byApp.Values.Sum(series => series[hour])).ToArray();
        bool hasHours = hours.Any(seconds => seconds > 0);
        int[] totals = hasHours ? hours.ToArray() : appSums.Select(seconds => Math.Min(3600, seconds)).ToArray();
        // A capped or inconsistent hour cannot be split faithfully, so keep its combined total.
        for (int hour = 0; hour < 24; hour++)
            if (appSums[hour] > totals[hour])
                foreach (var series in byApp.Values) series[hour] = 0;
        return new(Total(key, apps, totals.Sum()), apps, totals.All(seconds => seconds == 0) ? [] : totals, byApp);
    }

    private (string Key, IReadOnlyList<KeyValuePair<string, int>> Apps, IReadOnlyList<int> Hours, ScreenTimeExtra? Extra) Stored(DateOnly day)
    {
        string key = ScreenTime.DayKey(day.ToDateTime(TimeOnly.MinValue));
        var (apps, hours) = ScreenTime.Day(day, settings.ScreenTimeDate, settings.ScreenTimeApps,
            settings.ScreenTimeHours, settings.ScreenTimeHistory, now);
        return (key, apps, hours, settings.ScreenTimeDetails.GetValueOrDefault(key));
    }

    private int? Total(string key, IReadOnlyList<KeyValuePair<string, int>> apps, int hourly)
    {
        int seconds = Math.Max(ScreenTime.Total(apps), hourly);
        return seconds > 0 || key == settings.ScreenTimeDate || settings.ScreenTimeHistory.ContainsKey(key) ? seconds : null;
    }
}

public sealed record ScreenTimeReading(int? Total, IReadOnlyList<KeyValuePair<string, int>> Apps,
    IReadOnlyList<int> Hours, IReadOnlyDictionary<string, int[]> AppHours);
