namespace DeckIsland.Core;

// Which apps each replacement Dock bar lists and what a click on one does, after Crest's taskbar/tasks.rs.
public static class DockReplacementApps
{
    /// <summary>Whether a bar lists a window on <paramref name="windowMonitor"/> (null: not listed): on its own monitor's bar always;
    /// with Main and own also on the main bar; with All monitors on every bar. A window on a monitor with no bar of its own (Show on
    /// all displays off) shows on the main bar, as on Windows' main taskbar.</summary>
    public static bool Shows(DockAppsOn mode, bool primaryBar, nint? windowMonitor, nint barMonitor, IReadOnlyCollection<nint> bars) =>
        windowMonitor is { } m && (m == barMonitor || mode == DockAppsOn.AllMonitors
            || primaryBar && (mode == DockAppsOn.MainAndOwnMonitor || !bars.Contains(m)));

    /// <summary>A click on a window's button minimizes it only when it is the window in front; otherwise it comes forward.</summary>
    public static bool ToggleMinimizes(nint id, nint? active, bool minimized) => active == id && !minimized;

    /// <summary>The apps a bar lists: each app with only its windows that bar shows; a pinned app stays without any, a running one goes.</summary>
    public static List<DockApp> ForBar(IReadOnlyList<DockApp> apps, Func<DockWindowInfo, bool> shows) => apps
        .Select(app => app with { Windows = app.Windows.Where(shows).ToList() })
        .Select(app => app with { Active = app.Active && app.Windows.Count > 0 })
        .Where(app => app.Pinned || app.Windows.Count > 0)
        .ToList();

    /// <summary>The separator between an app's key and a window's handle on a window's own button.</summary>
    public const char WindowSeparator = '\n';

    /// <summary>The app's key of a button, also of a window's button.</summary>
    public static string AppKey(string key) => key.Split(WindowSeparator)[0];

    /// <summary>The window count on an app's icon: none under two windows, 9+ past nine.</summary>
    public static string? Badge(int windows) => windows < 2 ? null : windows > 9 ? "9+" : windows.ToString();

    /// <summary>A titled window button's width at icon <paramref name="size"/>: seven icons wide while there is room, down to four.</summary>
    public static (double Min, double Max) LabelSpan(double size) => (size * 4, size * 7);

    /// <summary>The bar's places, after Crest's barButtons: each pin outside a folder; each folder once, at its first app's place, its
    /// apps inside; a running app of a folder also on its own button, with the running apps; then the other running apps.</summary>
    public static List<DockBarPlace> Places(IReadOnlyList<DockApp> apps, IReadOnlyList<(DockPin Pin, string Key)> pins, IReadOnlyList<DockAppFolder> folders)
    {
        var pathOf = new Dictionary<string, string>();
        foreach (var (pin, key) in pins) pathOf.TryAdd(key, pin.Path);
        var keyOf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (pin, key) in pins) keyOf.TryAdd(pin.Path, key);
        var folderOf = new Dictionary<string, DockAppFolder>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in folders) foreach (var a in f.Apps) folderOf.TryAdd(a, f);
        var byKey = apps.GroupBy(a => a.Key).ToDictionary(g => g.Key, g => g.First());
        var result = new List<DockBarPlace>();
        var running = new List<DockBarPlace>();
        var drawn = new HashSet<string>();
        foreach (var app in apps)
        {
            if (app.Pinned && pathOf.TryGetValue(app.Key, out var path) && folderOf.TryGetValue(path, out var folder))
            {
                if (drawn.Add(folder.Id))
                {
                    var inside = folder.Apps.Where(keyOf.ContainsKey).Select(a => byKey.GetValueOrDefault(keyOf[a])).OfType<DockApp>().ToList();
                    result.Add(new DockBarPlace(new DockApp(DockReplacementFolders.Key(folder.Id), folder.Name, true, "", [], false), Folder: folder, FolderApps: inside));
                }
                if (app.Windows.Count > 0) running.Add(new DockBarPlace(app));
                continue;
            }
            if (!app.Pinned && running.Count > 0) { result.AddRange(running); running.Clear(); }
            result.Add(new DockBarPlace(app));
        }
        result.AddRange(running);
        return result;
    }

    /// <summary>One button per window ("When full", "Never"): an app with windows becomes one titled button for each, the window's
    /// title or the app's name; a pinned app without windows and a folder stay one untitled button.</summary>
    public static List<DockBarPlace> WindowButtons(IReadOnlyList<DockBarPlace> places, long foreground) => places.SelectMany(p =>
        p.Folder is not null || p.App.Windows.Count == 0 ? [p]
        : p.App.Windows.Select(w => new DockBarPlace(p.App with { Key = p.App.Key + WindowSeparator + w.Handle, Windows = [w], Active = w.Handle == foreground },
            Title: w.Title.Length > 0 ? w.Title : p.App.Name))).ToList();
}

/// <summary>A button on the bar: an app, a window of one (with its title), or a folder with its apps.</summary>
public sealed record DockBarPlace(DockApp App, string? Title = null, DockAppFolder? Folder = null, IReadOnlyList<DockApp>? FolderApps = null);
