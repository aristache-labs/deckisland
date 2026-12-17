using DeckIsland.Core;

// Crest's trayModel.test.ts and traywire.rs identity cases.
internal static class DockReplacementTrayTests
{
    public static void Run(Action<string, bool> check)
    {
        void Is(string name, bool ok) => check("Dock tray: " + name, ok);
        static DockTrayIcon I(string id) => new(id, id, id);
        static string Ids(IEnumerable<DockTrayIcon> icons) => string.Join(",", icons.Select(i => i.Key));
        static string L(IEnumerable<string> s) => string.Join(",", s);

        var (v, h) = DockReplacementTray.Split([I("a"), I("b"), I("c")], ["c", "x", "a"]);
        Is("kept order, rest hidden", Ids(v) == "c,a" && Ids(h) == "b");
        var same = DockReplacementTray.Split([new("same", "1", ""), new("same", "2", "")], ["same"]);
        Is("one id, one choice", Ids(same.Visible) == "1,2" && same.Hidden.Count == 0);
        List<DockTrayIcon> four = [I("a"), I("b"), I("c"), I("d")];
        var p = DockReplacementTray.Split(four, ["a"], ["c", "x", "a", "b"]);
        Is("panel order then new", Ids(p.Visible) == "a" && Ids(p.Hidden) == "c,b,d" && Ids(DockReplacementTray.Split(four, [], []).Hidden) == "a,b,c,d");

        Is("promote", L(DockReplacementTray.Promote(["a", "b"], "c", 1)) == "a,c,b" && L(DockReplacementTray.Promote(["a", "b", "c"], "c", 0)) == "c,a,b");
        Is("demote", L(DockReplacementTray.Demote(["a", "b", "c"], "b")) == "a,c" && L(DockReplacementTray.Demote(["a"], "x")) == "a");
        string[] shown = ["a", "x", "b"]; DockTrayIcon[] visible = [I("a"), I("b")];
        Is("shown slot", L(new[] { 0, 1, 2 }.Select(s => DockReplacementTray.ShownSlot(shown, visible, s).ToString())) == "0,2,3");
        Is("promote counts its own place", L(DockReplacementTray.Promote(["a", "b", "c"], "a", 2)) == "b,a,c" && L(DockReplacementTray.Promote(["a", "b", "c"], "a", 1)) == "a,b,c"
            && L(DockReplacementTray.Promote(shown, "a", DockReplacementTray.ShownSlot(shown, visible, 2))) == "x,b,a");
        DockTrayIcon[] hidden = [I("c"), I("b"), I("d")];
        Is("place hidden within", L(DockReplacementTray.PlaceHidden(["c", "x", "b"], [], hidden, "d", 0)) == "d,c,x,b" && L(DockReplacementTray.PlaceHidden(["c", "x", "b"], [], hidden, "c", 2)) == "x,b,c,d");
        Is("place hidden from bar", L(DockReplacementTray.PlaceHidden(["a", "c", "x", "b"], ["a"], hidden, "a", 1)) == "c,x,a,b,d" && L(DockReplacementTray.PlaceHidden([], ["a"], [], "a", 0)) == "a");

        Is("id guid", DockReplacementTray.Id(new Guid("1234abcd-5678-9abc-def0-010203040506"), "x", 1) == "{1234abcd-5678-9abc-def0-010203040506}");
        Is("id path", DockReplacementTray.Id(Guid.Empty, @"C:\A\B.EXE", 3) == @"c:\a\b.exe:3");
        Is("id versions", DockReplacementTray.Id(Guid.Empty, @"C:\Users\Zoë\AppData\Local\Discord\app-1.0.9175\Discord.exe", 1) == @"c:\users\zoë\appdata\local\discord\app-*\discord.exe:1"
            && DockReplacementTray.Id(Guid.Empty, @"C:\Program Files\WindowsApps\MSTeams_24295.605.3225.8804_x64__8wekyb3d8bbwe\ms-teams.exe", 1) == @"c:\program files\windowsapps\msteams_*_x64__8wekyb3d8bbwe\ms-teams.exe:1"
            && DockReplacementTray.Id(Guid.Empty, @"C:\Apps\Tool\131.0.6778.86\Tool.exe", 1) == @"c:\apps\tool\*\tool.exe:1"
            && DockReplacementTray.Id(Guid.Empty, @"C:\Program Files (x86)\Steam 2\v8\app-1.2.exe", 1) == @"c:\program files (x86)\steam 2\v8\app-1.2.exe:1");
        Is("icon size", DockReplacementTray.IconSize(24) == 16 && DockReplacementTray.IconSize(32) == 21 && DockReplacementTray.IconSize(36) == 24);
        Is("windows own icons", DockReplacementTray.WindowsOwn(new Guid("7820ae73-23e3-4229-82c1-e41cb67d5b9c")) && DockReplacementTray.WindowsOwn(new Guid("7820ae75-23e3-4229-82c1-e41cb67d5b9c"))
            && !DockReplacementTray.WindowsOwn(new Guid("7820ae76-23e3-4229-82c1-e41cb67d5b9c")) && !DockReplacementTray.WindowsOwn(new Guid("7820ae74-23e3-4229-82c1-e41cb67d5b9d")));
    }
}
