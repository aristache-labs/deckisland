namespace DeckIsland.Core;

public enum DockZone { Left, Center, Right }

// What the replacement Dock's zones may hold and the edits Settings → Dock → Items makes, after Crest's model.ts and widgets.ts
// (moveItem, moveBefore, stepItem, addWidget, removeWidget). Every edit returns new zones; an edit that changes nothing returns the same.
public static class DockReplacementItems
{
    public const string ToolPrefix = "tool:", WindowsPrefix = "sys:";

    // Crest's PART_IDS, in its order (the Add widget menu's order), without Discord, LeetCode, Script parts, Crypto, Revenue and
    // Cloudflare and Equalizer, left out at the user's request.
    public static readonly IReadOnlyList<string> Widgets =
    [
        "timer", "rings", "title", "readings", "clock", "github", "calendar", "downloads",
        "weather", "disk", "processes", "battery", "mic", "stopwatch", "todo", "note", "progress", "date", "world", "currency",
        "temps", "cpuram", "bluetooth", "keepawake", "unread", "screentime", "timeline", "wallpaper",
    ];

    // Crest's TOOL_BUTTONS, in its order, kept to those with an island page (DockReplacementTools.Page). Left out, with nothing to open:
    // notes, shelf (the clipboard page is it), ask, trading, water, launcher, recorder, camera, habits, clocks, teleprompter, agents,
    // calc, wallpapers, translate, files and find.
    public static readonly IReadOnlyList<string> Tools =
    [
        "overview", "media", "todos", "clipboard", "convert", "usage", "system", "vault", "scratchpad", "terminal", "notices", "capture", "colour",
    ];

    // Crest's SYS_IDS, the Windows buttons.
    public static readonly IReadOnlyList<string> WindowsButtons =
    [
        "search", "taskview", "widgets", "desktop", "input", "privacy", "recycle", "theme", "keyboard", "notifications", "dnd", "recent",
        "searchbox", "deskicons", "eject", "hotspot", "power",
    ];

    // Start and the apps are on every bar; the tray, Status and the DeckIsland menu come back through Add widget.
    public static readonly IReadOnlyList<string> Required = ["start", "apps"];
    public static readonly IReadOnlyList<string> Extras = ["tray", "status", "deckisland"];
    private const string Menu = "deckisland";

    public static bool IsRemovable(string id) => !Required.Contains(id);
    public static bool IsWidget(string id) => Widgets.Contains(id);

    // The Windows buttons Windows keeps on the main taskbar only; every other one is on every bar (Crest's PRIMARY_SYS).
    public static readonly IReadOnlyList<string> PrimaryOnlyWindowsButtons = ["widgets", "input", "privacy", "recycle", "eject", "hotspot"];

    /// <summary>Whether a bar draws the item: the main bar draws everything; the others draw widgets and tool buttons
    /// only with "Widgets on every taskbar" (the clock also with "Clock on every taskbar"), and never the main-only Windows buttons.</summary>
    public static bool ShowsOn(string id, bool primary, bool clockOnAllBars, bool widgetsOnAllBars = false)
    {
        if (primary) return true;
        if (id == "clock") return clockOnAllBars || widgetsOnAllBars;
        if (!widgetsOnAllBars && (IsWidget(id) || id.StartsWith("tool:", StringComparison.Ordinal))) return false;
        return !(id.StartsWith("sys:", StringComparison.Ordinal) && PrimaryOnlyWindowsButtons.Contains(id[4..]));
    }

    public static List<string> Of(DockZones zones, DockZone zone) => zone switch
    {
        DockZone.Left => zones.Left,
        DockZone.Center => zones.Center,
        _ => zones.Right,
    };

    public static DockZone? ZoneOf(DockZones zones, string id) =>
        Enum.GetValues<DockZone>().Cast<DockZone?>().FirstOrDefault(z => Of(zones, z!.Value).Contains(id));

    public static bool OnBar(DockZones zones, string id) => ZoneOf(zones, id) is not null;

