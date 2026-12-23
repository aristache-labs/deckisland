using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using DeckIsland.Core;
using DeckIsland.Native;
using Microsoft.Win32;
using A = DeckIsland.Core.DockReplacementActivity;

namespace DeckIsland;

// The activity widgets (Step 29), after Crest's DownloadsPart, UnreadFaces, ScreenTimePart, DayStrip and WallpaperFace: Downloads (the
// files still coming, their size and speed), Unread (the picked apps' unviewed notices, as one badge or each app), Screen Time (today's
// total, with the first apps or the hours), Day timeline (the whole day or what is coming) and Wallpaper (the picture, or with keys).
// The notices and Screen Time are DeckIsland's own; the downloads and the wallpaper are read here (DesktopActivity).
internal sealed partial class DockReplacementBar
{
    private static readonly Brush Purple = Frozen(Color.FromRgb(0xBF, 0x5A, 0xF2));
    private static bool IsActivity(string id) => id is "downloads" or "unread" or "screentime" or "timeline" or "wallpaper";
    private long _downloadedBefore;
    private DateTime _downloadedAt;
    private double _downloadSpeed;

    private FrameworkElement ActivityWidget(string id) => id switch
    {
        "downloads" => TimeItem(id, DownloadsFace, seconds: true),
        "unread" => TimeItem(id, UnreadFace, present: on => { if (on) Host.Notices.Hub.Changed += Redraw; else Host.Notices.Hub.Changed -= Redraw; }),
        "screentime" or "timeline" => TimeItem(id, id == "timeline" ? TimelineFace : ScreenFace, present: on =>
        {
            if (on) _hardwareShown.Add(id); else _hardwareShown.Remove(id);
            Host.PresentBarWidgets(this, _hardwareShown.Count > 0 ? _hardwareShown : null);
        }),
        _ => TimeItem(id, WallpaperFace, present: on =>
        {
            if (on) SystemEvents.UserPreferenceChanged += WallpaperChanged; else SystemEvents.UserPreferenceChanged -= WallpaperChanged;
        }),
    };

    private void WallpaperChanged(object? sender, UserPreferenceChangedEventArgs e) { if (e.Category == UserPreferenceCategory.Desktop) Redraw(); }

    // ---- Downloads ----

    private (FrameworkElement?, string?) DownloadsFace()
    {
        var list = Invented ? [("", "video.mp4", 412_000_000L)] : DesktopActivity.Downloading();
        long bytes = list.Sum(d => d.Bytes);
        var now = DateTime.Now;
        if (list.Count == 0) { _downloadedBefore = 0; _downloadSpeed = 0; return (null, null); }
        // The speed over the last second, smoothed, from the files' growth; a file that finished drops out without a negative rate.
        if (_downloadedBefore > 0 && bytes >= _downloadedBefore && (now - _downloadedAt).TotalSeconds > 0.2)
            _downloadSpeed = 0.6 * _downloadSpeed + 0.4 * ((bytes - _downloadedBefore) / (now - _downloadedAt).TotalSeconds);
        _downloadedBefore = bytes; _downloadedAt = now;
        string caption = A.DownloadsCaption(list.Count, bytes, _downloadSpeed, CultureInfo.CurrentCulture);
        var row = Row(6 * K);
        row.Children.Add(MediaGlyph("", 14 * K));
        row.Children.Add(Line(caption, 12));
        return (row, string.Join(", ", list.Select(d => d.Name)) + " · " + caption);
    }

    // ---- Unread ----

    private List<(string Id, string Name, int Count)> UnreadApps()
    {
        if (Invented) return [("5319275A.WhatsAppDesktop_cv1g1gvanyjgm!App", "WhatsApp", 3), ("MSTeams_8wekyb3d8bbwe!MSTeams", "Teams", 1)];
        var unviewed = Host.Notices.Hub.Notices.Where(n => !n.Viewed).ToList();
        return [.. _settings.UnreadApps.Select(id =>
        {
            var mine = unviewed.Where(n => string.Equals(n.AppId, id, StringComparison.OrdinalIgnoreCase)).ToList();
            string name = mine.FirstOrDefault()?.AppName ?? Host.Notices.Hub.Notices.FirstOrDefault(n => string.Equals(n.AppId, id, StringComparison.OrdinalIgnoreCase))?.AppName
                ?? (id.Contains("whatsapp", StringComparison.OrdinalIgnoreCase) ? "WhatsApp" : id);
            return (id, name, mine.Count);
        })];
    }

