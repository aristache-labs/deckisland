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
}
