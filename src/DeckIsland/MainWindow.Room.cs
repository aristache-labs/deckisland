using System.Windows;
using DeckIsland.Core;
using DeckIsland.Native;

namespace DeckIsland;

// Room for the island (DeckSettings.KeepIslandRoom): maximized windows start below it, and it keeps its style over them.
public partial class MainWindow
{
    private readonly IslandStrip _strip = new();
    // The option as it holds here: set, and for an island that rests on the top edge, near it.
    private bool _keepsRoom;

    /// <summary>What the window in front calls for, as the rules and the room kept for the island have it.</summary>
    private WindowBehavior CurrentRule => RuleSource is var seen ? RuleFor(seen.Context, seen.App, seen.Path, seen.Kind) : default;

    // What this island's own monitor shows, and what the rules go by: the same, or the strongest of all (SameRuleOnAll). Everything
    // else, the strip kept above maximized windows among it, goes by the island's own monitor.
    internal ScreenPolicy.Seen OwnSeen => new(_context, _host.App.Name, _host.App.Path, _host.BackgroundKind);
    private ScreenPolicy.Seen RuleSource => _app.Settings.SameRuleOnAll && !_preview
        ? ScreenPolicy.Strongest(OwnSeen, _app.Decks.Where(deck => deck != this).Select(deck => deck.OwnSeen)) : OwnSeen;

    // The rule last laid out: another monitor's window lays this island out again only when it changes the answer.
    private WindowBehavior _laidRule;
    internal void FollowSharedRule() { if (IsLoaded && CurrentRule != _laidRule) ApplySettings(!_expanded); }
    private WindowBehavior RuleFor(ScreenContext context, string? name, string? path, ScreenContext? kind) =>
        Settings.Behavior(context, name, path, kind, _host.TabsUnder, _keepsRoom);

    // The screen as it is without the island's own strip; everything that places the island reads this one.
    private (Rect Bounds, Rect Work, double Scale) OwnScreen()
    {
        var (bounds, work, scale) = WindowsHost.MonitorScreen(MonitorHandle) ?? WindowsHost.PrimaryScreen();
        if (_strip.On(bounds) is not (> 0 and var own)) return (bounds, work, scale);
        double top = bounds.Top + IslandRoom.Others(work.Top - bounds.Top, own);
        return (bounds, new Rect(work.Left, top, work.Width, Math.Max(0, work.Bottom - top)), scale);
    }

    // How far down the island reaches at rest, in device pixels: its own style from the settings, without a notice or a rule.
    private double RestingBottom() => CollapsedGeometry.Resolve(Settings, Settings.Style, _screenMonitor, _screenWork, _pixelsPerDip, panelScale: _scale, corners: CornerFactor).Surface is var rest
        ? (rest.Y + rest.Height) * _pixelsPerDip : 0;

    /// <summary>Whether room can be kept for the island where its settings put it.</summary>
    internal bool RoomFits => !_app.DockOnTop && Settings.Dock(Settings.Style).Edge == ScreenEdge.Top && IslandRoom.Fits(RestingBottom(), _screenMonitor.Height * _pixelsPerDip);

    // Hidden and opened by its hotkey for a moment, the island keeps no room: every maximized window would move twice.
    private void ReadRoom() => _keepsRoom = Settings.KeepIslandRoom && RoomFits && !_app.UserHidden && !(_app.RuleHidesAll && _lead is null);

    private void KeepRoom(Rect bounds, Rect work)
    {
        // Dragged, the island is on its way elsewhere: the strip follows when it is let go.
        if (_moveOverlay is not null) return;
        _strip.Set(bounds, _keepsRoom && !_app.Exiting && !_retiring ? IslandRoom.Strip(RestingBottom(), work.Top - bounds.Top) : 0);
    }

    /// <summary>Gives the strip back at once, before the Dock's bar asks for the same edge.</summary>
    internal void GiveBackRoom() => _strip.Dispose();
}
