using System.Globalization;

namespace DeckIsland.Core;

/// <summary>A drive as the Disk widget reads it.</summary>
public sealed record DockDrive(string Letter, long Free, long Total, bool Removable, bool System);

/// <summary>An app as Top apps reads it: CPU as a share of the whole machine, memory in bytes.</summary>
public sealed record DockTopApp(string Name, string? Path, double Share, long Memory);

/// <summary>A Bluetooth device's battery as Device batteries reads it.</summary>
public sealed record DockBtBattery(string Id, string Name, bool Connected, int? Battery, bool Audio);

// The hardware and system widgets (Step 25), after Crest's disks.ts, systemWidgets.ts, levels.ts, temps.ts, thermals.ts, format.ts and
// quickPages.ts: which drives, apps and devices a version draws, their figures, their warning levels and the lines' points. Pure.
public static class DockReplacementHardware
{
    /// <summary>A drive under this share free shows red.</summary>
    public const double LowFree = 0.1;
    /// <summary>A Bluetooth battery at or under this shows red; Device batteries shows this many rings at most.</summary>
    public const int BtLow = 20, BtRings = 4;
    /// <summary>The temperature line: 40 points 15 s apart (10 minutes), drawn from 20 to 100 °C.</summary>
    public const int TempCount = 40;
    public static readonly TimeSpan TempStep = TimeSpan.FromSeconds(15);
    public const double TempFloor = 20, TempTop = 100;
    /// <summary>The CPU and network lines: the last 30 s, a point a second.</summary>
    public const int SparkPoints = 30;
    /// <summary>The network's line never scales below 100 KB/s, so a link at rest stays low.</summary>
    public const double NetFloor = 100_000;

    // --- Disk ---

    public static double UsedShare(DockDrive d) => d.Total > 0 ? 1 - Math.Clamp(d.Free, 0, d.Total) / (double)d.Total : 0;
    public static bool LowSpace(DockDrive d) => d.Total > 0 && Math.Clamp(d.Free, 0, d.Total) / (double)d.Total < LowFree;

    /// <summary>The drives a version draws: the system drive, every drive (internal first, by letter), or the fullest.</summary>
    public static IReadOnlyList<DockDrive> BarDisks(IEnumerable<DockDrive> list, string version)
    {
        var ordered = list.OrderBy(d => d.Removable).ThenBy(d => d.Letter, StringComparer.OrdinalIgnoreCase).ToList();
        if (ordered.Count == 0 || version == "all") return ordered;
        if (version == "fullest") return [ordered.Aggregate((a, b) => UsedShare(b) > UsedShare(a) ? b : a)];
        return [ordered.FirstOrDefault(d => d.System) ?? ordered[0]];
    }

    /// <summary>Free space: "512 MB", "9.5 GB", "120 GB", "1.8 TB".</summary>
    public static string DiskSize(long bytes, CultureInfo culture)
    {
        double v = Math.Max(0, bytes);
        string Fig(double x) => x < 9.95 ? x.ToString("0.0", culture) : Math.Round(x).ToString("0", culture);
        if (v >= 999.5 * Math.Pow(1024, 3)) return Fig(v / Math.Pow(1024, 4)) + " TB";
        if (v >= 999.5 * Math.Pow(1024, 2)) return Fig(v / Math.Pow(1024, 3)) + " GB";
        return Math.Round(v / Math.Pow(1024, 2)).ToString("0", culture) + " MB";
    }

    // --- Levels: 0 fine, 1 high, 2 critical ---

    public static int OfShare(double percent) => percent >= 90 ? 2 : percent >= 70 ? 1 : 0;
    public static int OfRate(double bytesPerSecond) => bytesPerSecond >= 50e6 ? 2 : bytesPerSecond >= 10e6 ? 1 : 0;
    public static int TempLevel(bool gpu, double celsius) => celsius >= (gpu ? 90 : 95) ? 2 : celsius >= (gpu ? 80 : 85) ? 1 : 0;

    // --- Top apps ---

