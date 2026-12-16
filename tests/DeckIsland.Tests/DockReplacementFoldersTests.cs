using DeckIsland.Core;

// Crest's folderModel.test.ts, case for case where the model is the same.
internal static class DockReplacementFoldersTests
{
    private static DockPinSet Pins(string[] ids, params DockAppFolder[] folders) => new(ids.Select(i => new DockPin(i, i.ToUpperInvariant())).ToList(), [.. folders]);
    private static DockAppFolder F(string id, string name, params string[] apps) => new(id, name, [.. apps]);
    private static string Ids(DockPinSet p) => string.Join(",", p.Pinned.Select(x => x.Path));
    private static string Folders(DockPinSet p) => string.Join(";", p.Folders.Select(f => $"{f.Id}:{f.Name}:{string.Join(",", f.Apps)}"));

    public static void Run(Action<string, bool> check)
    {
        void Is(string name, bool ok) => check("Dock folders: " + name, ok);
        var K = DockReplacementFolders.Key;

        Is("nothing from nothing", DockReplacementFolders.Normalize(null, []).Count == 0 && DockReplacementFolders.Normalize([F("f", "F", "a")], null).Count == 0);
        var norm = DockReplacementFolders.Normalize([F("f", " F ", "a", "x", "a"), F("f", "dup", "b"), F("g", "G", "a", "b"), F("h", "H", "x"), F("", "E", "b")],
            [new("a", "A"), new("b", "B")]);
        Is("only pinned apps, once, first folder; empty and repeated go", norm.Count == 2 && norm[0].Name == "F" && string.Join(",", norm[0].Apps) == "a" && string.Join(",", norm[1].Apps) == "b");

        string Label(int n) => n == 1 ? "Folder" : $"Folder {n}";
        Is("names: Folder", DockReplacementFolders.NextName([], Label) == "Folder");
        Is("names: Folder 2", DockReplacementFolders.NextName([F("f", "Folder", "a")], Label) == "Folder 2");
        Is("names: unnamed counts", DockReplacementFolders.NextName([F("f", "", "a"), F("g", "Folder 2", "b")], Label) == "Folder 3");
        Is("names: gap", DockReplacementFolders.NextName([F("f", "Folder 2", "a")], Label) == "Folder");
        Is("grid", string.Join(",", new[] { 16, 20, 24, 40 }.Select(DockReplacementFolders.Grid)) == "(6, 1),(8, 1),(9, 2),(15, 3)");

        var p = Pins(["a", "b", "c"]);
        var n = DockReplacementFolders.NewFolder(p, "b", "f", "F");
        Is("new folder at its place", Ids(n) == "a,b,c" && Folders(n) == "f:F:b");
        var q = Pins(["a", "b", "c", "d"], F("g", "G", "a", "b"));
        var m = DockReplacementFolders.NewFolder(q, "a", "f", "F");
        Is("new folder after the old one", Folders(m) == "g:G:b;f:F:a" && Ids(m) == "b,a,c,d");
        Is("new folder of nothing", ReferenceEquals(DockReplacementFolders.NewFolder(p, "x", "f", "F"), p));

        var p4 = Pins(["a", "b", "c", "d"]);
        var into = DockReplacementFolders.IntoFolder(p4, "d", "b", "f", "F");
        Is("held on another", Folders(into) == "f:F:b,d" && Ids(into) == "a,b,d,c");
        var before = DockReplacementFolders.IntoFolder(p4, "a", "c", "f", "F");
        Is("held from before", Ids(before) == "b,c,a,d" && Folders(before) == "f:F:c,a");
        var m2 = DockReplacementFolders.IntoFolder(into, "a", K("f"), "x", "X");
        Is("held on a folder", Folders(m2) == "f:F:b,d,a" && Ids(m2) == "b,d,a,c");
        var q2 = Pins(["a", "b", "c"], F("g", "G", "a"), F("h", "H", "b"));
        var r = DockReplacementFolders.IntoFolder(q2, "a", K("h"), "x", "X");
        Is("from another folder", Folders(r) == "h:H:b,a" && Ids(r) == "b,a,c");
        Is("into: same object", ReferenceEquals(DockReplacementFolders.IntoFolder(p4, "b", "b", "f", "F"), p4)
            && ReferenceEquals(DockReplacementFolders.IntoFolder(m2, "a", K("f"), "x", "X"), m2)
            && ReferenceEquals(DockReplacementFolders.IntoFolder(p4, "a", K("nope"), "x", "X"), p4)
            && ReferenceEquals(DockReplacementFolders.IntoFolder(p4, "a", "nope", "x", "X"), p4));

        var t = Pins(["a", "b", "c", "d"], F("f", "F", "a", "b"));
        var out1 = DockReplacementFolders.TakeOut(t, "a");
        Is("take out after folder", Folders(out1) == "f:F:b" && Ids(out1) == "b,a,c,d");
        Is("take out before d", Ids(DockReplacementFolders.TakeOut(t, "b", "d")) == "a,c,b,d");
        Is("take out to end", Ids(DockReplacementFolders.TakeOut(t, "b", toEnd: true)) == "a,c,d,b");
        var tg = Pins(["a", "b", "c", "d"], F("f", "F", "a", "b"), F("g", "G", "d"));
        Is("take out before folder", Ids(DockReplacementFolders.TakeOut(tg, "a", K("g"))) == "b,c,a,d");
        var last = DockReplacementFolders.TakeOut(out1, "b");
        Is("last out: folder goes", Folders(last) == "" && Ids(last) == "b,a,c,d");
        Is("take out: same object", ReferenceEquals(DockReplacementFolders.TakeOut(t, "c"), t) && ReferenceEquals(DockReplacementFolders.TakeOut(t, "a", "nope"), t));

        var mi = Pins(["x", "a", "b", "c"], F("f", "F", "a", "b", "c"));
        Is("move in folder", string.Join(",", DockReplacementFolders.MoveInFolder(mi, "c", 0).Folders[0].Apps) == "c,a,b"
            && string.Join(",", DockReplacementFolders.MoveInFolder(mi, "a", 3).Folders[0].Apps) == "b,c,a"
            && string.Join(",", DockReplacementFolders.MoveInFolder(mi, "a", 2).Folders[0].Apps) == "b,a,c");
        Is("move in folder keeps pins", ReferenceEquals(DockReplacementFolders.MoveInFolder(mi, "c", 0).Pinned, mi.Pinned));
        Is("move in folder: same object", ReferenceEquals(DockReplacementFolders.MoveInFolder(mi, "b", 1), mi)
            && ReferenceEquals(DockReplacementFolders.MoveInFolder(mi, "b", 2), mi) && ReferenceEquals(DockReplacementFolders.MoveInFolder(mi, "x", 0), mi));

        var d = Pins(["a", "b", "c", "d"], F("f", "F", "b", "a"));
        var dn = DockReplacementFolders.DropOnBar(d, K("f"), null);
        Is("drop folder at end", Ids(dn) == "c,d,b,a" && Folders(dn) == Folders(d));
        Is("drop folder before d", Ids(DockReplacementFolders.DropOnBar(d, K("f"), "d")) == "c,b,a,d");
        var dm = DockReplacementFolders.DropOnBar(d, "a", "d");
        Is("drop takes out", Folders(dm) == "f:F:b" && Ids(dm) == "b,c,a,d");
        Is("drop before folder", Ids(DockReplacementFolders.DropOnBar(d, "d", K("f"))) == "d,b,a,c");
        Is("drop: same object", ReferenceEquals(DockReplacementFolders.DropOnBar(d, K("f"), "c"), d) && ReferenceEquals(DockReplacementFolders.DropOnBar(d, "c", "d"), d)
            && ReferenceEquals(DockReplacementFolders.DropOnBar(d, "x", "d"), d) && ReferenceEquals(DockReplacementFolders.DropOnBar(d, "c", "x"), d));
        var flat = Pins(["a", "b", "c"]);
        Is("drop flat", Ids(DockReplacementFolders.DropOnBar(flat, "c", "a")) == "c,a,b" && Ids(DockReplacementFolders.DropOnBar(flat, "a", "c")) == "b,a,c"
            && Ids(DockReplacementFolders.DropOnBar(flat, "a", null)) == "b,c,a");

        var u = Pins(["x", "a", "b", "c"], F("f", "F", "b", "a"), F("g", "G", "c"));
        var un = DockReplacementFolders.Ungroup(u, "f");
        Is("ungroup", Ids(un) == "x,b,a,c" && Folders(un) == "g:G:c" && ReferenceEquals(DockReplacementFolders.Ungroup(u, "nope"), u));

        List<DockAppFolder> folders = [F("f", "F", "a")];
        Is("rename trims", DockReplacementFolders.Rename(folders, "f", "  Work  ")[0].Name == "Work");
        Is("rename cuts", DockReplacementFolders.Rename(folders, "f", new string('x', 50))[0].Name.Length == DockReplacementFolders.NameMax);
        Is("rename: same list", ReferenceEquals(DockReplacementFolders.Rename(folders, "f", " F "), folders) && ReferenceEquals(DockReplacementFolders.Rename(folders, "g", "G"), folders));
    }
}
