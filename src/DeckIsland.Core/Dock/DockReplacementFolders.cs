namespace DeckIsland.Core;

/// <summary>The pinned apps and their folders, as the bar keeps them.</summary>
public sealed record DockPinSet(List<DockPin> Pinned, List<DockAppFolder> Folders);

// Folders of pinned apps, after Crest's folderModel.ts: the saved shape's repair and every write to it. A folder names some pinned
// apps by path; the writes work on the bar's places (each pin outside a folder, each folder at its first app's place) and write the
// pins back with each folder's apps together at its place, in its order. Each returns the same object when nothing changes.
public static class DockReplacementFolders
{
    public const int NameMax = 40;
    public const string KeyPrefix = "folder:";
    public static string Key(string id) => KeyPrefix + id;

    /// <summary>Saved folders as valid ones: unique ids; names trimmed and cut; apps only pinned ones, once, each in the first folder
    /// naming it; a folder without apps goes, one with a single app stays.</summary>
    public static List<DockAppFolder> Normalize(IEnumerable<DockAppFolder?>? saved, IReadOnlyList<DockPin>? pinned)
    {
        if (saved is null || pinned is null) return [];
        var pins = pinned.Select(p => p.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var ids = new HashSet<string>(); var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<DockAppFolder>();
        foreach (var f in saved)
        {
            if (f is null || string.IsNullOrEmpty(f.Id) || !ids.Add(f.Id)) continue;
            var apps = (f.Apps ?? []).Where(a => a is not null && pins.Contains(a) && taken.Add(a)).ToList();
            if (apps.Count == 0) continue;
            result.Add(new DockAppFolder(f.Id, Cut(f.Name ?? ""), apps));
        }
        return result;
    }

    private static string Cut(string name) { var v = name.Trim(); return v.Length > NameMax ? v[..NameMax] : v; }

    /// <summary>A new folder's name: label(1), else label(2), label(3)…, the first no folder is called; an unnamed one counts as label(1).</summary>
    public static string NextName(IEnumerable<DockAppFolder> folders, Func<int, string> label)
    {
        var taken = folders.Select(f => f.Name.Length > 0 ? f.Name : label(1)).ToHashSet();
        int n = 1;
        while (taken.Contains(label(n))) n++;
        return label(n);
    }

    /// <summary>The mini icons of a folder's button <paramref name="size"/> wide: two by two, <c>Pad</c> round and between them.</summary>
    public static (int Mini, int Pad) Grid(int size)
    {
        int pad = Math.Max(1, (int)Math.Round(size / 16.0, MidpointRounding.AwayFromZero));
        return ((size - 3 * pad) / 2, pad);
    }

    // A place: a pin's path, or a folder (by reference, so writes to its copy show).
    private sealed class Place(string? pin, DockAppFolder? folder)
    {
        public string? Pin = pin;
        public DockAppFolder? Folder = folder;
        public List<string> Apps = folder is null ? [] : [.. folder.Apps];
        public string KeyOf => Pin ?? Key(Folder!.Id);
    }

    private static List<Place> PlacesOf(DockPinSet p)
    {
        var of = new Dictionary<string, DockAppFolder>(StringComparer.OrdinalIgnoreCase);
        foreach (var f in p.Folders) foreach (var a in f.Apps) of.TryAdd(a, f);
        var seen = new HashSet<DockAppFolder>(ReferenceEqualityComparer.Instance);
        var result = new List<Place>();
        foreach (var pin in p.Pinned)
        {
            if (!of.TryGetValue(pin.Path, out var folder)) result.Add(new Place(pin.Path, null));
            else if (seen.Add(folder)) result.Add(new Place(null, folder));
        }
        return result;
    }

    private static DockPinSet Write(DockPinSet p, List<Place> places, params DockAppFolder[] added)
    {
        var byPath = p.Pinned.GroupBy(x => x.Path, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
        var pinned = places.SelectMany(s => s.Pin is { } pin ? [pin] : s.Apps).Where(byPath.ContainsKey).Select(a => byPath[a]).ToList();
        var kept = places.Where(s => s.Folder is not null && s.Apps.Count > 0).ToDictionary(s => s.Folder!.Id, s => s.Folder! with { Apps = s.Apps });
        var folders = p.Folders.Concat(added).Where(f => kept.ContainsKey(f.Id)).Select(f => kept[f.Id]).ToList();
        return new DockPinSet(pinned, folders);
    }

    private static int PlaceOf(List<Place> places, string key) =>
        places.FindIndex(s => s.KeyOf == key || s.Folder is not null && s.Apps.Contains(key, StringComparer.OrdinalIgnoreCase));

    private static List<Place> Without(List<Place> places, string pin) => places
        .Where(s => !string.Equals(s.Pin, pin, StringComparison.OrdinalIgnoreCase))
        .Select(s => s.Folder is null ? s : new Place(null, s.Folder) { Apps = s.Apps.Where(a => !string.Equals(a, pin, StringComparison.OrdinalIgnoreCase)).ToList() })
        .ToList();

    /// <summary>A folder of <paramref name="pin"/> alone at its place (from another folder, right after that one).</summary>
    public static DockPinSet NewFolder(DockPinSet p, string pin, string id, string name)
    {
        var outOf = TakeOut(p, pin);
        var places = PlacesOf(outOf);
        int at = places.FindIndex(s => s.Pin == pin);
        if (at < 0) return p;
        var folder = new DockAppFolder(id, name, [pin]);
        places[at] = new Place(null, folder);
        return Write(outOf, places, folder);
    }

    /// <summary><paramref name="pin"/> held on <paramref name="target"/>: into that folder at its end, or a new folder of the two at the target's place.</summary>
    public static DockPinSet IntoFolder(DockPinSet p, string pin, string target, string id, string name)
    {
        var places = PlacesOf(p);
        int from = PlaceOf(places, pin), to = PlaceOf(places, target);
        if (from < 0 || to < 0 || from == to) return p;
        var next = Without(places, pin);
        int i = next.FindIndex(s => s.KeyOf == places[to].KeyOf);
        var there = next[i];
        if (there.Pin is { } other)
        {
            var folder = new DockAppFolder(id, name, [other, pin]);
            next[i] = new Place(null, folder);
            return Write(p, next, folder);
        }
        there.Apps.Add(pin);
        return Write(p, next);
    }

    /// <summary><paramref name="pin"/> out of its folder: before <paramref name="before"/> (null: the end), else right after its folder.</summary>
    public static DockPinSet TakeOut(DockPinSet p, string pin, string? before = null, bool toEnd = false)
    {
        var places = PlacesOf(p);
        int from = places.FindIndex(s => s.Folder is not null && s.Apps.Contains(pin, StringComparer.OrdinalIgnoreCase));
        int at = toEnd ? places.Count : before is null ? from + 1 : PlaceOf(places, before);
        if (from < 0 || at < 0) return p;
        var next = Without(places, pin);
        next.Insert(at, new Place(pin, null));
        return Write(p, next);
    }

    /// <summary><paramref name="pin"/> before the app at <paramref name="at"/> inside its folder; the pins stay as they are.</summary>
    public static DockPinSet MoveInFolder(DockPinSet p, string pin, int at)
    {
        var folder = p.Folders.FirstOrDefault(f => f.Apps.Contains(pin, StringComparer.OrdinalIgnoreCase));
        int from = folder?.Apps.FindIndex(a => string.Equals(a, pin, StringComparison.OrdinalIgnoreCase)) ?? -1;
        if (folder is null || at == from || at == from + 1) return p;
        var apps = folder.Apps.Where(a => !string.Equals(a, pin, StringComparison.OrdinalIgnoreCase)).ToList();
        apps.Insert(at > from ? at - 1 : at, pin);
        return p with { Folders = p.Folders.Select(f => ReferenceEquals(f, folder) ? f with { Apps = apps } : f).ToList() };
    }

    /// <summary>A drop on the bar before <paramref name="before"/> (null: the end): a folder moves as a block, an app in a folder comes out, any other app moves.</summary>
    public static DockPinSet DropOnBar(DockPinSet p, string id, string? before)
    {
        var places = PlacesOf(p);
        if (places.Any(s => s.Folder is not null && s.Apps.Contains(id, StringComparer.OrdinalIgnoreCase))) return TakeOut(p, id, before, before is null);
        int from = places.FindIndex(s => s.KeyOf == id);
        int at = before is null ? places.Count : PlaceOf(places, before);
        if (from < 0 || at < 0 || at == from || at == from + 1) return p;
        var moved = places[from];
        var next = places.Where((_, i) => i != from).ToList();
        next.Insert(at > from ? at - 1 : at, moved);
        return Write(p, next);
    }

    /// <summary>The folder's apps back on the bar at its place, in its order; the folder gone.</summary>
    public static DockPinSet Ungroup(DockPinSet p, string folder)
    {
        var places = PlacesOf(p);
        int at = places.FindIndex(s => s.Folder?.Id == folder);
        if (at < 0) return p;
        var next = new List<Place>(places);
        next.RemoveAt(at);
        next.InsertRange(at, places[at].Apps.Select(a => new Place(a, null)));
        return Write(p, next);
    }

    /// <summary>Folder <paramref name="id"/> renamed, trimmed and cut; the same list when that changes nothing.</summary>
    public static List<DockAppFolder> Rename(List<DockAppFolder> folders, string id, string name)
    {
        var v = Cut(name);
        if (!folders.Any(f => f.Id == id && f.Name != v)) return folders;
        return folders.Select(f => f.Id == id ? f with { Name = v } : f).ToList();
    }
}
