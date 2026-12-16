using DeckIsland.Core;

// Crest's fit.test.ts, case for case.
internal static class DockReplacementFitTests
{
    private static DockFitEntry E(string id, double w, DockFitGives g = DockFitGives.None) => new(id, w, g);
    private static DockFitEntry W(string id, double w) => new(id, w, DockFitGives.Widget);
    private static DockFitEntry T(double w) => new("tray", w, DockFitGives.Tray);

    // A floating bar on a 1440 px screen, Start before the apps, the DeckIsland button on the right, apps 40 px or 30 narrow.
    private static DockFitMeasure Bar(double inner = 1424, double gap = 2, bool row = false, DockZone? apps = DockZone.Center, int count = 0,
        DockFitEntry[]? left = null, DockFitEntry[]? center = null, DockFitEntry[]? right = null, DockFitSplit? split = null, double? more = null, bool noApps = false)
        => new(inner, gap, row, noApps ? null : apps, left ?? [], center ?? [E("start", 40)], right ?? [E("crest", 40)], count, 40, 30, split, more);

    private static DockFit F(DockFitMode mode, int visible, bool trayBack = false, string[]? hide = null, bool split = false, double label = 0)
        => new(mode, visible, trayBack, hide ?? [], split, label);

    private static DockFitSplit S(int count, int titled, bool never) => new(count, titled, 96, 168, never);

