using System.Runtime.CompilerServices;
using DeckIsland.Core;
using DeckIsland.Native;
using ManagedShell.WindowsTray;

namespace DeckIsland;

// The Dock's bars: with the Dock on, one DockReplacementWindow per wanted screen takes the Windows taskbar's place. DockTaskbar hides that taskbar, records how it was,
// and gives it back when the Dock stops, DeckIsland exits, or (through its watchdog) DeckIsland is killed.
public partial class App
{
    private readonly List<DockReplacementWindow> _liveDocks = [];
    private DockBarKeys? _liveDockKeys;
    private bool _liveDockWired;

    // The screens with a live bar: a window on a screen without one shows on the main bar (DockReplacementApps.Shows).
    internal IReadOnlyCollection<nint> LiveDockMonitors => _liveDocks.Select(d => (nint)d.Monitor).ToList();

    private void StartLiveDock()
    {
        if (!_liveDockWired)
        {
            _liveDockWired = true;
            DockReplacement.Changed += LiveDockSettingsChanged;
        }
        if (_liveDocks.Count > 0) return;
        GuardDockCrash();
        _dockWasOnTop = DockOnTop;
        DockTaskbar.Apply(DockTaskbarMode.Hide);
        _liveDocksReserved = DockReplacementWindow.Reserves(DockReplacement.Settings);
        SyncLiveDocks();
        SyncLiveDockKeys();
        ApplyDockTray();
        ApplyDockStatus();
    }

    private void StopLiveDock()
    {
        _liveDockKeys?.Dispose(); _liveDockKeys = null;
        foreach (var dock in _liveDocks.ToList()) dock.Close();
        _liveDocks.Clear();
        ApplyDockStatus();
    }

    // A change of the Dock's settings redraws the bars where they are.
    private bool? _liveDocksReserved;
    private bool _dockWasOnTop;
    private void LiveDockSettingsChanged()
    {
        if (Exiting) return;
        if (_liveDocks.Count == 0) return;
        // The island's room depends on the bar's edge: given back before the bar moves there, kept again once it has left.
        bool top = DockOnTop, moved = _dockWasOnTop != top;
        _dockWasOnTop = top;
        if (top) foreach (var deck in Decks) deck.GiveBackRoom();
        else if (moved) Dispatcher.BeginInvoke(() => { foreach (var deck in Decks) deck.ApplySettings(); });
        bool reserves = DockReplacementWindow.Reserves(DockReplacement.Settings);
        bool restoring = reserves && _liveDocksReserved == false;
        if (restoring) { foreach (var dock in _liveDocks) dock.Close(); _liveDocks.Clear(); }
        _liveDocksReserved = reserves;
        // Explorer's Shell_TrayWnd must be first while the replacement AppBars register their strips.
        var tray = restoring && DockTray is not null ? _trayService : null;
        if (tray is not null) Suspend(tray);
        try { SyncLiveDocks(); }
        finally { if (tray is not null) Resume(tray); }
        SyncLiveDockKeys();
        ApplyDockTray();
        ApplyDockStatus();
        foreach (var dock in _liveDocks) dock.Apply();
    }

    [UnsafeAccessor(UnsafeAccessorKind.Method)]
    private static extern void Suspend(TrayService tray);

    [UnsafeAccessor(UnsafeAccessorKind.Method)]
    private static extern void Resume(TrayService tray);

    // Settings → Dock's warnings, read as the page is drawn.
    internal bool DockSlideBlocked => _liveDocks.Any(d => d.SlideBlocked);
    internal bool DockReserveFailed => _liveDocks.Any(d => d.ReserveFailed);
    internal bool DockKeysFailed => _liveDockKeys is { Failed: true };

    // Win+number, Win+T and Win+B while the bars run and Settings → Dock's "Windows keyboard shortcuts" is on.
    private void SyncLiveDockKeys()
    {
        bool want = _liveDocks.Count > 0 && DockReplacement.Settings.WindowsKeys;
        if (want == (_liveDockKeys is not null)) return;
        if (want) _liveDockKeys = new DockBarKeys(LiveDockKey);
        else { _liveDockKeys!.Dispose(); _liveDockKeys = null; }
    }

    // A key goes to the bar of the screen the app in front is on, else the main bar.
    private void LiveDockKey(DockBarKey key)
    {
        var front = WindowsHost.MonitorOf((IntPtr)DockAppWindows.Foreground);
        var dock = _liveDocks.FirstOrDefault(d => d.Monitor == front) ?? _liveDocks.FirstOrDefault(d => d.Primary) ?? _liveDocks.FirstOrDefault();
        dock?.BarKey(key);
    }

    // One bar per wanted screen.
    internal void SyncLiveDocks()
    {
        if (!Settings.DockEnabled) return;
        var displays = Native.Displays.Current();
        var wanted = DockReplacement.Settings.Displays == DockDisplays.All ? displays : displays.Where(d => d.Primary).Take(1).ToList();
        // No screen reported (mid-change): keep the bars there are rather than close them all with nothing to bring them back.
        if (wanted.Count == 0) return;
        foreach (var dock in _liveDocks.Where(d => wanted.All(w => w.Device != d.Device || w.Handle != d.Monitor)).ToList()) { dock.Close(); _liveDocks.Remove(dock); }
        foreach (var display in wanted.Where(w => _liveDocks.All(d => d.Device != w.Device)))
        {
            var dock = new DockReplacementWindow(this, display.Handle, display.Device, display.Primary);
            _liveDocks.Add(dock);
            dock.Show();
        }
        foreach (var dock in _liveDocks)
        {
            // The main screen may change (Windows' display settings): its bar takes every item, the old main bar loses them.
            bool primary = wanted.Any(w => w.Device == dock.Device && w.Primary);
            if (primary != dock.Primary) { dock.Primary = primary; dock.Redraw(); }
            dock.Place(); dock.ClaimPanicKey();
        }
    }
}
