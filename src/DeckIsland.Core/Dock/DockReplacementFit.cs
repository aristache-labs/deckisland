namespace DeckIsland.Core;

// How the replacement Dock fits a bar that is too narrow, after Crest's fit.ts: the apps at full size, then narrow, then the last
// ones behind "…"; when even one app and "…" do not fit, the tray's kept icons go back behind ^, then widgets farthest from the
// centre first, the centre's last first, never the clock. Growing back takes FitMargin px more than shrinking, so nothing flickers.

public enum DockFitMode { Labels, Full, Compact, Overflow }

/// <summary>An item on the bar other than the apps, at its width; <c>Gives</c> marks what may leave when the bar is too narrow.</summary>
public sealed record DockFitEntry(string Id, double Width, DockFitGives Gives = DockFitGives.None);

public enum DockFitGives { None, Tray, Widget }

/// <summary>One button per window ("When full" and "Never"): how many, how many have a window, a titled button's width range.</summary>
public sealed record DockFitSplit(int Count, int Titled, double Min, double Max, bool Never);

/// <summary>What the bar measured, in DIPs. <c>Inner</c> is the room inside the bar; <c>Row</c> is the capsule, every zone in one row.</summary>
public sealed record DockFitMeasure(
    double Inner, double Gap, bool Row, DockZone? Apps,
    IReadOnlyList<DockFitEntry> Left, IReadOnlyList<DockFitEntry> Center, IReadOnlyList<DockFitEntry> Right,
    int Count, double Full, double Compact, DockFitSplit? Split = null, double? More = null)
{
    public IReadOnlyList<DockFitEntry> Zone(DockZone zone) => zone switch { DockZone.Left => Left, DockZone.Center => Center, _ => Right };
}

public sealed record DockFit(DockFitMode Mode, int Visible, bool TrayBack, IReadOnlyList<string> Hide, bool Split, double Label)
{
    public bool Equals(DockFit? other) => other is not null && Mode == other.Mode && Visible == other.Visible && TrayBack == other.TrayBack
        && Hide.SequenceEqual(other.Hide) && Split == other.Split && Label == other.Label;
    public override int GetHashCode() => HashCode.Combine(Mode, Visible, TrayBack, Hide.Count, Split, Label);
}

public static class DockReplacementFit
{
    public const double FitMargin = 24;

    private static double Cost(IEnumerable<DockFitEntry> list, double gap) => list.Sum(x => x.Width + gap);
    private static bool Gives(DockFitEntry x) => x.Gives == DockFitGives.Widget && x.Id != "clock";

    // What gives way, in order: the tray, then the side zones' widgets with the least between them and the bar's end first (a tie:
    // the right zone's), then the centre's, last first.
    private static List<string> Steps(DockFitMeasure m)
    {
        var side = new List<(string Id, double Out)>();
        for (int i = 0; i < m.Right.Count; i++) if (Gives(m.Right[i])) side.Add((m.Right[i].Id, Cost(m.Right.Skip(i + 1), m.Gap)));
        for (int i = 0; i < m.Left.Count; i++) if (Gives(m.Left[i])) side.Add((m.Left[i].Id, Cost(m.Left.Take(i), m.Gap)));
        var order = m.Left.Concat(m.Center).Concat(m.Right).Any(x => x.Gives == DockFitGives.Tray) ? new List<string> { "tray" } : [];
        order.AddRange(side.OrderBy(x => x.Out).Select(x => x.Id)); // OrderBy is stable, as JS's sort
        order.AddRange(m.Center.Where(Gives).Select(x => x.Id).Reverse());
        return order;
    }

