using DeckIsland.Core;

// Crest's look.test.ts (magnify), model.test.ts (keys) and folderModel.test.ts (pinOver) cases, and the genie's ends.
internal static class DockReplacementMotionTests
{
    public static void Run(Action<string, bool> check)
    {
        void Is(string name, bool ok) => check("Dock motion: " + name, ok);
        bool Near(double a, double b) => Math.Abs(a - b) < 0.001;
        Is("magnify under", DockReplacementMotion.Scale(0, 42) == 1.5);
        Is("magnify one away", Near(DockReplacementMotion.Scale(42, 42), 1.327) && Near(DockReplacementMotion.Scale(-42, 42), 1.327));
        Is("magnify size and reach", DockReplacementMotion.Scale(0, 42, 200) == 2 && DockReplacementMotion.Scale(84, 42, 150, 1) == 1
            && DockReplacementMotion.Scale(84, 42, 150, 4) > 1.2 && DockReplacementMotion.Scale(0, 42, 999) == 2);
        Is("magnify two away", Near(DockReplacementMotion.Scale(84, 42), 1.048));
        Is("magnify far", DockReplacementMotion.Scale(105, 42) == 1 && DockReplacementMotion.Scale(400, 42) == 1 && DockReplacementMotion.Scale(double.PositiveInfinity, 42) == 1 && DockReplacementMotion.Scale(double.NaN, 42) == 1);

        var w = new DockWindowInfo(2, "a", "a.exe", "", false, 0);
        DockApp none = new("p", "P", true, "p.lnk", [], false), many = new("a", "A", false, "a.exe", [w, w with { Handle = 3 }], false);
        Is("key: no button", DockReplacementMotion.NumberKey(null, DockKeyMods.Plain, 0).Action == DockKeyAction.None);
        Is("key: plain clicks", DockReplacementMotion.NumberKey(many, DockKeyMods.Plain, 0).Action == DockKeyAction.Click);
        Is("key: shift new", DockReplacementMotion.NumberKey(many, DockKeyMods.Shift, 0).Action == DockKeyAction.NewInstance);
        Is("key: ctrl+shift admin", DockReplacementMotion.NumberKey(many, DockKeyMods.CtrlShift, 0).Action == DockKeyAction.NewInstanceAdmin);
        Is("key: ctrl next window", DockReplacementMotion.NumberKey(many, DockKeyMods.Ctrl, 2) == (DockKeyAction.Activate, 3));
        Is("key: ctrl round", DockReplacementMotion.NumberKey(many, DockKeyMods.Ctrl, 3) == (DockKeyAction.Activate, 2));
        Is("key: ctrl none in front: first", DockReplacementMotion.NumberKey(many, DockKeyMods.Ctrl, 99) == (DockKeyAction.Activate, 2));
        Is("key: ctrl no windows clicks", DockReplacementMotion.NumberKey(none, DockKeyMods.Ctrl, 0).Action == DockKeyAction.Click);
        Is("key: alt menu", DockReplacementMotion.NumberKey(many, DockKeyMods.Alt, 0).Action == DockKeyAction.Menu);

        Is("cycle", DockReplacementMotion.CycleKey(-1, 3, 1) == 0 && DockReplacementMotion.CycleKey(-1, 3, -1) == 2 && DockReplacementMotion.CycleKey(2, 3, 1) == 0 && DockReplacementMotion.CycleKey(0, 3, -1) == 2);
        Is("arrows", DockReplacementMotion.BarArrow("Right", 1, 3) == 2 && DockReplacementMotion.BarArrow("Down", 1, 3) == 2 && DockReplacementMotion.BarArrow("Left", 1, 3) == 0
            && DockReplacementMotion.BarArrow("Left", 0, 3) == 0 && DockReplacementMotion.BarArrow("End", 0, 3) == 2 && DockReplacementMotion.BarArrow("Home", 2, 3) == 0
            && DockReplacementMotion.BarArrow("A", 0, 3) is null && DockReplacementMotion.BarArrow("Right", 0, 0) is null);

        (string, double, double)[] slots = [("a", 100, 40), ("folder:f", 146, 40), ("c", 192, 40)];
        Is("over middle half", DockReplacementMotion.PinOver(slots, "c", 120) == "a" && DockReplacementMotion.PinOver(slots, "c", 110) == "a" && DockReplacementMotion.PinOver(slots, "c", 130) == "a");
        Is("edges are for the line", DockReplacementMotion.PinOver(slots, "c", 109) is null && DockReplacementMotion.PinOver(slots, "c", 131) is null);
        Is("over a folder, never itself, folder dragged none", DockReplacementMotion.PinOver(slots, "a", 166) == "folder:f" && DockReplacementMotion.PinOver(slots, "a", 120) is null
            && DockReplacementMotion.PinOver(slots, "folder:f", 120) is null);

        var win = (0.0, 0.0, 800.0, 600.0); var btn = (380.0, 1040.0, 420.0, 1080.0);
        Is("genie starts as the window", DockReplacementMotion.Genie(0, 0, win, btn) == (0, 800, 0) && DockReplacementMotion.Genie(0, 1, win, btn) == (0, 800, 600));
        Is("genie ends in the button", DockReplacementMotion.Genie(1, 0, win, btn) == (380, 420, 1040) && DockReplacementMotion.Genie(1, 1, win, btn) == (380, 420, 1080));
        var mid = (DockReplacementMotion.Genie(0.4, 1, win, btn), DockReplacementMotion.Genie(0.4, 0, win, btn));
        Is("genie: the edge by the bar narrows first", mid.Item1.Right - mid.Item1.Left < mid.Item2.Right - mid.Item2.Left);
        Is("genie fade", DockReplacementMotion.GenieOpacity(0.5) == 1 && Near(DockReplacementMotion.GenieOpacity(1), 0.6));
        double Sp(double s, double v, double b) => DockReplacementMotion.Spring(s, v, b);
        Is("spring starts at 0 and rests at 1", Sp(0, 0.42, 0.24) == 0 && Math.Abs(Sp(DockReplacementMotion.SpringTime(0.42).TotalSeconds, 0.42, 0.24) - 1) < 0.001
            && Math.Abs(Sp(DockReplacementMotion.SpringTime(0.24).TotalSeconds, 0.24, 0) - 1) < 0.001);
        var path = Enumerable.Range(1, 60).Select(i => i / 60.0 * 0.63).ToList();
        Is("a bouncing spring passes its end, a bounceless one does not", path.Max(s => Sp(s, 0.42, 0.24)) > 1.01 && path.Max(s => Sp(s, 0.42, 0)) <= 1);
        double x = 1, v = 0; int frames = 0;
        while (!DockReplacementMotion.SpringStep(ref x, ref v, 1.5, 1 / 60.0, 0.24, 0.12) && frames < 600) frames++;
        Is("a following spring comes to rest on its target", x == 1.5 && v == 0 && frames is > 5 and < 60);
        Is("times", DockReplacementMotion.GenieTime.TotalMilliseconds == 420 && DockReplacementMotion.FolderRest.TotalMilliseconds == 500);
    }
}
