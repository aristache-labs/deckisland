using DeckIsland.Core;

// Crest's panelModel.test.ts and model.test.ts (placeMenu) cases.
internal static class DockReplacementPanelsTests
{
    public static void Run(Action<string, bool> check)
    {
        void Is(string name, bool ok) => check("Dock panels: " + name, ok);
        Is("left centred", DockReplacementPanels.Left(900, 40, 200, 1920) == 820);
        Is("left kept in", DockReplacementPanels.Left(0, 40, 200, 1920) == 8 && DockReplacementPanels.Left(1900, 40, 200, 1920) == 1712);
        Is("left too wide", DockReplacementPanels.Left(100, 40, 3000, 1920) == 8);
        Is("top", DockReplacementPanels.Top(false, 60, 200, 1080) == 820 && DockReplacementPanels.Top(true, 60, 200, 1080) == 60);
        Is("fit", DockReplacementPanels.Fit((640, 284), (1904, 568)) == (640, 284) && DockReplacementPanels.Fit((560, 600), (1350, 512.6)) == (560, 512));
        Is("room", DockReplacementPanels.Room((1920, 1080), 60) == (1904, 1004));

        var item = new DockPanelAnchor(120, 40);
        Is("anchor: same item moved or wider", new[] { new DockPanelAnchor(124, 40), new DockPanelAnchor(100, 40), new DockPanelAnchor(110, 60) }.All(m => DockReplacementPanels.SameAnchor(item, m) && DockReplacementPanels.SameAnchor(m, item)));
        Is("anchor: neighbours are not", new[] { new DockPanelAnchor(160, 40), new DockPanelAnchor(80, 40), new DockPanelAnchor(162, 40), new DockPanelAnchor(0, 100) }.All(o => !DockReplacementPanels.SameAnchor(item, o) && !DockReplacementPanels.SameAnchor(o, item)));
        Is("anchor: zero width is none", !DockReplacementPanels.SameAnchor(item, new(130, 0)) && !DockReplacementPanels.SameAnchor(new(130, 0), new(130, 0)));

        DockPanelAnchor stato = new(1700, 90), batteries = new(1500, 60);
        Is("closes: nothing open", !DockReplacementPanels.Closes(null, "quick", stato));
        Is("closes: same item", DockReplacementPanels.Closes(("quick", stato), "quick", stato) && DockReplacementPanels.Closes(("quick", stato), "quick", new(1690, 104)));
        Is("closes: another item moves it", !DockReplacementPanels.Closes(("quick", stato), "quick", batteries) && !DockReplacementPanels.Closes(("quick", stato), "tray", stato));

        // Screen Time and Day timeline open the same page: any run of clicks between them leaves it open at the last one.
        (string Key, DockPanelAnchor Anchor)? open = null;
        bool stayed = true;
        for (int i = 0; i < 9; i++)
        {
            var at = i % 2 == 0 ? stato : batteries;
            open = DockReplacementPanels.AfterClick(open, "screentime", at);
            stayed &= open == ("screentime", at);
        }
        Is("clicks: switching never closes", stayed);
        Is("clicks: the same item twice closes, again opens", DockReplacementPanels.AfterClick(open, "screentime", stato) is null
            && DockReplacementPanels.AfterClick(null, "screentime", stato) == ("screentime", stato));

        Is("tray size", DockReplacementPanels.TraySize(24, 0) == (226, 66) && DockReplacementPanels.TraySize(24, 1) == (66, 66) && DockReplacementPanels.TraySize(24, 5) == (226, 66)
            && DockReplacementPanels.TraySize(24, 10) == (226, 106) && DockReplacementPanels.TraySize(24, 11) == (266, 106) && DockReplacementPanels.TraySize(16, 40) == (218, 250));
        Is("folder size", DockReplacementPanels.FolderSize(24, 1) == (200, 100) && DockReplacementPanels.FolderSize(24, 3) == (200, 100) && DockReplacementPanels.FolderSize(24, 5) == (224, 100)
            && DockReplacementPanels.FolderSize(24, 12) == (224, 180) && DockReplacementPanels.FolderSize(24, 30) == (224, 220));
        // Over the middle of a 1000 wide screen both sides move; past 8 from a side only the other one does.
        Is("resize width", DockReplacementPanels.WidthAt(700, true, 500, 1000) == 400 && DockReplacementPanels.WidthAt(300, false, 500, 1000) == 400
            && DockReplacementPanels.WidthAt(400, true, 108, 1000) == 392 && DockReplacementPanels.WidthAt(600, false, 892, 1000) == 392);
        Is("resize agrees with placement", new[] { 108.0, 500, 892 }.All(centre => new[] { 150.0, 300, 600, 900 }.All(w =>
        {
            double left = DockReplacementPanels.Left(centre, 0, w, 1000);
            return (left <= 8 || DockReplacementPanels.WidthAt(left, false, centre, 1000) == w) && (left + w >= 992 || DockReplacementPanels.WidthAt(left + w, true, centre, 1000) == w);
        })));
        Is("resize limits", DockReplacementPanels.Sized((100, 5000), (260, 150), (1900, 900)) == (260, 900) && DockReplacementPanels.Sized((500.6, 300), (260, 150), (1900, 900)) == (500, 300)
            && DockReplacementPanels.Sized((500, 300), (640, 300), (600, 200)) == (640, 300));
        Is("folder cols", new[] { 1, 3, 4, 5, 30 }.Select(DockReplacementPanels.FolderCols).SequenceEqual([3, 3, 4, 5, 5]));
        Is("widgets one row", DockReplacementPanels.WidgetsSize([64, 40], 44, 6) == (134, 68));
        Is("widgets wrap", DockReplacementPanels.WidgetsSize([176, 176, 176], 44, 6) == (382, 118) && DockReplacementPanels.Rows([176, 176, 176], 6).SequenceEqual([0, 0, 1]));
        Is("widgets four rows", DockReplacementPanels.WidgetsSize(Enumerable.Repeat(176.0, 10).ToList(), 64, 2) == (378, 286));
    }
}