    private (FrameworkElement?, string?) UnreadFace()
    {
        if (UnreadIsWhatsApp) return WhatsAppFace();
        var apps = UnreadApps();
        if (apps.Count == 0) return (null, null);
        string spoken = string.Join(", ", apps.Select(a => $"{a.Name} {a.Count}"));
        if (Variant("unread") == "each")
        {
            var row = Row(A.UnreadGap * K);
            foreach (var a in apps) row.Children.Add(Badge(a.Id, a.Count));
            return (row, spoken);
        }
        var lead = apps[A.UnreadLead([.. apps.Select(a => a.Count)])];
        return (Badge(lead.Id, apps.Sum(a => a.Count)), spoken);
    }

    // An app's icon in its cell with the count in a pill over the icon's top end, none at zero.
    private FrameworkElement Badge(string appId, int count)
    {
        var cell = new Grid { Width = A.UnreadSlot * K, Height = Height };
        cell.Children.Add(DockAppWindows.AppIdIcon(appId, 64) is { } icon
            ? new Image { Source = icon, Width = 16 * K, Height = 16 * K, VerticalAlignment = VerticalAlignment.Center }
            : MediaGlyph("", 15 * K, 0.6));
        if (A.CountBadge(count) is { } text)
            cell.Children.Add(new Border
            {
                MinWidth = 16 * K, Height = 16 * K, CornerRadius = new CornerRadius(8 * K), Background = _ink, Padding = new Thickness(3 * K, 0, 3 * K, 0),
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, Math.Max(0, Height / 2 - 14 * K), 0, 0),
                Child = new TextBlock { Text = text, FontSize = 11 * K, FontWeight = FontWeights.SemiBold, Foreground = _highContrast ? SystemColors.WindowBrush : Frozen(_tint), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            });
        return cell;
    }

    /// <summary>Opens the app under the pointer (Each app), else the one with the most waiting.</summary>
    public void UnreadClick()
    {
        var apps = UnreadApps();
        if (apps.Count == 0) return;
        double? x = _hostOf.TryGetValue("unread", out var host) && host.IsMouseOver ? Mouse.GetPosition(host).X / K : null;
        int slot = Variant("unread") == "each" && A.UnreadSlotAt(x, apps.Count) is { } s ? s : A.UnreadLead([.. apps.Select(a => a.Count)]);
        try { Process.Start(new ProcessStartInfo("explorer.exe", $"shell:AppsFolder\\{apps[slot].Id}") { UseShellExecute = true }); }
        catch (System.ComponentModel.Win32Exception) { }
    }

    /// <summary>Unread's menu rows: each picked app, then Windows' notification centre.</summary>
    public (string Header, Action? Click)[] UnreadRows() => UnreadIsWhatsApp
        ? [(Loc.T("打开 WhatsApp", "Open WhatsApp"), OpenWhatsApp), (Loc.T("打开通知中心", "Open Notification Centre"), () => WindowsButtons.NotificationCentre())]
        : [.. UnreadApps().Select(a => (Loc.T($"打开 {a.Name}", $"Open {a.Name}"), (Action?)(() =>
            { try { Process.Start(new ProcessStartInfo("explorer.exe", $"shell:AppsFolder\\{a.Id}") { UseShellExecute = true }); } catch (System.ComponentModel.Win32Exception) { } }))),
         (Loc.T("打开通知中心", "Open Notification Centre"), () => WindowsButtons.NotificationCentre())];

    // ---- Screen Time ----

    private (IReadOnlyList<KeyValuePair<string, int>> Apps, IReadOnlyList<int> Hours) Today()
    {
        if (_sample) return ([new("Code", 9000), new("Chrome", 5400), new("Teams", 2700)], [.. Enumerable.Range(0, 24).Select(h => h is >= 8 and <= 18 ? 1200 + h * 97 % 1500 : 0)]);
        var s = Host.Settings;
        return ScreenTime.Day(DateOnly.FromDateTime(DateTime.Now), s.ScreenTimeDate, s.ScreenTimeApps, s.ScreenTimeHours, s.ScreenTimeHistory, DateTime.Now);
    }

