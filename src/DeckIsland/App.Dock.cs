using DeckIsland.Core;
using DeckIsland.Native;

namespace DeckIsland;

// DeckIsland Dock, the taskbar replacement after Crest's taskbar (App.DockLive.cs runs its bars). Its settings are their own
// (DockReplacementSession), edited in Settings → Dock; the island's settings hold only the on/off switch (DeckSettings.DockEnabled).
public partial class App
{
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
    private bool DockWantsCalendar => BarWants("calendar") || BarWants("timeline");
    internal bool DockWantsMedia => BarWants("title") || BarWants("equalizer");
    internal bool DockWantsMonitor => BarWants("readings") || BarWants("disk") || BarWants("processes") || BarWants("battery") || BarWants("temps") || BarWants("cpuram");

    // Follows DeckSettings.DockEnabled. Switched off (and at every start with it off), the taskbar is given back, a state file
    // left by a run that never restored included.
    private void ApplyDock()
    {
        DockReplacementMotion.Bounces = Settings.Bounce;
        if (!Settings.DockEnabled) { StopDock(); return; }
        if (DockOnTop) foreach (var deck in Decks) deck.GiveBackRoom();
        DockWallpapers.Configure();
        StartLiveDock();
    }

    // The Dock's bar on the top edge: Windows would put it below a strip already kept there for the island, so none is kept.
    internal bool DockOnTop => Settings.DockEnabled && DockReplacement.Settings.Edge == DockEdge.Top;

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

    // A short notice on the island (the screen time summary), with a tone.
    internal void DockAlert(string key, string text, string? body)
    {
        ShowHud(new HudMessage(key, HudIcon.Notice, text, Body: body, Hold: TimeSpan.FromSeconds(6)));
        System.Media.SystemSounds.Asterisk.Play();
    }

    // The Dock's own panic key (Ctrl+Alt+Shift+Q): switches it off as the island's settings would.
    internal void TurnOffDock()
    {
        if (!Settings.DockEnabled) return;
        var copy = Settings.Copy(); copy.DockEnabled = false; UpdateSettings(copy);
    }
}
