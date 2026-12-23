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
    internal static FrameworkElement? SampleFace(string id, string? variant, bool date = true, DockReplacementSettings? quotaSettings = null)
    {
        try { return Sampled(id, variant, date, quotaSettings); }
        // A card that cannot draw its sample keeps the widget's icon rather than breaking the page.
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or IndexOutOfRangeException or NullReferenceException or FormatException)
        {
            System.Diagnostics.Debug.WriteLine($"Dock sample {id}/{variant}: {ex.Message}");
            return null;
        }
    }

    private static FrameworkElement? Sampled(string id, string? variant, bool date = true, DockReplacementSettings? quotaSettings = null)
    {
        var bar = new DockReplacementBar(variant);
        bar._settings.ClockSeconds = quotaSettings?.ClockSeconds ?? false;
        bar._settings.ClockCity = quotaSettings?.ClockCity ?? "";
        FrameworkElement? body = id switch
        {
            _ when IsHardware(id) => bar.HardwareFace(id).Body,
            "rings" => bar.SampleAgentQuota(quotaSettings ?? bar._settings),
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

    private FrameworkElement SampleClock(string? variant, bool date = true, DockReplacementSettings? quotaSettings = null)
    {
        var now = DateTime.Now;
        switch (variant)
        {
            case "analog": return Dial(now, DockReplacementTime.Analog * K);
            case "zones": return ZonesFace().Item1!;
            case "flip": return FlipFace();
            case "segment": return SegmentFace();
            case "weather": return ClockWeatherFace();
            case "cardclock": return CardClockFace();
            case "cardtoday": return CardTodayFace();
            case "cardflip": return CardFlipFace();
        }
        var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        column.Children.Add(Line(DockReplacementClock.TimeText(now, _settings.ClockSeconds, ClockCulture), 12));
        if (date) column.Children.Add(Line(DockReplacementClock.DateText(now, CultureInfo.CurrentCulture), 12));
        return column;
    }

    // ---- Sample readings ----

    // Shared with showcase mode (Core.Showcase), which shows the same readings on the live bar.
    private static readonly MonitorSnapshot SampleMonitor = Showcase.SampleMonitor();
    private static readonly IReadOnlyList<DeviceBattery> SampleDevices = Showcase.Devices;

    // Showcase mode draws the live bar's faces from the same samples where a reading would be private.
    private bool Invented => _sample || Showcase.On;

    private static readonly MediaTrack SampleTrack = new()
    {
        Title = "Midnight City", Artist = "M83", State = DeckIsland.Core.MediaState.Playing,
        End = TimeSpan.FromSeconds(243), ReportedPosition = TimeSpan.FromSeconds(97), PositionAt = DateTimeOffset.UtcNow,
    };

    private static readonly WeatherReading SampleWeather = Showcase.Weather(new WeatherPoint("Sample", 45.75, 21.23));
    private WeatherReading? WeatherReadingNow => _sample ? SampleWeather : Host.CurrentWeather;

    private IReadOnlyList<CalendarEvent> EventsNow => _sample
        ? [new("sample", Guid.Empty, Loc.T("设计评审", "Design review"), DateTime.Now.AddMinutes(25), DateTime.Now.AddMinutes(85), false, "", null)]
        : Host.CalendarEvents;

    private static IReadOnlyList<(string City, TimeZoneInfo Zone)> SampleCities =>
        [.. new[] { ("Tokyo", "Tokyo Standard Time"), ("London", "GMT Standard Time"), ("New York", "Eastern Standard Time") }
            .Select(c => (c.Item1, Zone: TimeZoneInfo.TryFindSystemTimeZoneById(c.Item2, out var z) ? z : null)).Where(c => c.Zone is not null).Select(c => (c.Item1, c.Zone!))];
}
