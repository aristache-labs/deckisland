using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DeckIsland.Core;

namespace DeckIsland;

// The faces Settings → Dock → Widgets draws on each version's card (Step 33), as Crest's Widgets page draws its samples: the bar's own
// face functions, fed fixed sample readings instead of the live ones, so the card shows what the version looks like on any PC. A sample
// bar starts no reading and joins no event; the clock-like faces use the time now.
internal sealed partial class DockReplacementBar
{
    private readonly bool _sample;
    private readonly string? _sampleVariant;

    private DockReplacementBar(string? variant)
    {
        _sample = true;
        _sampleVariant = variant;
        _settings = new DockReplacementSettings();
        _desktop = new Grid();
        _scene = null!;
        _ink = Brushes.White;
        _tint = Colors.Black;
        _icon = 24;
        _widgetFactor = 1;
        _primary = true;
        Height = 44;
        _cpuTemps = [.. Enumerable.Range(0, 40).Select(i => (double?)(52 + 5 * Math.Sin(i / 4.0)))];
        _gpuTemps = [.. Enumerable.Range(0, 40).Select(i => (double?)(45 + 3 * Math.Cos(i / 5.0)))];
        _downloadSpeed = 8.4e6;
    }

    /// <summary>A widget's face in `variant` with sample readings, white on the card's dark surface; null where it has none to draw.</summary>
    internal static FrameworkElement? SampleFace(string id, string? variant, bool date = true)
    {
        try { return Sampled(id, variant, date); }
        // A card that cannot draw its sample keeps the widget's icon rather than breaking the page.
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or IndexOutOfRangeException or NullReferenceException or FormatException)
        {
            System.Diagnostics.Debug.WriteLine($"Dock sample {id}/{variant}: {ex.Message}");
            return null;
        }
    }

    private static FrameworkElement? Sampled(string id, string? variant, bool date = true)
    {
        var bar = new DockReplacementBar(variant);
        FrameworkElement? body = id switch
        {
            _ when IsHardware(id) => bar.HardwareFace(id).Body,
            _ when IsMedia(id) => bar.MediaFace(id).Body,
            "clock" => bar.SampleClock(variant, date),
            "progress" => bar.ProgressFace().Item1,
            "date" => variant == "week" ? bar.WeekFace() : variant == "sheet" ? bar.SheetFace() : bar.FullDateFace(),
            "world" => bar.WorldFace().Item1,
            "weather" => bar.WeatherFace(variant ?? "temp").Item1,
            "calendar" => bar.NextEventFace().Item1,
            "todo" => bar.TodoFace().Item1,
            "note" => bar.NoteFace().Item1,
            "keepawake" => bar.AwakeFace().Item1,
            "downloads" => bar.DownloadsFace().Item1,
            "unread" => bar.UnreadFace().Item1,
            "screentime" => bar.ScreenFace().Item1,
            "timeline" => bar.TimelineFace().Item1,
            "wallpaper" => bar.WallpaperFace().Item1,
            "timer" => bar.SampleTimer(variant == "ring"),
            "stopwatch" => bar.SampleStopwatch(),
            "sys:searchbox" => bar.SearchBox(),
            _ => null,
        };
        if (body is not null) { body.HorizontalAlignment = HorizontalAlignment.Center; body.VerticalAlignment = VerticalAlignment.Center; }
        return body;
    }

    // The Timers module's look on the bar, as Crest's samples draw it: the timer's orange, 18:44 left of 25 minutes.
    private static readonly Brush TimerTint = Frozen(Color.FromRgb(0xFF, 0x9F, 0x0A));

    private FrameworkElement SampleTimer(bool ring)
    {
        if (ring)
        {
            var dial = new Grid { Width = 16, Height = 16 };
            dial.Children.Add(new System.Windows.Shapes.Ellipse { Stroke = _ink, StrokeThickness = 2.6, Opacity = 0.25 });
            var arc = Arc(16, 2.6, 18.73 / 25, TimerTint);
            // Emptying counter-clockwise from the top, as Crest's ring.
            arc.RenderTransformOrigin = new Point(0.5, 0.5);
            arc.RenderTransform = new ScaleTransform(-1, 1);
            dial.Children.Add(arc);
            return dial;
        }
        var row = Row(4);
        row.Children.Add(MediaGlyph("\uE916", 15).Also(g => g.Foreground = TimerTint));
        row.Children.Add(Small("18:44", 12.5, TimerTint, FontWeights.SemiBold));
        return row;
    }

    // The stopwatch running at 12:34 with two laps: its icon in the timer's colour, the time, then a flag and the laps, dimmed.
    private FrameworkElement SampleStopwatch()
    {
        var row = Row(4);
        row.Children.Add(MediaGlyph("\uE916", 15).Also(g => g.Foreground = TimerTint));
        row.Children.Add(Small("12:34", 12.5, _ink, FontWeights.SemiBold));
        var laps = Row(2);
        laps.Margin = new Thickness(2, 0, 0, 0);
        laps.Opacity = 0.5;
        laps.Children.Add(MediaGlyph("\uE7C1", 10));
        laps.Children.Add(Small("2", 10.5, _ink, FontWeights.Medium));
        row.Children.Add(laps);
        return row;
    }

    private FrameworkElement SampleClock(string? variant, bool date = true)
    {
        var now = DateTime.Now;
        switch (variant)
        {
            case "analog": return Dial(now, DockReplacementTime.Analog * K);
            case "zones": return ZonesFace().Item1!;
            case "flip": return FlipFace();
            case "segment": return SegmentFace();
            case "weather": return ClockWeatherFace();
        }
        var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        column.Children.Add(Line(DockReplacementClock.TimeText(now, false, CultureInfo.CurrentCulture), 12));
        if (date) column.Children.Add(Line(DockReplacementClock.DateText(now, CultureInfo.CurrentCulture), 12));
        return column;
    }

    // ---- Sample readings ----

    private static readonly MonitorSnapshot SampleMonitor = MakeMonitor();

    private static MonitorSnapshot MakeMonitor()
    {
        IReadOnlyList<double> Wave(double mid, double swing, double step) => [.. Enumerable.Range(0, 40).Select(i => Math.Max(0, mid + swing * Math.Sin(i * step)))];
        var cores = Enumerable.Range(0, 8).Select(i => new CoreSample(i, 0, default, i, 0.32, Reading<double>.Of(3200), 4800)).ToList();
        const ulong gb = 1UL << 30;
        var storage = new StorageDrive(0, "NVMe", [new StorageVolume("C:\\", "Windows", 512 * gb, 214 * gb), new StorageVolume("D:\\", "Data", 2048 * gb, 140 * gb), new StorageVolume("E:\\", "Games", 128 * gb, 31 * gb)]);
        var apps = new ProcessList(
            [new ProcessSample(1, "Code", 96, 1_600_000_000), new ProcessSample(2, "Chrome", 48, 2_100_000_000), new ProcessSample(3, "Spotify", 16, 420_000_000)],
            [new ProcessSample(2, "Chrome", 48, 2_100_000_000), new ProcessSample(1, "Code", 96, 1_600_000_000), new ProcessSample(4, "Teams", 8, 900_000_000)]);
        return new MonitorSnapshot(DateTimeOffset.Now, 8,
            Reading<CpuSample>.Of(new CpuSample(cores, Reading<double>.Of(3200)) { Temperature = 54 }),
            Reading<MemorySample>.Of(new MemorySample(16 * gb, (ulong)(9.6 * gb), 20 * gb, 32 * gb)),
            Reading<NetworkSample>.Of(new NetworkSample(2.4e6, 3.1e5)),
            Reading<GpuSample>.Of(new GpuSample(0.18, Reading<ulong>.Of(2 * gb)) { Temperature = 47 }),
            Reading<ProcessList>.Of(apps))
        {
            CpuHistory = Wave(0.32, 0.12, 0.5), DownHistory = Wave(2e6, 1.2e6, 0.7), UpHistory = Wave(3e5, 2e5, 0.9),
            Storage = [storage],
            Battery = Reading<BatterySample>.Of(new BatterySample(76, BatteryState.Discharging, 1)),
        };
    }

    private static readonly IReadOnlyList<DeviceBattery> SampleDevices =
    [
        new("mouse", "MX Master 3S", DeviceKind.Mouse, DeviceSource.Logitech, 64),
        new("phones", "WH-1000XM5", DeviceKind.Headphones, DeviceSource.Sony, 18),
        new("keys", "Keyboard", DeviceKind.Keyboard, DeviceSource.Bluetooth, 82),
    ];

    private static readonly MediaTrack SampleTrack = new()
    {
        Title = "Midnight City", Artist = "M83", State = DeckIsland.Core.MediaState.Playing,
        End = TimeSpan.FromSeconds(243), ReportedPosition = TimeSpan.FromSeconds(97), PositionAt = DateTimeOffset.UtcNow,
    };

    private static WeatherReading MakeWeather()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var days = Enumerable.Range(0, 5).Select(i => new WeatherDay(today.AddDays(i), new[] { 2, 1, 61, 3, 0 }[i], 21 + i % 3, 13 + i % 2, 20,
            Sunrise: today.AddDays(i).ToDateTime(new TimeOnly(6, 42)), Sunset: today.AddDays(i).ToDateTime(new TimeOnly(19, 18)))).ToList();
        var hour = DateTime.Today.AddHours(DateTime.Now.Hour);
        return new WeatherReading(new WeatherPoint("Sample", 45.75, 21.23), 18, 2, true, days)
        {
            Hours = [.. Enumerable.Range(0, 6).Select(i => new WeatherHour(hour.AddHours(i), 18 + i % 3, new[] { 2, 1, 1, 3, 2, 2 }[i], true, 10))],
            WindSpeed = 12, WindDirection = 240, FeelsLike = 17, Humidity = 58,
        };
    }

    private static readonly WeatherReading SampleWeather = MakeWeather();
    private WeatherReading? WeatherReadingNow => _sample ? SampleWeather : Host.CurrentWeather;

    private IReadOnlyList<CalendarEvent> EventsNow => _sample
        ? [new("sample", Guid.Empty, Loc.T("设计评审", "Design review"), DateTime.Now.AddMinutes(25), DateTime.Now.AddMinutes(85), false, "", null)]
        : Host.CalendarEvents;

    private static IReadOnlyList<(string City, TimeZoneInfo Zone)> SampleCities =>
        [.. new[] { ("Tokyo", "Tokyo Standard Time"), ("London", "GMT Standard Time"), ("New York", "Eastern Standard Time") }
            .Select(c => (c.Item1, Zone: TimeZoneInfo.TryFindSystemTimeZoneById(c.Item2, out var z) ? z : null)).Where(c => c.Zone is not null).Select(c => (c.Item1, c.Zone!))];
}
