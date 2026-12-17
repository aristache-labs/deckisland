using DeckIsland.Core;

// Crest's model.test.ts cases for previews and the Shift menus.
internal static class DockReplacementPreviewsTests
{
    public static void Run(Action<string, bool> check)
    {
        void Is(string name, bool ok) => check("Dock previews: " + name, ok);
        Is("one window 192x120", DockReplacementPreviews.Layout(1, 1920) == new DockPreviewLayout(false, 192, 120));
        Is("eight windows 192x120", DockReplacementPreviews.Layout(8, 1920) == new DockPreviewLayout(false, 192, 120));
        Is("narrower", DockReplacementPreviews.Layout(3, 640) == new DockPreviewLayout(false, 190, 119));
        Is("too many: list", DockReplacementPreviews.Layout(10, 1280).List);
        Is("none: list", DockReplacementPreviews.Layout(0, 1920).List);
        Is("all failed: list", DockReplacementPreviews.FallsBack([false, false, false], 3));
        Is("one window: tiles", !DockReplacementPreviews.FallsBack([false], 1));
        Is("partial: tiles", !DockReplacementPreviews.FallsBack([true, false, false], 3));
        Is("no answers: tiles", !DockReplacementPreviews.FallsBack([], 3));
        var b = new DockWindowState(false, false, true, true, true);
        string On(DockWindowState? s) => string.Join(",", DockReplacementPreviews.WindowMenu(s).Where(r => r.Enabled).Select(r => r.Entry));
        Is("menu normal", On(b) == "Move,Size,Minimize,Maximize,Close");
        Is("menu minimized", On(b with { Minimized = true }) == "Restore,Maximize,Close");
        Is("menu maximized", On(b with { Maximized = true }) == "Restore,Minimize,Close");
        Is("menu fixed", On(b with { CanMinimize = false, CanMaximize = false, CanSize = false }) == "Move,Close");
        Is("menu unread", On(null) == "Close");
        Is("group menu", string.Join(",", DockReplacementPreviews.GroupMenu) == "Cascade,Stack,Side,RestoreAll,MinimizeAll,CloseAll");
        Is("shift menu", DockReplacementPreviews.ShiftMenu(false, 0) == DockShiftMenu.App && DockReplacementPreviews.ShiftMenu(false, 1) == DockShiftMenu.Window
            && DockReplacementPreviews.ShiftMenu(false, 2) == DockShiftMenu.Group && DockReplacementPreviews.ShiftMenu(true, 0) == DockShiftMenu.Folder);
        Is("delays", DockReplacementPreviews.Delay.TotalMilliseconds == 400 && DockReplacementPreviews.Close.TotalMilliseconds == 300);
    }
}
