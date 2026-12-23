using System.Globalization;

namespace DeckIsland.Core;

// The activity widgets (Step 29), after Crest's DownloadsPart, unread.ts, ScreenTimePart, day.ts and WallpaperFace: the downloads'
// caption, the unread badge and the app in front, Screen Time's text and hour bars, the timeline's window and blocks, and which
// wallpaper key a click lands on.
public static class DockReplacementActivity
{
    /// <summary>An unread app's cell and the room between cells; the timeline's width; the wallpaper's thumbnail and key; at scale 1.</summary>
    public const double UnreadSlot = 28, UnreadGap = 6, TimelineWidth = 144, WallThumb = 40, WallKey = 20, WallWidth = 80, HoursWidth = 71;

    /// <summary>"1.2 GB · 4.5 MB/s", "3 · 120 MB · 800 KB/s" for several.</summary>
    public static string DownloadsCaption(int count, long bytes, double bytesPerSecond, CultureInfo culture)
    {
        string text = $"{Bytes(bytes, bytes >= 1L << 30 ? 1 : 0, culture)} · {Bytes((long)bytesPerSecond, 1, culture)}/s";
        return count > 1 ? $"{count} · {text}" : text;
    }

    public static string Bytes(long bytes, int decimals, CultureInfo culture)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double value = Math.Max(0, bytes);
        int unit = 0;
        while (value >= 1024 && unit < units.Length - 1) { value /= 1024; unit++; }
        return value.ToString(unit == 0 ? "0" : "0." + new string('#', Math.Max(1, decimals)), culture) + " " + units[unit];
    }

    /// <summary>The unread pill: none at zero, "99+" past 99.</summary>
    public static string? CountBadge(int count) => count <= 0 ? null : count > 99 ? "99+" : count.ToString(CultureInfo.InvariantCulture);

    /// <summary>Whether a notice is WhatsApp's: the Store app by its id, one installed from a browser by its name.</summary>
    public static bool IsWhatsApp(string appId, string appName) =>
        appId.Contains("whatsapp", StringComparison.OrdinalIgnoreCase) || appName.Trim().Equals("WhatsApp", StringComparison.OrdinalIgnoreCase);

    /// <summary>The app with the most waiting, the first on a tie; -1 for none.</summary>
    public static int UnreadLead(IReadOnlyList<int> counts)
    {
        int lead = -1;
        for (int i = 0; i < counts.Count; i++) if (lead < 0 || counts[i] > counts[lead]) lead = i;
        return lead;
    }

    /// <summary>The cell a click on the version with each app lands on, `x` in the face's px; null by keyboard or with fewer than two.</summary>
    public static int? UnreadSlotAt(double? x, int count)
    {
        if (x is not { } at || count < 2) return null;
        return Math.Clamp((int)Math.Floor((at + UnreadGap / 2) / (UnreadSlot + UnreadGap)), 0, count - 1);
    }

    /// <summary>"2 h 5 min", "45 min", "0 min".</summary>
    public static string ShortDuration(TimeSpan t)
    {
        int minutes = (int)Math.Max(0, t.TotalMinutes);
        return minutes >= 60 ? $"{minutes / 60} h{(minutes % 60 > 0 ? $" {minutes % 60} min" : "")}" : $"{minutes} min";
    }

    /// <summary>An hour's bar in a histogram `max` tall: none at zero, at least 1.5, full at an hour or more.</summary>
    public static double BarHeight(double seconds, double max = 14) => seconds > 0 ? Math.Max(1.5, Math.Min(max, seconds / 3600 * max)) : 0;

    /// <summary>The timeline's window: the whole day, or from 2 hours ago to 6 hours ahead (Upcoming).</summary>
    public static (DateTime From, DateTime To) StripWindow(string version, DateTime now)
    {
        if (version == "ahead") { var at = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0); return (at.AddHours(-2), at.AddHours(6)); }
        return (now.Date, now.Date.AddDays(1));
    }

    /// <summary>The hour the Day timeline card starts at: 7, or the first hour with anything in it when that is earlier.</summary>
    public static int CardStart(IEnumerable<int> busyHours) => Math.Clamp(busyHours.Append(7).Min(), 0, 7);

    /// <summary>An hour's stack, from the foot: each part's offset and height, the whole at most `max` tall and full at an hour.</summary>
    public static IReadOnlyList<(int Index, double Y, double H)> Stack(IReadOnlyList<int> seconds, double max)
    {
        int total = seconds.Sum();
        if (total <= 0) return [];
        double height = BarHeight(total, max), y = 0;
        var parts = new List<(int, double, double)>();
        for (int i = 0; i < seconds.Count; i++)
        {
            if (seconds[i] <= 0) continue;
            double h = height * seconds[i] / total;
            parts.Add((i, y, h));
            y += h;
        }
        return parts;
    }

    public static double XOf(DateTime t, DateTime from, DateTime to, double width) => (t - from) / (to - from) * width;

    /// <summary>Each span that touches the window as its x and width there, cut at the edges and at least `min` wide, kept inside.</summary>
    public static IReadOnlyList<(double X, double W)> Blocks(IEnumerable<(DateTime Start, DateTime End)> spans, DateTime from, DateTime to, double width, double min = 2) =>
        [.. spans.Where(s => s.Start < to && s.End > from).Select(s =>
        {
            double x0 = Math.Max(0, XOf(s.Start, from, to, width)), x1 = Math.Min(width, XOf(s.End, from, to, width));
            double w = Math.Max(min, x1 - x0);
            return (Math.Max(0, Math.Min(x0, width - w)), w);
        })];

    /// <summary>The wallpaper key a click lands on: -1 previous, +1 next, 0 the picture; null without keys or by keyboard.</summary>
    public static int? WallpaperKey(bool keys, double? x) =>
        !keys || x is not { } at ? null : at < WallKey ? -1 : at >= WallWidth - WallKey ? 1 : 0;
}