    private (FrameworkElement?, string?) ScreenFace()
    {
        if (Variant("screentime") == "card") return ScreenCard();
        var (apps, hours) = Today();
        int total = ScreenTime.Total(apps);
        // The island's own figure and hourglass, a size up from the first cut: the widget read small beside Crest's.
        string text = ScreenTime.Duration(total);
        var row = Row(5 * K);
        var glass = MonitorIcons.Icon("hourglass", Math.Round(18 * K), _highContrast ? _ink : Purple); glass.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(glass);
        row.Children.Add(Line(text, 14));
        string v = Variant("screentime");
        if (v == "apps")
        {
            var slots = Row(4 * K); slots.Margin = new Thickness(4 * K, 0, 0, 0);
            for (int i = 0; i < 3; i++)
            {
                var slot = new Grid { Width = 20 * K, Height = 20 * K };
                if (i < apps.Count && Application.Current is App app && App.ScreenTimeIcon(app.Settings, apps[i].Key) is { } icon)
                {
                    // The icon is 64 px: a high-quality downscale to the slot, on whole pixels, not the default blurry one.
                    var image = new Image { Source = icon, SnapsToDevicePixels = true, UseLayoutRounding = true };
                    RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.Fant);
                    slot.Children.Add(image);
                }
                slots.Children.Add(slot);
            }
            row.Children.Add(slots);
        }
        else if (v == "hourly") { var bars = HourBars(hours, DateTime.Now.Hour); bars.Margin = new Thickness(6 * K, 0, 0, 0); row.Children.Add(bars); }
        string said = Loc.T($"今天的屏幕使用时间：{text}", $"Screen Time today: {text}");
        if (v == "apps") said += ", " + string.Join(", ", apps.Take(3).Select(a => $"{a.Key} {A.ShortDuration(TimeSpan.FromSeconds(a.Value))}"));
        return (row, said);
    }

    // 24 bars 2 wide at a step of 3, an hour without time a faint dash, the hour now full and the others lighter.
    private FrameworkElement HourBars(IReadOnlyList<int> hours, int now)
    {
        var canvas = new Canvas { Width = A.HoursWidth, Height = 16, LayoutTransform = new ScaleTransform(K * 1.3, K * 1.3), VerticalAlignment = VerticalAlignment.Center, SnapsToDevicePixels = true };
        // Hard edges on whole pixels: antialiased 2-wide bars at a scaled, fractional position blurred into uneven lines.
        RenderOptions.SetEdgeMode(canvas, EdgeMode.Aliased);
        for (int i = 0; i < 24 && i < hours.Count; i++)
        {
            double h = A.BarHeight(hours[i]);
            canvas.Children.Add(h == 0
                ? Placed(new Rectangle { Width = 2, Height = 1, Fill = _ink, Opacity = 0.18 }, i * 3, 14)
                : Placed(new Rectangle { Width = 2, Height = h, Fill = _ink, Opacity = i == now ? 1 : 0.55 }, i * 3, 15 - h));
        }
        return canvas;
    }

    // ---- Day timeline ----

    private (FrameworkElement?, string?) TimelineFace()
    {
        var now = DateTime.Now;
        string v = Variant("timeline");
        if (v == "card") return DayCard();
        var (from, to) = A.StripWindow(v, now);
        double w = A.TimelineWidth, h = 16;
        var canvas = new Canvas { Width = w, Height = h, LayoutTransform = new ScaleTransform(K, K), VerticalAlignment = VerticalAlignment.Center, ClipToBounds = true };
        canvas.Children.Add(Placed(new Rectangle { Width = w, Height = h, RadiusX = 4, RadiusY = 4, Fill = _ink, Opacity = 0.08 }, 0, 0));
        // Daylight at the Weather's place, for each day the window touches.
        if (WeatherReadingNow?.Place is { } place)
            for (var day = from.Date; day < to; day = day.AddDays(1))
                if (SunMoon.Sun(DateOnly.FromDateTime(day), place.Latitude, place.Longitude) is { } sun)
                    foreach (var (x, bw) in A.Blocks([(sun.Rise.ToLocalTime(), sun.Set.ToLocalTime())], from, to, w))
                        canvas.Children.Add(Placed(new Rectangle { Width = bw, Height = h, Fill = Frozen(Color.FromRgb(0xFF, 0xD6, 0x0A)), Opacity = 0.14 }, x, 0));
        // Screen Time per hour of today, from the foot.
        var (_, hours) = Today();
        for (int i = 0; i < 24 && i < hours.Count; i++)
        {
            var start = now.Date.AddHours(i);
            if (hours[i] <= 0 || start >= to || start.AddHours(1) <= from) continue;
            double x0 = Math.Max(0, A.XOf(start, from, to, w)), x1 = Math.Min(w, A.XOf(start.AddHours(1), from, to, w));
            double bh = A.BarHeight(hours[i], 7);
            canvas.Children.Add(Placed(new Rectangle { Width = Math.Max(1, x1 - x0 - 1), Height = bh, Fill = _highContrast ? _ink : Purple, Opacity = 0.55 }, x0, h - bh));
        }
        // The calendar's timed events in their colours, across the top.
        var sources = (Application.Current as App)?.Settings.CalendarSources.ToDictionary(s => s.Id);
        var events = EventsNow.Where(e => !e.AllDay && e.Start < to && e.End > from).ToList();
        foreach (var e in events)
            foreach (var (x, bw) in A.Blocks([(e.Start, e.End)], from, to, w))
                canvas.Children.Add(Placed(new Rectangle { Width = bw, Height = 4, RadiusX = 1, RadiusY = 1, Fill = Hex(sources?.TryGetValue(e.Source, out var src) == true ? src.Color : CalendarFeed.Palette[0]) }, x, 2));
        // The line at the time now.
        double at = A.XOf(now, from, to, w);
        canvas.Children.Add(Placed(new Rectangle { Width = 1.5, Height = h, Fill = Red }, Math.Clamp(at - 0.75, 0, w - 1.5), 0));
        string said = events.Count == 0 ? Loc.T("今天没有日程", "Nothing on today") : string.Join(", ", events.Select(e => $"{Short(e.Start)} {e.Title}"));
        return (canvas, said);
    }

    // ---- Wallpaper ----

    private (FrameworkElement?, string?) WallpaperFace()
    {
        if (DesktopActivity.WallpaperPath() is not { } path) return (null, null);
        BitmapImage picture;
        try
        {
            picture = new BitmapImage();
            picture.BeginInit();
            picture.UriSource = new Uri(path);
            picture.DecodePixelWidth = (int)(A.WallThumb * 2);
            picture.CacheOption = BitmapCacheOption.OnLoad;
            picture.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            picture.EndInit();
            picture.Freeze();
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException or ArgumentException) { return (null, null); }
        var thumb = new Border
        {
            Width = A.WallThumb * K, Height = 24 * K, CornerRadius = new CornerRadius(5 * K), ClipToBounds = true,
            BorderBrush = MediaFill(0.12), BorderThickness = new Thickness(1),
            Background = new ImageBrush(picture) { Stretch = Stretch.UniformToFill },
        };
        if (Variant("wallpaper") != "keys") return (thumb, Loc.T("桌面背景", "Desktop background"));
        var row = Row(0);
        foreach (var part in new FrameworkElement[] { MediaGlyph("", 11 * K, 0.6), thumb, MediaGlyph("", 11 * K, 0.6) })
        {
            if (part is TextBlock t) t.Width = A.WallKey * K;
            row.Children.Add(part);
        }
        return (row, Loc.T("桌面背景", "Desktop background"));
    }

    /// <summary>The key under the pointer steps the slideshow; the picture, or a desktop without one, opens Windows' Background settings.</summary>
    public void WallpaperClick()
    {
        double? x = _hostOf.TryGetValue("wallpaper", out var host) && host.IsMouseOver ? Mouse.GetPosition(host).X / K : null;
        if (A.WallpaperKey(Variant("wallpaper") == "keys", x) is -1 or 1 && DesktopActivity.StepWallpaper(A.WallpaperKey(true, x)!.Value)) return;
        if (_hostOf.TryGetValue("wallpaper", out var face)) ToggleWallpapers(face);
        else WindowsButtons.Open("ms-settings:personalization-background");
    }

    /// <summary>Wallpaper's menu rows: Next and Previous wallpaper.</summary>
    public (string Header, Action? Click)[] WallpaperRows() =>
    [
        (Loc.T("下一张壁纸", "Next wallpaper"), async () => { if (!await DockWallpapers.StepAsync(1) && !DesktopActivity.StepWallpaper(1)) WindowsButtons.Open("ms-settings:personalization-background"); }),
        (Loc.T("上一张壁纸", "Previous wallpaper"), async () => { if (!await DockWallpapers.StepAsync(-1) && !DesktopActivity.StepWallpaper(-1)) WindowsButtons.Open("ms-settings:personalization-background"); }),
    ];

    /// <summary>The Downloads folder.</summary>
    public static void OpenDownloads() { if (DesktopActivity.DownloadsFolder() is { } folder) WindowsButtons.Open(folder); }
}
