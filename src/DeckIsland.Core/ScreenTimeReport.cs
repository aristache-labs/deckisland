namespace DeckIsland.Core;

public enum ScreenTimeRange { Month, Week, Day }

public sealed class ScreenTimeReport(DeckSettings settings, DateTime now)
{
    public DateOnly Today { get; } = DateOnly.FromDateTime(now);
    public DateOnly Oldest => Today.AddDays(1 - ScreenTime.KeepDays);
    public DateOnly Clamp(DateOnly day) => day < Oldest ? Oldest : day > Today ? Today : day;

    public (DateOnly Date, int? Seconds)[] Days(ScreenTimeRange range) => Days(range, Today);

    // The range's days ending on `end`, kept whole inside the history: a week can step back until its first day is the oldest kept.
    public (DateOnly Date, int? Seconds)[] Days(ScreenTimeRange range, DateOnly end)
    {
        int count = range == ScreenTimeRange.Week ? 7 : ScreenTime.KeepDays;
        return Enumerable.Range(0, count).Reverse().Select(back => LastDay(range, end).AddDays(-back)).Select(day => (day, DayTotal(day))).ToArray();
    }

    // The last day a range ending on `end` can show: never after today, never so early that its first day leaves the history.
    public DateOnly LastDay(ScreenTimeRange range, DateOnly end)
    {
        int count = range == ScreenTimeRange.Week ? 7 : range == ScreenTimeRange.Day ? 1 : ScreenTime.KeepDays;
        var earliest = Oldest.AddDays(count - 1);
        return end > Today ? Today : end < earliest ? earliest : end;
    }

    // The day a day is compared with: the same weekday one week earlier, while the history still keeps it.
    public DateOnly? PriorDay(DateOnly day) => day.AddDays(-7) >= Oldest ? day.AddDays(-7) : null;

    // A day's seconds before the start of `hour`. Only whole hours are stored, so this is the finest cut there is. Null without a
    // record, or for a day kept without hours (its total cannot be cut).
    public int? SecondsBefore(DateOnly day, int hour)
    {
        var reading = Read(day);
        if (reading.Total is not { } total) return null;
        if (reading.Hours.Count != 24) return total == 0 ? 0 : null;
        return reading.Hours.Take(Math.Clamp(hour, 0, 24)).Sum();
    }

    // A day's total beside the same weekday a week earlier. Today is still running, so both are cut at the start of the current
    // hour (CutHour); before 01:00 there is nothing to compare yet. Null when either side has no record or cannot be cut.
    public ScreenTimeComparison? Compare(DateOnly day)
    {
        if (PriorDay(day) is not { } prior || day > Today) return null;
        if (day == Today)
        {
            int hour = now.Hour;
            return hour > 0 && SecondsBefore(day, hour) is { } current && SecondsBefore(prior, hour) is { } before
                ? new(day, prior, current, before, hour) : null;
        }
        return DayTotal(day) is { } whole && DayTotal(prior) is { } earlier ? new(day, prior, whole, earlier, null) : null;
    }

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

// A day and the day it is compared with. CutHour is set when both were cut at the start of that hour (today, still running).
public sealed record ScreenTimeComparison(DateOnly Day, DateOnly Prior, int Seconds, int PriorSeconds, int? CutHour);

public sealed record ScreenTimeReading(int? Total, IReadOnlyList<KeyValuePair<string, int>> Apps,
    IReadOnlyList<int> Hours, IReadOnlyDictionary<string, int[]> AppHours);