    // Add widget offers the widgets not on the bar, then the tray, Status and the DeckIsland menu when one of them is off.
    public static IReadOnlyList<string> AddableWidgets(DockZones zones) =>
        [.. Widgets.Concat(Extras).Where(id => !OnBar(zones, id))];

    // Add tool offers the tools off the bar whose page can open (`shown`, DockReplacementTools.Shown); every one without it.
    public static IReadOnlyList<string> AddableTools(DockZones zones, Func<string, bool>? shown = null) =>
        [.. Tools.Select(id => ToolPrefix + id).Where(id => !OnBar(zones, id) && (shown?.Invoke(id) ?? true))];

    public static IReadOnlyList<string> AddableWindowsButtons(DockZones zones) =>
        [.. WindowsButtons.Select(id => WindowsPrefix + id).Where(id => !OnBar(zones, id))];

    // Last in the zone, before the DeckIsland menu when the zone ends with it; Windows' Search right after Start, as Windows 11 has it.
    public static DockZones Add(DockZones zones, string id, DockZone to)
    {
        if (OnBar(zones, id)) return zones;
        var items = Of(zones, to);
        int start = id == WindowsPrefix + "search" ? items.IndexOf("start") : -1;
        int at = start >= 0 ? start + 1 : items.Count > 0 && items[^1] == Menu ? items.Count - 1 : items.Count;
        return With(zones, to, [.. items.Take(at), id, .. items.Skip(at)]);
    }

    public static DockZones Remove(DockZones zones, string id) =>
        !IsRemovable(id) || !OnBar(zones, id) ? zones
            : new([.. zones.Left.Where(x => x != id)], [.. zones.Center.Where(x => x != id)], [.. zones.Right.Where(x => x != id)]);

    // The row's zone menu: an item that comes back through Add goes where Add puts it; Start and the apps go to the zone's end.
    public static DockZones MoveTo(DockZones zones, string id, DockZone to)
    {
        if (ZoneOf(zones, id) is not { } from || from == to) return zones;
        if (!IsRemovable(id)) return MoveBefore(zones, id, to, null);
        var without = new DockZones([.. zones.Left.Where(x => x != id)], [.. zones.Center.Where(x => x != id)], [.. zones.Right.Where(x => x != id)]);
        return Add(without, id, to);
    }

    // `id` into `zone` before `before` (the end with null); the same zones when nothing changes. Drag and drop and the arrows use it.
    public static DockZones MoveBefore(DockZones zones, string id, DockZone zone, string? before)
    {
        if (before == id || !OnBar(zones, id)) return zones;
        var next = new DockZones([.. zones.Left.Where(x => x != id)], [.. zones.Center.Where(x => x != id)], [.. zones.Right.Where(x => x != id)]);
        var items = Of(next, zone);
        int at = before is null ? items.Count : items.IndexOf(before);
        if (at < 0) return zones;
        items.Insert(at, id);
        return Same(zones, next) ? zones : next;
    }

    // Up (-1) and Down (1) within the item's zone; the same zones at either end.
    public static DockZones Step(DockZones zones, string id, int by)
    {
        if (ZoneOf(zones, id) is not { } zone) return zones;
        var items = Of(zones, zone);
        int i = items.IndexOf(id);
        if (by < 0 ? i == 0 : i == items.Count - 1) return zones;
        return MoveBefore(zones, id, zone, by < 0 ? items[i - 1] : i + 2 < items.Count ? items[i + 2] : null);
    }

    private static DockZones With(DockZones zones, DockZone zone, List<string> items) => zone switch
    {
        DockZone.Left => zones with { Left = items },
        DockZone.Center => zones with { Center = items },
        _ => zones with { Right = items },
    };

    private static bool Same(DockZones a, DockZones b) =>
        a.Left.SequenceEqual(b.Left) && a.Center.SequenceEqual(b.Center) && a.Right.SequenceEqual(b.Right);
}
