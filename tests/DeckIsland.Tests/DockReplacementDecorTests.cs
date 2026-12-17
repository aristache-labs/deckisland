using DeckIsland.Core;

// Crest's decorModel.test.ts cases.
internal static class DockReplacementDecorTests
{
    public static void Run(Action<string, bool> check)
    {
        void Is(string name, bool ok) => check("Dock decor: " + name, ok);
        static DockDecor D(long id, bool overlay, DockProgress? p = null) => new(id, p, overlay, overlay ? $"tip {id}" : "");
        var decor = new Dictionary<long, DockDecor> { [1] = D(1, true), [2] = D(2, true), [3] = D(3, false) };
        long[] wins = [1, 2, 3];
        Is("front wins the overlay", DockReplacementDecor.ForButton(wins, decor, 2).Overlay?.Window == 2);
        Is("else the first with one", DockReplacementDecor.ForButton(wins, decor, 3).Overlay?.Window == 1 && DockReplacementDecor.ForButton(wins, decor, 0).Overlay?.Window == 1);
        var p = new DockProgress(DockProgressState.Paused, 0.3);
        Is("progress of the first with one", DockReplacementDecor.ForButton([1, 2], new Dictionary<long, DockDecor> { [1] = D(1, true), [2] = D(2, false, p) }, 1).Progress == p);
        Is("no windows, nothing", DockReplacementDecor.ForButton([], decor, 1) == (null, null) && DockReplacementDecor.ForButton([5], decor, 5) == (null, null));
        Is("line", DockReplacementDecor.LineIsProgress(false, p) && !DockReplacementDecor.LineIsProgress(true, p) && !DockReplacementDecor.LineIsProgress(false, null));
        Is("range", DockReplacementDecor.FromRange(25, 100) == new DockProgress(DockProgressState.Normal, 0.25)
            && DockReplacementDecor.FromRange(150, 100).Value == 1 && DockReplacementDecor.FromRange(0, 0).State == DockProgressState.Indeterminate);
        Is("value only", DockReplacementDecor.Progress(0, 6554, valueRecent: true)?.State == DockProgressState.Normal
            && DockReplacementDecor.Progress(0, 6554) is null && DockReplacementDecor.Progress(0, 0, valueRecent: true) is null);
        Is("tbpflag", DockReplacementDecor.Progress(0, 50) is null && Math.Abs(DockReplacementDecor.Progress(2, 32768)!.Value - 0.5) < 0.001
            && DockReplacementDecor.Progress(8, 70000)?.Value == 1 && DockReplacementDecor.Progress(4, 0)?.State == DockProgressState.Error
            && DockReplacementDecor.Progress(1, 0)?.State == DockProgressState.Indeterminate && DockReplacementDecor.Progress(3, 10) is null);
    }
}