    public static DockFit Fit(DockFitMeasure m, DockFit? was)
    {
        var order = Steps(m);
        bool never = m.Split?.Never == true;
        int n = never ? m.Split!.Count : m.Count;
        int apps = m.Apps is null ? 0 : n;
        double Span(IReadOnlyList<DockFitEntry> list, bool withApps) => list.Count > 0 || (withApps && apps > 0) ? Cost(list, m.Gap) - m.Gap : 0;
        double Room(int k)
        {
            var gone = order.Take(k).ToHashSet();
            string? first = order.Take(k).FirstOrDefault(x => x != "tray");
            List<DockFitEntry> Keep(DockZone z)
            {
                var all = m.Zone(z);
                var kept = all.Where(x => !(x.Gives == DockFitGives.Tray ? gone.Contains("tray") : gone.Contains(x.Id))).ToList();
                if (m.More is { } more && all.Any(x => x.Id == first)) kept.Add(new DockFitEntry("more", more));
                return kept;
            }
            if (m.Row) return m.Inner - Span([.. Keep(DockZone.Left), .. Keep(DockZone.Center), .. Keep(DockZone.Right)], true);
            // Each side counts once: the centre moves aside before its apps go behind "…".
            return m.Inner - Span(Keep(DockZone.Left), m.Apps == DockZone.Left) - Span(Keep(DockZone.Center), m.Apps == DockZone.Center)
                - Span(Keep(DockZone.Right), m.Apps == DockZone.Right);
        }
        double P = m.Full + m.Gap, p = m.Compact + m.Gap;
        double min = apps == 0 ? 0 : apps == 1 ? p : 2 * p;
        int wasK = 0;
        while (was is not null && wasK < order.Count && (order[wasK] == "tray" ? was.TrayBack : was.Hide.Contains(order[wasK]))) wasK++;
        int k = 0;
        while (k < order.Count && Room(k) < min + (k < wasK ? FitMargin : 0)) k++;
        // Nothing makes room enough: hide only as far as it pays (ties: fewer hidden).
        if (Room(k) < min) k = Enumerable.Range(0, order.Count + 1).Aggregate(0, (best, j) => Room(j) > Room(best) ? j : best);
        double R = Room(k);
        var taken = order.Take(k).ToList();
        DockFit Out(DockFitMode mode, int visible, bool split, double label = 0) =>
            new(mode, visible, taken.Contains("tray"), taken.Where(x => x != "tray").ToList(), split, label);

        if (m.Split is { } s && m.Apps is not null && s.Titled > 0)
        {
            double icons = (s.Count - s.Titled) * P;
            double w = Math.Min(s.Max, Math.Floor((R - icons - (was is not null && was.Mode != DockFitMode.Labels ? FitMargin : 0)) / s.Titled) - m.Gap);
            if (w >= s.Min) return Out(DockFitMode.Labels, s.Count, true, w);
        }
        if (apps == 0 || apps * P <= R - (was is { Mode: DockFitMode.Compact or DockFitMode.Overflow } ? FitMargin : 0)) return Out(DockFitMode.Full, n, never);
        if (apps < 2 || apps * p <= R - (was?.Mode == DockFitMode.Overflow ? FitMargin : 0)) return Out(DockFitMode.Compact, n, never);
        int v = (int)Math.Floor((R - p) / p);
        if (was?.Mode == DockFitMode.Overflow && v > was.Visible) v = Math.Max(was.Visible, (int)Math.Floor((R - FitMargin - p) / p));
        return Out(DockFitMode.Overflow, Math.Min(apps - 1, Math.Max(1, v)), never);
    }

    /// <summary>Which apps show when only <paramref name="visible"/> fit: the last go first, and the kept ones (the app in front, then
    /// those asking for attention) take the last places shown. Both lists keep the bar's order.</summary>
    public static (List<string> Shown, List<string> Hidden) SplitApps(IReadOnlyList<string> keys, int visible, IEnumerable<string> kept)
    {
        var head = keys.Take(visible).ToList();
        var want = kept.Distinct().ToList();
        var removable = head.Where(k => !want.Contains(k)).ToList();
        var promoted = want.Where(k => keys.Contains(k) && !head.Contains(k)).Take(removable.Count).ToList();
        var outSet = removable.Skip(removable.Count - promoted.Count).ToHashSet();
        var show = head.Where(k => !outSet.Contains(k)).Concat(promoted).ToHashSet();
        return (keys.Where(show.Contains).ToList(), keys.Where(k => !show.Contains(k)).ToList());
    }
}
