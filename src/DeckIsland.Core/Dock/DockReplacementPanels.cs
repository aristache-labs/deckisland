namespace DeckIsland.Core;

/// <summary>An item's span along the bar, for knowing it again under its open panel.</summary>
public readonly record struct DockPanelAnchor(double X, double W);

// The bar's floating panels (Step 18), after Crest's panelModel.ts and model.ts placeMenu: one panel per bar at a time, sized to its
// content and to the room beside the bar, centred over the item that opened it and kept inside the screen. Pure; sizes in DIPs.
public static class DockReplacementPanels
{
    /// <summary>Room between the bar and the panel.</summary>
    public const double Gap = 8;
    /// <summary>The least room between the panel and the screen's sides.</summary>
    public const double Edge = 8;
    public const double Radius = 16;
    /// <summary>The panel's padding, as Crest's 12 px round its cells.</summary>
    public const double Pad = 12;
    /// <summary>Hidden items fill rows up to this wide.</summary>
    public const double RowMax = 480;
    public const int MaxRows = 4;
    public static readonly TimeSpan Open = TimeSpan.FromMilliseconds(180), Close = TimeSpan.FromMilliseconds(120);
    /// <summary>How far the panel starts toward the bar as it opens.</summary>
    public const double Nudge = 2;

    /// <summary>The panel's left edge: centred over its item, kept <paramref name="edge"/> inside the view.</summary>
    public static double Left(double anchorX, double anchorW, double w, double viewW, double edge = Edge) =>
        Math.Max(edge, Math.Min(anchorX + anchorW / 2 - w / 2, viewW - edge - w));

    /// <summary>How wide a panel over <paramref name="centre"/> is with its left or right side at <paramref name="x"/>: it grows to both
    /// sides, or away from the screen's side it already rests at.</summary>
    public static double WidthAt(double x, bool right, double centre, double viewW, double edge = Edge)
    {
        double half = right ? x - centre : centre - x, room = right ? centre - edge : viewW - edge - centre;
        return half <= room ? 2 * half : half + room;
    }

    /// <summary>A panel's saved size made usable: no smaller than it needs, no larger than the room, unless the room is smaller still.</summary>
    public static (double W, double H) Sized((double W, double H) saved, (double W, double H) least, (double W, double H) room) =>
        (Math.Max(least.W, Math.Min(Math.Floor(saved.W), Math.Floor(room.W))), Math.Max(least.H, Math.Min(Math.Floor(saved.H), Math.Floor(room.H))));

    /// <summary>The panel's top: <paramref name="off"/> (the bar's band plus the gap) from the bar's screen edge.</summary>
    public static double Top(bool barOnTop, double off, double h, double viewH) => barOnTop ? off : viewH - off - h;

    /// <summary>The size lowered to the room there is.</summary>
    public static (double W, double H) Fit((double W, double H) size, (double W, double H) room) =>
        (Math.Floor(Math.Min(size.W, room.W)), Math.Floor(Math.Min(size.H, room.H)));

    /// <summary>The room for a panel on a screen <paramref name="view"/> big with the bar's band <paramref name="band"/> tall.</summary>
    public static (double W, double H) Room((double W, double H) view, double band) => (view.W - 2 * Edge, view.H - band - Gap - Edge);

    /// <summary>The same item, known by its span: two spans that overlap (an item may shift or widen under its panel, two never overlap).</summary>
    public static bool SameAnchor(DockPanelAnchor a, DockPanelAnchor b) => a.W > 0 && b.W > 0 && a.X < b.X + b.W && b.X < a.X + a.W;

    /// <summary>Whether a click that opens <paramref name="key"/> at <paramref name="anchor"/> closes the open panel; else it opens there, or the open one moves.</summary>
    public static bool Closes((string Key, DockPanelAnchor Anchor)? open, string key, DockPanelAnchor anchor) =>
        open is { } o && o.Key == key && SameAnchor(o.Anchor, anchor);

    /// <summary>What is open after that click: nothing when it closes the panel, else the item clicked.</summary>
    public static (string Key, DockPanelAnchor Anchor)? AfterClick((string Key, DockPanelAnchor Anchor)? open, string key, DockPanelAnchor anchor) =>
        Closes(open, key, anchor) ? null : (key, anchor);

    public static int FolderCols(int count) => Math.Min(5, Math.Max(3, count));

    /// <summary>A folder's panel: its name's row, then cells (icon + 16) FolderCols to a row, four rows at most; 200 wide at least.</summary>
    public static (double W, double H) FolderSize(double icon, int count)
    {
        int cols = FolderCols(count), rows = Math.Min(MaxRows, Math.Max(1, (count + cols - 1) / cols));
        return (Math.Max(200, cols * (icon + 16) + 2 * Pad), 36 + rows * (icon + 16) + 2 * Pad);
    }

    /// <summary>The tray's hidden icons to a row: five, six once they pass two rows of five; fewer icons take one row.</summary>
    public static int TrayCols(int count) => count > 10 ? 6 : Math.Clamp(count, 1, 5);

    /// <summary>The tray panel around exactly its icons, its border included; with none, room for the hint.</summary>
    public static (double W, double H) TraySize(double icon, int count)
    {
        const double chrome = 2 * Pad + 2;
        if (count == 0) return (200 + chrome, 40 + chrome);
        int cols = TrayCols(count);
        return (cols * (icon + 16) + chrome, (count + cols - 1) / cols * (icon + 16) + chrome);
    }

    /// <summary>Hidden items in rows as wide as fit RowMax, in order; as wide as the widest row, four rows at most.</summary>
    public static (double W, double H) WidgetsSize(IReadOnlyList<double> widths, double row, double gap)
    {
        var rows = new List<double>();
        foreach (var w in widths)
            if (rows.Count > 0 && rows[^1] + gap + w <= RowMax) rows[^1] += gap + w;
            else rows.Add(w);
        int n = Math.Min(Math.Max(rows.Count, 1), MaxRows);
        return (rows.DefaultIfEmpty(0).Max() + 2 * Pad, n * row + (n - 1) * gap + 2 * Pad);
    }

    /// <summary>Which row each item goes in, by the same rule as WidgetsSize.</summary>
    public static IReadOnlyList<int> Rows(IReadOnlyList<double> widths, double gap)
    {
        var at = new List<int>(); double used = 0;
        foreach (var w in widths)
        {
            if (at.Count > 0 && used + gap + w <= RowMax) { used += gap + w; at.Add(at[^1]); }
            else { at.Add(at.Count == 0 ? 0 : at[^1] + 1); used = w; }
        }
        return at;
    }
}
