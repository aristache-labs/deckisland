using AgentSpeed.Presentation.Localization;

namespace AgentSpeed.Presentation.Updates;

// Port note: the member of upstream UpdateText the cost text uses.
public static class UpdateText
{
    internal static string RelativeTime(DateTimeOffset last, DateTimeOffset now, Localizer localizer, TimeZoneInfo zone)
    {
        var elapsed = now - last;
        if (elapsed < TimeSpan.FromMinutes(1))
        {
            return localizer["time.justNow"];
        }

        if (elapsed < TimeSpan.FromHours(1))
        {
            return localizer.Format("time.minutesAgo", (int)elapsed.TotalMinutes);
        }

        var local = TimeZoneInfo.ConvertTime(last, zone);
        var today = TimeZoneInfo.ConvertTime(now, zone);
        var culture = localizer.Culture;
        return local.Date == today.Date
            ? local.ToString("t", culture)
            : local.ToString("g", culture);
    }
}
