using DeckIsland.Core;
using DeckIsland.Native;

namespace DeckIsland;

// The replacement Dock run for real (Step 9): with the Dock on and Settings → Dock → General's "Use the new Dock" on, one
// DockReplacementWindow per wanted screen takes the Windows taskbar's place. DockTaskbar hides that taskbar, records how it was,
// and gives it back when the Dock stops, DeckIsland exits, or (through its watchdog) DeckIsland is killed.
public partial class App
{
    private readonly List<DockReplacementWindow> _liveDocks = [];
    private DockBarKeys? _liveDockKeys;
    private bool _liveDockWired;
    private bool _liveDockWas;

    // The screens with a live bar: a window on a screen without one shows on the main bar (DockReplacementApps.Shows).
    internal IReadOnlyCollection<nint> LiveDockMonitors => _liveDocks.Select(d => (nint)d.Monitor).ToList();

    private void StartLiveDock()
    {
        if (!_liveDockWired)
        {
            _liveDockWired = true;
            _liveDockWas = DockReplacement.Settings.Live;
            DockReplacement.Changed += LiveDockSettingsChanged;
        }
        if (_liveDocks.Count > 0) return;
        GuardDockCrash();
        DockTaskbar.Apply(DockTaskbarMode.Hide);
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

    // Switching "Use the new Dock" swaps the Docks; any other change redraws the bars where they are.
    private void LiveDockSettingsChanged()
    {
        if (Exiting) return;
        bool live = DockReplacement.Settings.Live;
        if (live != _liveDockWas) { _liveDockWas = live; ApplyDock(); return; }
        if (_liveDocks.Count == 0) return;
        SyncLiveDocks();
        SyncLiveDockKeys();
        ApplyDockTray();
        ApplyDockStatus();
        foreach (var dock in _liveDocks) dock.Apply();
    }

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

    // One bar per wanted screen, as App.SyncDocks for the legacy Dock.
    internal void SyncLiveDocks()
    {
        if (!Settings.DockEnabled || !DockReplacement.Settings.Live) return;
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
