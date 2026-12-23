using System.Globalization;
using DeckIsland.Core;
using A = DeckIsland.Core.DockReplacementActivity;

internal static class DockReplacementActivityTests
{
    public static void Run(Action<string, bool> check)
    {
        var c = CultureInfo.InvariantCulture;
        check("Dock activity: downloads caption", A.DownloadsCaption(1, 120L << 20, 800 * 1024, c) == "120 MB · 800 KB/s"
            && A.DownloadsCaption(3, (long)(1.5 * (1L << 30)), 4.5 * (1 << 20), c) == "3 · 1.5 GB · 4.5 MB/s");
        check("Dock activity: badges", A.CountBadge(0) is null && A.CountBadge(7) == "7" && A.CountBadge(120) == "99+");
        check("Dock activity: WhatsApp's notices", A.IsWhatsApp("5319275a.whatsappdesktop_cv1g1gvanyjgm!app", "") && A.IsWhatsApp("Chrome._crx_abc", "WhatsApp")
            && !A.IsWhatsApp("MSTeams_8wekyb3d8bbwe!MSTeams", "Teams"));
        check("Dock activity: the app in front", A.UnreadLead([2, 5, 5]) == 1 && A.UnreadLead([]) == -1);
        check("Dock activity: unread slot", A.UnreadSlotAt(10, 3) == 0 && A.UnreadSlotAt(40, 3) == 1 && A.UnreadSlotAt(500, 3) == 2
            && A.UnreadSlotAt(10, 1) is null && A.UnreadSlotAt(null, 3) is null);
        check("Dock activity: durations", A.ShortDuration(TimeSpan.FromMinutes(125)) == "2 h 5 min" && A.ShortDuration(TimeSpan.FromMinutes(45)) == "45 min"
            && A.ShortDuration(TimeSpan.FromHours(1)) == "1 h");
        check("Dock activity: hour bars", A.BarHeight(0) == 0 && A.BarHeight(10) == 1.5 && A.BarHeight(1800) == 7 && A.BarHeight(9000) == 14);
        var now = new DateTime(2026, 12, 17, 14, 30, 20);
        check("Dock activity: strip windows", A.StripWindow("day", now) == (now.Date, now.Date.AddDays(1))
            && A.StripWindow("ahead", now) == (new DateTime(2026, 12, 17, 12, 30, 0), new DateTime(2026, 12, 17, 20, 30, 0)));
        var day = now.Date;
        var blocks = A.Blocks([(day.AddHours(6), day.AddHours(12)), (day.AddHours(-3), day.AddHours(1)), (day.AddDays(2), day.AddDays(3)), (day.AddHours(23.99), day.AddDays(1))], day, day.AddDays(1), 144);
        check("Dock activity: timeline blocks", blocks.Count == 3 && blocks[0] == (36, 36) && blocks[1] == (0, 6) && blocks[2] == (142, 2));
        check("Dock activity: day card start", A.CardStart([]) == 7 && A.CardStart([9, 14]) == 7 && A.CardStart([5, 9]) == 5);
        var stack = A.Stack([1800, 0, 900], 12);
        check("Dock activity: day card stack", stack.Count == 2 && stack[0] == (0, 0, 6) && stack[1] == (2, 6, 3) && A.Stack([0, 0], 12).Count == 0
            && Math.Abs(A.Stack([3600, 3600], 12).Sum(p => p.H) - 12) < 0.001);
        var folder = Directory.CreateTempSubdirectory();
        try
        {
            var store = new DockReplacementSettingsStore(folder.FullName);
            store.Save(new() { Zones = new(["rings", "daycard", "screencard"], ["start", "apps", "screentime"], []), WidgetVariants = new() { ["timeline"] = "fullday" } });
            var loaded = store.Load();
            check("Dock activity: a separate card becomes its widget's Card style", loaded.Zones.Left.SequenceEqual(["rings", "timeline"])
                && loaded.Zones.Center.Contains("screentime") && loaded.WidgetVariants["timeline"] == "card" && loaded.WidgetVariants["screentime"] == "card"
                && DockReplacementWidgetGallery.Choices("screentime", false).Count == 4 && DockReplacementWidgetGallery.Choices("timeline", false).Count == 3);
        }
        finally { folder.Delete(true); }
        check("Dock activity: wallpaper keys", A.WallpaperKey(true, 5) == -1 && A.WallpaperKey(true, 40) == 0 && A.WallpaperKey(true, 70) == 1
            && A.WallpaperKey(false, 5) is null && A.WallpaperKey(true, null) is null);
    }
}