    /// <summary>The figure beside an app: its CPU share ("4.2%", "37%") or its memory ("812M", "1.4G").</summary>
    public static string AppFigure(DockTopApp app, bool ram, CultureInfo culture)
    {
        if (ram)
        {
            double mb = Math.Max(0, app.Memory) / 1_048_576.0;
            return mb >= 999.5 ? (mb / 1024).ToString("0.0", culture) + "G" : Math.Round(mb).ToString("0", culture) + "M";
        }
        double share = Math.Clamp(app.Share, 0, 100);
        return (share < 9.95 ? share.ToString("0.0", culture) : Math.Round(share).ToString("0", culture)) + "%";
    }

    // --- Battery ---

    /// <summary>How many of `count` parts are lit: the first as soon as there is any charge, none while it is unknown.</summary>
    public static int BatteryLit(int? percent, int count) => percent is not { } p ? 0 : Math.Clamp((int)Math.Ceiling(p * count / 100.0), 0, count);

    /// <summary>The gauge's needle in degrees from straight up: -90 empty, 90 full.</summary>
    public static double NeedleAngle(int? percent) => -90 + Math.Clamp(percent ?? 0, 0, 100) * 1.8;

    /// <summary>Whether a battery version writes its percentage beside the shape: the ring has it inside, Classic only with the setting.</summary>
    public static bool BatteryFigured(string version, bool percent) => version != "ring" && (version != "classic" || percent);

    // --- Bluetooth ---

    /// <summary>The devices a version draws: connected ones with a battery; the lowest alone, or up to four lowest by name.</summary>
    public static IReadOnlyList<DockBtBattery> BtShown(IEnumerable<DockBtBattery> list, string version)
    {
        var charged = list.Where(d => d.Connected && d.Battery is not null).OrderBy(d => d.Battery).ThenBy(d => d.Name, StringComparer.CurrentCulture).ToList();
        return version == "lowest" ? [.. charged.Take(1)] : [.. charged.Take(BtRings).OrderBy(d => d.Name, StringComparer.CurrentCulture)];
    }

    // --- Lines ---

    /// <summary>A line's points in a `w` x `h` box, 0 at the bottom and `max` at the top, a pixel in from each edge; a gap is skipped.</summary>
    public static IReadOnlyList<(double X, double Y)> LinePoints(IReadOnlyList<double?> values, double max, double w = 40, double h = 16)
    {
        double step = w / Math.Max(1, values.Count - 1);
        var points = new List<(double, double)>();
        for (int i = 0; i < values.Count; i++)
            if (values[i] is { } v && !double.IsNaN(v))
                points.Add((Math.Round(i * step, 1), Math.Round(h - 1 - Math.Clamp(v, 0, max) / max * (h - 2), 1)));
        return points;
    }

    /// <summary>The top of the network's line: the busier of download and upload over the window, never under NetFloor.</summary>
    public static double NetMax(IEnumerable<double?> down, IEnumerable<double?> up) =>
        down.Concat(up).OfType<double>().Where(v => !double.IsNaN(v)).DefaultIfEmpty(0).Max() is var m && m > NetFloor ? m : NetFloor;

    /// <summary>The last `count` readings for a chart that scrolls: a younger history rests at zero before its first.</summary>
    public static IReadOnlyList<double?> Filled(IReadOnlyList<double> history, int count) =>
        [.. Enumerable.Repeat<double?>(0, Math.Max(0, count - history.Count)), .. history.TakeLast(count).Select(v => (double?)v)];

    /// <summary>A temperature series as the line draws it: padded at its start, so a line younger than 10 minutes grows in from the right.</summary>
    public static IReadOnlyList<(double X, double Y)> TempPoints(IReadOnlyList<double?> line)
    {
        var padded = Enumerable.Repeat<double?>(null, Math.Max(0, TempCount - line.Count)).Concat(line.Skip(Math.Max(0, line.Count - TempCount)))
            .Select(v => v - TempFloor).ToList();
        return LinePoints(padded, TempTop - TempFloor);
    }

    /// <summary>A rolling series: `value` appended, the oldest dropped past `count`; a new list.</summary>
    public static IReadOnlyList<double?> Push(IReadOnlyList<double?> series, double? value, int count) =>
        [.. series.Skip(Math.Max(0, series.Count + 1 - count)), value];
}
