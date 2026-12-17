using DeckIsland.Core;
using DeckIsland.Native;

namespace DeckIsland;

// DeckIsland Dock, the taskbar replacement after Crest's taskbar (App.DockLive.cs runs its bars). Its settings are their own
// (DockReplacementSession), edited in Settings → Dock; the island's settings hold only the on/off switch (DeckSettings.DockEnabled).
// The previous Dock's dock.json is still read, only for Settings → Dock → Items → Import from the previous Dock.
public partial class App
{
    private DockSettingsStore? _dockStore;
    private DockSettings? _dockSettings;
    private DockReplacementSession? _dockReplacement;
    internal DockReplacementSession DockReplacement => _dockReplacement ??= new(Store.DirectoryPath);
    private bool _dockCrashGuard;

    private bool DockWantsProcesses => BarWants("processes");

    // The bars, each with the widgets it shows: the system, media, calendar and devices are read while one shows a widget that needs them.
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
    private bool DockWantsCalendar => BarWants("calendar");
    internal bool DockWantsMedia => BarWants("title") || BarWants("equalizer");
    internal bool DockWantsMonitor => BarWants("readings") || BarWants("disk") || BarWants("processes") || BarWants("battery") || BarWants("temps") || BarWants("cpuram");

    /// <summary>The previous Dock's settings (dock.json), read the first time Import asks for them.</summary>
    internal DockSettings DockSettings => _dockSettings ??= (_dockStore ??= new DockSettingsStore(Store.DirectoryPath)).Load();

    // Follows DeckSettings.DockEnabled. Switched off (and at every start with it off), the taskbar is given back, a state file
    // left by a run that never restored included.
    private void ApplyDock()
    {
        if (!Settings.DockEnabled) { StopDock(); return; }
        StartLiveDock();
    }

    private void GuardDockCrash()
    {
        if (_dockCrashGuard) return;
        _dockCrashGuard = true;
        AppDomain.CurrentDomain.UnhandledException += (_, _) => DockTaskbar.Restore();
    }

    private void StopDock()
    {
        StopLiveDock();
        DockTaskbar.Stop();
        // The tray host gives the tray back to Explorer even while the app exits.
        ApplyDockTray();
    }

    // A short notice on the island (the screen time summary), quiet during the quiet hours the previous Dock's settings hold.
    internal void DockAlert(string key, string text, string? body)
    {
        var settings = DockSettings;
        if (settings.QuietHours && DockSmart.Quiet(DateTime.Now, settings.QuietFrom, settings.QuietTo)) return;
        ShowHud(new HudMessage(key, HudIcon.Notice, text, Body: body, Hold: TimeSpan.FromSeconds(6)));
        if (settings.AlertSound) System.Media.SystemSounds.Asterisk.Play();
    }

    // The Dock's own panic key (Ctrl+Alt+Shift+Q): switches it off as the island's settings would.
    internal void TurnOffDock()
    {
        if (!Settings.DockEnabled) return;
        var copy = Settings.Copy(); copy.DockEnabled = false; UpdateSettings(copy);
    }
}
