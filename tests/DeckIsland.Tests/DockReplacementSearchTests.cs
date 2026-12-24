using DeckIsland.Core;

// Crest's taskbar/search tests, adapted to DeckIsland's sources.
internal static class DockReplacementSearchTests
{
    private static string En(string zh, string en) => en;

    public static void Run(Action<string, bool> check)
    {
        void Is(string name, bool ok) => check("Dock search: " + name, ok);
        DockSearchHit H(string key, DockHitKind kind, bool weak = false) => new(key, kind, key, new(DockSearchDo.Copy), Weak: weak);

        var windows = new (long, string, string, string)[]
        {
            (1, "Ünterlagen - Notepad", "Notepad", "n.exe"), (2, "Inbox - Mail", "Mail", "m.exe"), (3, "", "Mail", "m.exe"),
            (4, "Draft 1", "Mail", "m.exe"), (5, "Draft 2", "Mail", "m.exe"), (6, "Draft 3", "Mail", "m.exe"), (7, "Draft 4", "Mail", "m.exe"),
        };
        var found = DockReplacementSearch.WindowHits(windows, "unter");
        Is("windows: a title without accents", found.Count == 1 && found[0].Action is { Do: DockSearchDo.Window, Text: "1" });
        var mail = DockReplacementSearch.WindowHits(windows, "mail");
        Is("windows: the app's name, at most 4, none untitled", mail.Count == 4 && mail[0].Key == "window:2" && mail.All(h => h.Key != "window:3"));
        Is("windows: nothing typed", DockReplacementSearch.WindowHits(windows, "  ").Count == 0);
        Is("windows: after apps", DockReplacementSearch.Arrange([.. found, H("a", DockHitKind.App)])[0].Kind == DockHitKind.App);
        var many = Enumerable.Range(0, 8).Select(i => H("a" + i, DockHitKind.App)).Append(H("w", DockHitKind.Web)).Prepend(H("s", DockHitKind.Setting)).Append(H("n", DockHitKind.Answer));
        var arranged = DockReplacementSearch.Arrange(many);
        Is("groups in order, cut", string.Join(",", arranged.Select(h => h.Key)) == "n,a0,a1,a2,a3,a4,s,w");
        Is("first: a sure local row", DockReplacementSearch.FirstSelected([H("x", DockHitKind.Settings), H("a", DockHitKind.App, true), H("f", DockHitKind.File)]) == 2);
        Is("first: a command before the web", DockReplacementSearch.FirstSelected([H("c", DockHitKind.Command), H("w", DockHitKind.Web)]) == 0);
        Is("first: never settings or weak", DockReplacementSearch.FirstSelected([H("x", DockHitKind.Settings), H("s", DockHitKind.Setting, true), H("w", DockHitKind.Web)]) == 2);
        Is("first: none", DockReplacementSearch.FirstSelected([H("x", DockHitKind.Settings)]) == -1);
        Is("keep the picked row", DockReplacementSearch.KeepSelected("w", [H("a", DockHitKind.App), H("w", DockHitKind.Web)]) == 1);
        Is("keep: gone, first again", DockReplacementSearch.KeepSelected("z", [H("w", DockHitKind.Web), H("a", DockHitKind.App)]) == 1);

        Is("path: drive", DockReplacementSearch.WebOrPath("c:", En)!.Action == new DockSearchAction(DockSearchDo.Path, "c:\\"));
        Is("path: slashes", DockReplacementSearch.WebOrPath("C:/Users", En)!.Action.Text == @"C:\Users");
        Is("path: quoted share", DockReplacementSearch.WebOrPath("\"\\\\nas\\x\"", En)!.Action.Text == @"\\nas\x");
        Is("web", DockReplacementSearch.WebOrPath(" cats ", En)!.Action == new DockSearchAction(DockSearchDo.Web, "cats"));
        Is("nothing typed", DockReplacementSearch.WebOrPath("  ", En) is null);

        double? Sum(string s) => DockSmart.Sum(s);
        Is("sum", DockReplacementSearch.Answer("12*8.5", Sum)?.Title == 102.ToString());
        Is("no sum without an operator", DockReplacementSearch.Answer("12", Sum) is null);
        Is("no sum for a date", DockReplacementSearch.Answer("2026-11-26 notes", Sum) is null);

        string Titles(string q) => string.Join("|", DockReplacementSearch.SettingHits(q, En).Select(h => h.Title + (h.Weak ? "?" : "")));
        Is("set height", Titles("height 50") == "Set Height to 50 px");
        Is("height clamped", Titles("height 500") == "Set Height to 64 px");
        Is("height steps and page", Titles("height") == "Increase Height?|Decrease Height?|Open Height in Settings");
        Is("part of a name is weak", Titles("heig 40") == "Set Height to 40 px?");
        Is("bar's name joins", Titles("taskbar height 40") == "Set Height to 40 px");
        Is("bar's name alone finds nothing", Titles("taskbar") == "");
        Is("toggle", Titles("auto-hide") == "Toggle Auto-hide");
        Is("glass options", Titles("glass") == "Glass: Off?|Glass: Glass?|Glass: Liquid Glass +?");
        Is("glass option named", Titles("glass liquid") == "Glass: Liquid Glass +");
        Is("chinese name", DockReplacementSearch.SettingHits("音量 30", En).Single().Action == new DockSearchAction(DockSearchDo.Set, Setting: DockSettingId.Volume, Number: 30));
        Is("volume has no page", Titles("volume") == "Increase Volume?|Decrease Volume?");
        var height = DockReplacementSearch.Settings[0];
        Is("nudge", DockReplacementSearch.Nudged(height, 44, 1) == 46 && DockReplacementSearch.Nudged(height, 64, 1) == 64);

        var files = DockReplacementSearch.FileHits([("old report.txt", @"C:\a\old report.txt", false), ("Report", @"C:\b\Report", true)], "rep");
        Is("files: names starting first", files[0].Title == "Report" && files[0].Subtitle == @"C:\b" && files[0].Alt!.Do == DockSearchDo.Reveal);

        var widgets = DockReplacementSearch.WidgetHits("wea", [("weather", "天气", "Weather"), ("clock", "时钟", "Clock")], new HashSet<string> { "weather" }, En);
        Is("widget off the bar", widgets.Single().Action == new DockSearchAction(DockSearchDo.Widget, "weather", Number: 0));
        Is("widget by chinese", DockReplacementSearch.WidgetHits("时钟", [("clock", "时钟", "Clock")], new HashSet<string>(), En).Single().Action.Number == 1);
        (string, string)[] apps = [("Visual Studio Code", "c.lnk"), ("Notepad", "n.lnk"), ("Microsoft Edge", "e.lnk"), ("Snipping Tool", "s.lnk")];
        Is("apps: start, word, initials", string.Join(",", DockReplacementSearch.AppHits(apps, "vsc", _ => false, En).Select(h => h.Title)) == "Visual Studio Code"
            && DockReplacementSearch.AppHits(apps, "edge", _ => false, En).Single().Title == "Microsoft Edge"
            && DockReplacementSearch.AppHits(apps, "no", _ => false, En).First().Title == "Notepad");
        Is("apps: switch to an open one", DockReplacementSearch.AppHits(apps, "note", p => p == "n.lnk", En).Single().Subtitle == "Switch to");
        Is("apps: nothing typed", DockReplacementSearch.AppHits(apps, " ", _ => true, En).Count == 0);
        Is("fold", DockReplacementSearch.Fold("Höhe") == "hohe");

        var recent = DockReplacementSearch.Remember([new("a"), new("B")], " b ");
        Is("recent: on top, once", string.Join(",", recent.Select(r => r.Text)) == "b,a");
        Is("recent: blank changes nothing", DockReplacementSearch.Remember(recent, " ").Count == 2);
        Is("recent: cut", DockReplacementSearch.Remember(Enumerable.Range(0, 9).Select(i => new DockSearchRecent("t" + i)).ToList(), "x").Count == DockReplacementSearch.RecentMax);
        Is("recent: read", DockReplacementSearch.ReadRecent("[{\"Text\":\"a\"}]").Single().Text == "a" && DockReplacementSearch.ReadRecent("nope").Count == 0 && DockReplacementSearch.ReadRecent(null).Count == 0);
    }
}
