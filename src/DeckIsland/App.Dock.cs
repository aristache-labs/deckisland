using System.IO;
using DeckIsland.Core;
using DeckIsland.Native;

namespace DeckIsland;

// DeckIsland Dock, the taskbar replacement. Everything about it stays apart from the island: its settings are dock.json
// (DockSettingsStore) and its page in the settings window (SettingsDock) edits them. The island's settings hold only the on/off
// switch (DeckSettings.DockEnabled). There is one DockWindow on the main screen, or one on each screen (DockSettings.Displays).
public partial class App
{
    private static readonly TimeSpan DockSaveDelay = TimeSpan.FromMilliseconds(400);
    private DockSettingsStore? _dockStore;
    private DockSettings? _dockSettings;
    private DockReplacementSession? _dockReplacement;
    internal DockReplacementSession DockReplacement => _dockReplacement ??= new(Store.DirectoryPath);
    private readonly List<DockWindow> _docks = [];
    private DockKeys? _dockKeys;
    private bool _dockCrashGuard;
    private System.Windows.Threading.DispatcherTimer? _dockSave;
    private DockWidgetPicker? _dockPicker;
    private bool _dockMonitorWatched;

    // The last system monitor reading, for the dock's CPU and RAM widgets.
    internal MonitorSnapshot? DockMonitor { get; private set; }
    // While the widget picker is open the dock's widgets carry remove badges.
    internal bool DockPickerOpen => _dockPicker is not null;

    private bool DockShows(DockWidgetKind kind) => _docks.Count > 0 && DockSettings.Widgets.Any(w => w.Kind == kind);
    private bool DockWantsProcesses => DockShows(DockWidgetKind.TopCpu) || DockShows(DockWidgetKind.TopRam) || BarWants("processes");

    // The new Dock's bars, each with the widgets it shows (Step 25): the system is read for them as for the legacy dock's.
    private readonly Dictionary<object, HashSet<string>> _barWidgets = [];
    internal void PresentBarWidgets(object bar, IEnumerable<string>? widgets)
    {
        if (widgets is null) _barWidgets.Remove(bar); else _barWidgets[bar] = [.. widgets];
        if (Exiting) return;
        ApplyMonitorDemand(false);
        UpdateDeviceDemand();
        StartMedia();
        // The AI rings read the usage as a panel that shows quotas does (QuotaWantedAnywhere).
        if (_dataKey != DataKey() && Deck is not null) { _dataKey = DataKey(); _ = Deck.RefreshAutomaticallyAsync(queueIfBusy: true); }
    }
    internal bool BarWants(string widget) => _barWidgets.Values.Any(set => set.Contains(widget));
    private bool DockWantsCalendar => _docks.Count > 0 && DockSettings.Widgets.Any(w =>
        w.Kind is DockWidgetKind.Calendar or DockWidgetKind.Date or DockWidgetKind.Today or DockWidgetKind.NextEvent) || BarWants("calendar");

    // Read from dock.json the first time the dock or its settings need them.
    internal DockSettings DockSettings
    {
        get
        {
            if (_dockSettings is null)
            {
                _dockStore ??= new DockSettingsStore(Store.DirectoryPath);
                _dockSettings = _dockStore.Load();
            }
            return _dockSettings;
        }
    }

    // Follows DeckSettings.DockEnabled. Switched off (and at every start with it off), the taskbar is given back, a state file
    // left by a run that never restored included.
    private void ApplyDock()
    {
        if (!Settings.DockEnabled) { StopDock(); return; }
        // Only one Dock ever holds the taskbar: switching between them stops the other first, which gives the taskbar back.
        if (DockReplacement.Settings.Live) { if (_docks.Count > 0) StopDock(); StartLiveDock(); return; }
        if (_liveDocks.Count > 0) StopDock();
        if (_docks.Count > 0) { PresentWeather(DockWeatherViewer, DockWantsWeather); return; }
        GuardDockCrash();
        if (!_dockMonitorWatched) { _dockMonitorWatched = true; MonitorUpdated += snapshot => DockMonitor = snapshot; }
        DockTaskbar.Apply(DockSettings.TaskbarMode);
        SyncDocks();
        ApplyDockKeys();
        ApplyDockData();
    }

    // The system monitor is read while a dock shows a CPU or RAM widget (App.ApplyMonitorDemand).
    // Media sessions are kept while a dock shows Now Playing (App.StartMedia); weather is read while it shows Weather.
    internal bool DockWantsMedia => _docks.Count > 0 && DockSettings.Widgets.Any(w => w.Kind == DockWidgetKind.NowPlaying) || BarWants("title") || BarWants("equalizer");
    // Sunset dark mode needs the weather's place for the sun's times.
    private bool DockWantsWeather => _docks.Count > 0 && (DockSettings.SunsetDarkMode || DockSettings.Widgets.Any(w =>
        DockWidgets.IsWeather(w.Kind) || w.Kind is DockWidgetKind.Today or DockWidgetKind.ClockWeather or DockWidgetKind.SevenDays));
    private static readonly object DockWeatherViewer = new();