    public static void Run(Action<string, bool> check)
    {
        void Is(string name, DockFit actual, DockFit expected) => check("Dock fit: " + name, actual.Equals(expected));
        var fit = DockReplacementFit.Fit;
        const DockFitMode Full = DockFitMode.Full, Compact = DockFitMode.Compact, Overflow = DockFitMode.Overflow, Labels = DockFitMode.Labels;

        Is("full while they fit", fit(Bar(count: 32), null), F(Full, 32));
        Is("then narrow", fit(Bar(count: 33), null), F(Compact, 33));
        Is("then behind the button", fit(Bar(count: 43), null), F(Overflow, 41));

        DockFitEntry[] wc = [W("weather", 66), W("clock", 86), E("crest", 40)];
        Is("centre moves aside", fit(Bar(count: 28, right: wc), null), F(Full, 28));
        Is("each side counts once", fit(Bar(count: 5, left: [W("rings", 300), W("sys:searchbox", 130), W("weather", 200)]), null), F(Full, 5));
        Is("apps in a side zone", fit(Bar(count: 31, apps: DockZone.Left), null), F(Full, 31));
        Is("apps on the capsule", fit(Bar(count: 31, row: true), null), F(Full, 31));
        Is("another monitor folds the same", fit(Bar(inner: 784, count: 30, right: [T(32), T(32), E("tray-more", 32), E("crest", 40)]), null), F(Overflow, 17));

        var tight = Bar(count: 30, right: [E("crest", 114)]);
        Is("margin: full", fit(tight, null), F(Full, 30));
        Is("margin: compact stays", fit(tight, F(Compact, 30)), F(Compact, 30));
        var many = tight with { Count = 50 };
        Is("margin: overflow 38", fit(many, null), F(Overflow, 38));
        Is("margin: 37 stays", fit(many, F(Overflow, 37)), F(Overflow, 37));
        Is("margin: 39 shrinks", fit(many, F(Overflow, 39)), F(Overflow, 38));

        DockFitMeasure Docked(double inner, int count) => Bar(inner: inner, gap: 6, count: count, right: wc);
        Is("exact: full", fit(Docked(204 + 40 + 12 * 46, 12), null), F(Full, 12));
        Is("exact: one less is compact", fit(Docked(204 + 40 + 12 * 46 - 1, 12), null), F(Compact, 12));
        Is("exact: overflow 14", fit(Docked(204 + 40 + 12 * 46, 20), null), F(Overflow, 14));
        DockFitMeasure Side(double inner) => Bar(inner: inner, gap: 6, count: 12, apps: DockZone.Left, left: [E("start", 40)], center: [], right: wc);
        Is("exact side: full", fit(Side(40 + 12 * 46 + 204), null), F(Full, 12));
        Is("exact side: compact", fit(Side(40 + 12 * 46 + 204 - 1), null), F(Compact, 12));
        DockFitMeasure RowBar(double inner) => Bar(inner: inner, gap: 6, count: 12, row: true, right: wc);
        Is("exact row: full", fit(RowBar(40 + 12 * 46 + 6 + 204), null), F(Full, 12));
        Is("exact row: compact", fit(RowBar(40 + 12 * 46 + 6 + 204 - 1), null), F(Compact, 12));
        DockFitMeasure None(double inner) => Bar(inner: inner, gap: 6, noApps: true, center: [], right: wc);
        Is("no apps: all fit", fit(None(204), null), F(Full, 0));
        Is("no apps: weather hides", fit(None(203), null), F(Full, 0, hide: ["weather"]));

        DockFitMeasure Small(double inner) => Bar(inner: inner, count: 10, right: [W("weather", 60), T(32), T(32), E("tray-more", 32), W("timer", 80), E("crest", 40)]);
        Is("tray goes back first", fit(Small(370), null), F(Overflow, 2, trayBack: true));
        Is("then the outermost widget", fit(Small(320), null), F(Overflow, 3, trayBack: true, hide: ["timer"]));
        Is("no margin: one app", fit(Small(334), null), F(Overflow, 1, trayBack: true));
        Is("hidden timer stays hidden", fit(Small(334), F(Overflow, 2, trayBack: true, hide: ["timer"])), F(Overflow, 3, trayBack: true, hide: ["timer"]));

        DockFitEntry[] twc = [W("timer", 40), W("weather", 66), W("clock", 86), E("crest", 40)];
        DockFitMeasure Clock(double inner, double? more = null, bool row = false) => Bar(inner: inner, gap: 6, noApps: true, row: row, more: more, center: [], right: twc);
        Is("clock: all fit", fit(Clock(250), null), F(Full, 0));
        Is("clock: weather first", fit(Clock(249), null), F(Full, 0, hide: ["weather"]));
        Is("clock: then timer", fit(Clock(177), null), F(Full, 0, hide: ["weather", "timer"]));
        Is("clock never hides", fit(Clock(100), null), F(Full, 0, hide: ["weather", "timer"]));

        Is("more: nothing hidden", fit(Clock(250, 40), null), F(Full, 0));
        Is("more: in the weather's place", fit(Clock(224, 40), null), F(Full, 0, hide: ["weather"]));
        Is("more: one more hides for it", fit(Clock(223, 40), null), F(Full, 0, hide: ["weather", "timer"]));
        Is("more: none measured", fit(Clock(223), null), F(Full, 0, hide: ["weather"]));
        Is("more: capsule 224", fit(Clock(224, 40, true), null), F(Full, 0, hide: ["weather"]));
        Is("more: capsule 223", fit(Clock(223, 40, true), null), F(Full, 0, hide: ["weather", "timer"]));

        DockFitMeasure Narrow(DockFitEntry first, double inner, double? more = null) => Bar(inner: inner, count: 20, more: more, right: [first, W("clock", 86), E("crest", 40)]);
        Is("pays: calc hides", fit(Narrow(W("tool:calc", 32), 238), null), F(Overflow, 1, hide: ["tool:calc"]));
        Is("pays: button takes it back", fit(Narrow(W("tool:calc", 32), 238, 32), null), F(Overflow, 1));
        Is("pays: desktop strip stays", fit(Narrow(W("sys:desktop", 12), 238, 32), null), F(Overflow, 1));

        Is("never: titles at max", fit(Bar(count: 3, split: S(5, 5, true)), null), F(Labels, 5, split: true, label: 168));
        Is("never: narrower titles", fit(Bar(count: 3, split: S(10, 10, true)), null), F(Labels, 10, split: true, label: 132));
        Is("never: titles at min", fit(Bar(inner: 1274 + 80, count: 3, split: S(13, 13, true)), null), F(Labels, 13, split: true, label: 96));
        Is("never: icons", fit(Bar(inner: 1273 + 80, count: 3, split: S(13, 13, true)), null), F(Full, 13, split: true));
        Is("pinned keep icon width", fit(Bar(count: 5, split: S(12, 10, true)), null), F(Labels, 12, split: true, label: 124));
        Is("never folds per window", fit(Bar(count: 3, split: S(43, 43, true)), null), F(Overflow, 41, split: true));
        Is("when full: combined", fit(Bar(count: 5, split: S(20, 20, false)), null), F(Full, 5));
        DockFitMeasure Room(double r) => Bar(inner: r + 80, count: 5, split: S(13, 13, false));
        Is("when full: titles", fit(Room(1297), null), F(Labels, 13, split: true, label: 97));
        Is("when full: margin back", fit(Room(1297), F(Full, 5)), F(Full, 5));
        Is("when full: titles back", fit(Room(1298), F(Full, 5)), F(Labels, 13, split: true, label: 96));
        Is("titles to icons, no margin", fit(Bar(count: 3, split: S(31, 31, true)), F(Labels, 20, split: true, label: 96)), F(Full, 31, split: true));
        Is("no widget hides for titles", fit(Bar(inner: 272, count: 1, right: [W("clock", 86), E("crest", 40)], split: S(2, 2, true)), null), F(Full, 2, split: true));

        string[] keys = ["a", "b", "c", "d", "e"];
        void Split(string name, int visible, string[] kept, string[] shown, string[] hidden)
        {
            var (s, h) = DockReplacementFit.SplitApps(keys, visible, kept);
            check("Dock fit: split " + name, s.SequenceEqual(shown) && h.SequenceEqual(hidden));
        }
        Split("last go first", 3, [], ["a", "b", "c"], ["d", "e"]);
        Split("kept takes last place", 3, ["e"], ["a", "b", "e"], ["c", "d"]);
        Split("kept already shown", 3, ["b"], ["a", "b", "c"], ["d", "e"]);
        Split("two kept", 3, ["e", "d"], ["a", "d", "e"], ["b", "c"]);
        Split("one place", 1, ["e", "d", "e"], ["e"], ["a", "b", "c", "d"]);
        Split("all fit", 5, ["e"], keys, []);
    }
}
