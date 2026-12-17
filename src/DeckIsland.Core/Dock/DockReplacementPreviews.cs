namespace DeckIsland.Core;

/// <summary>How an app's window previews lay out: a thumbnail box per window, or their titles as a list.</summary>
public sealed record DockPreviewLayout(bool List, int Width = 0, int Height = 0);

/// <summary>A window's state for its menu, as Windows' own system menu reads it.</summary>
public sealed record DockWindowState(bool Minimized, bool Maximized, bool CanMinimize, bool CanMaximize, bool CanSize);

public enum DockWindowEntry { Restore, Move, Size, Minimize, Maximize, Close }
public enum DockGroupEntry { Cascade, Stack, Side, RestoreAll, MinimizeAll, CloseAll }
public enum DockShiftMenu { App, Window, Group, Folder }

// The previews over an app's button and the menus Shift+right-click opens, after Crest's model.ts.
public static class DockReplacementPreviews
{
    /// <summary>The pointer rests this long on an app before its previews open; they close this long after it leaves.</summary>
    public static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(400), Close = TimeSpan.FromMilliseconds(300);

    /// <summary>192 x 120 boxes (16:10), narrower so <paramref name="count"/> fit <paramref name="viewWidth"/> less 8 each side, the
    /// panel's 4 padding, 4 between tiles and 6 inside each; the list once a box would fall under 120 wide, or with no window.</summary>
    public static DockPreviewLayout Layout(int count, double viewWidth)
    {
        if (count < 1) return new(true);
        int w = Math.Min(192, (int)Math.Floor((viewWidth - 16 - 8 - (count - 1) * 4) / count) - 12);
        return w < 120 ? new(true) : new(false, w, (int)Math.Round(w * 120 / 192.0, MidpointRounding.AwayFromZero));
    }

    /// <summary>Several windows whose thumbnails all failed list their titles; one window, or only some failing, keep the tiles.</summary>
    public static bool FallsBack(IReadOnlyList<bool> shown, int count) => count > 1 && shown.Count > 0 && shown.All(s => !s);

    /// <summary>The window menu's rows, each enabled as Windows' system menu enables it; before the state is read, only Close.</summary>
    public static List<(DockWindowEntry Entry, bool Enabled)> WindowMenu(DockWindowState? s)
    {
        bool normal = s is { Minimized: false, Maximized: false };
        return
        [
            (DockWindowEntry.Restore, s is not null && (s.Minimized || s.Maximized)),
            (DockWindowEntry.Move, normal),
            (DockWindowEntry.Size, normal && s!.CanSize),
            (DockWindowEntry.Minimize, s is { CanMinimize: true, Minimized: false }),
            (DockWindowEntry.Maximize, s is { CanMaximize: true, Maximized: false }),
            (DockWindowEntry.Close, true),
        ];
    }

    public static readonly DockGroupEntry[] GroupMenu = [DockGroupEntry.Cascade, DockGroupEntry.Stack, DockGroupEntry.Side, DockGroupEntry.RestoreAll, DockGroupEntry.MinimizeAll, DockGroupEntry.CloseAll];

    /// <summary>What Shift+right-click opens: a folder's own menu, the window's with one window, the group's with several, else the app's.</summary>
    public static DockShiftMenu ShiftMenu(bool folder, int windows) =>
        folder ? DockShiftMenu.Folder : windows == 1 ? DockShiftMenu.Window : windows > 1 ? DockShiftMenu.Group : DockShiftMenu.App;
}