    // The readings the dock's widgets need, started or let go to match them.
    private void ApplyDockData()
    {
        if (Exiting) return;
        ApplyMonitorDemand(false);
        StartMedia();
        PresentWeather(DockWeatherViewer, DockWantsWeather);
        if (DockWantsCalendar) RefreshCalendarIfOld(TimeSpan.FromMinutes(12));
        ApplyAutomations();
        ApplyDockTray();
    }

    internal bool DockWantsMonitor => _docks.Count > 0 && DockSettings.Widgets.Any(w => w.Kind is DockWidgetKind.Cpu
        or DockWidgetKind.Memory or DockWidgetKind.Network or DockWidgetKind.TopCpu or DockWidgetKind.TopRam or DockWidgetKind.Temperature)
        || BarWants("readings") || BarWants("disk") || BarWants("processes") || BarWants("battery") || BarWants("temps");

    private void GuardDockCrash()
    {
        if (_dockCrashGuard) return;
        _dockCrashGuard = true;
        AppDomain.CurrentDomain.UnhandledException += (_, _) => DockTaskbar.Restore();
    }

    private void StopDock()
    {
        StopLiveDock();
        _dockPicker?.Close();
        foreach (var dock in _docks.ToList()) dock.Close();
        _docks.Clear();
        _dockKeys?.Dispose(); _dockKeys = null; _dockKeysFor = default;
        FlushDockSettings();
        DockTaskbar.Stop();
        // The tray host gives the tray back to Explorer even while the app exits (ApplyDockData does nothing then).
        ApplyDockTray();
        ApplyDockData();
    }

    // One dock per wanted screen: the main one, or every one; docks on screens no longer wanted or connected are closed.
    internal void SyncDocks()
    {
        if (!Settings.DockEnabled) return;
        var displays = Native.Displays.Current();
        var wanted = DockSettings.Displays == DockDisplays.All ? displays : displays.Where(d => d.Primary).Take(1).ToList();
        // No screen reported (mid-change): keep the docks there are rather than close them all with nothing to bring them back.
        if (wanted.Count == 0) return;
        foreach (var dock in _docks.Where(d => wanted.All(w => w.Device != d.Device || w.Handle != d.Monitor)).ToList()) { dock.Close(); _docks.Remove(dock); }
        foreach (var display in wanted.Where(w => _docks.All(d => d.Device != w.Device)))
        {
            var dock = new DockWindow(this, display.Handle, display.Device);
            _docks.Add(dock);
            dock.Show();
        }
        foreach (var dock in _docks) { dock.Place(); dock.ClaimPanicKey(); }
    }

    // The keyboard hook runs while Win+1..0 or Win+T is wanted, and is made again when that choice changes.
    private (bool Apps, bool Switcher) _dockKeysFor;
    private void ApplyDockKeys()
    {
        var wanted = (DockSettings.AppShortcuts, DockSettings.AppSwitcher);
        if (_dockKeys is not null && wanted == _dockKeysFor) return;
        _dockKeys?.Dispose(); _dockKeys = null; _dockKeysFor = wanted;
        if (!wanted.AppShortcuts && !wanted.AppSwitcher) return;
        _dockKeys = new DockKeys(wanted.AppShortcuts ? index => _docks.FirstOrDefault()?.ActivateApp(index) : null,
            wanted.AppSwitcher ? () => _docks.FirstOrDefault()?.ShowSwitcher() : null);
    }

    // lumabar's widget picker, from the bar's menu or the settings page.
    internal void OpenDockPicker()
    {
        if (_dockPicker is null)
        {
            _dockPicker = new DockWidgetPicker(this);
            _dockPicker.Closed += (_, _) => { _dockPicker = null; RefreshDocks(); };
            _dockPicker.Show();
            RefreshDocks();
        }
        _dockPicker.Activate();
    }

    internal DockWindow? FirstDock => _docks.FirstOrDefault();

    private void RefreshDocks() { foreach (var dock in _docks) dock.Apply(); }

    // The dock's own panic key (DockWindow): switches it off as the island's settings would.
    internal void TurnOffDock()
    {
        if (!Settings.DockEnabled) return;
        var copy = Settings.Copy(); copy.DockEnabled = false; UpdateSettings(copy);
    }

    // Takes effect at once; written to dock.json a moment after the last change, so a dragged slider does not write on every step.
    internal void UpdateDockSettings(DockSettings settings, bool keepPanels = false)
    {
        settings.Normalize();
        var previous = DockSettings;
        _dockSettings = settings;
        if (_dockSave is null)
        {
            _dockSave = new System.Windows.Threading.DispatcherTimer { Interval = DockSaveDelay };
            _dockSave.Tick += (_, _) => FlushDockSettings();
        }
        _dockSave.Stop(); _dockSave.Start();
        if (_docks.Count == 0) return;
        if (settings.TaskbarMode != previous.TaskbarMode) DockTaskbar.Apply(settings.TaskbarMode);
        if (settings.Displays != previous.Displays) SyncDocks();
        ApplyDockKeys();
        ApplyDockData();
        foreach (var dock in _docks) dock.Apply(keepPanels);
        _dockPicker?.Refresh();
    }

    private void FlushDockSettings()
    {
        if (_dockSave is not { IsEnabled: true }) return;
        _dockSave.Stop();
        try { _dockStore!.Save(DockSettings); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _recordCrash?.Invoke(ex); }
    }
}
