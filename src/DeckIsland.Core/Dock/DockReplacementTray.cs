using System.Text;

namespace DeckIsland.Core;

/// <summary>A tray icon as the bar sees it: <c>Id</c> names it across restarts (two instances of a program share it), <c>Key</c> tells it apart while it lives.</summary>
public sealed record DockTrayIcon(string Id, string Key, string Tip);

// The notification area (Step 19), after Crest's trayModel.ts and traywire.rs identity: which icons the bar keeps beside its ^ button,
// which wait in the panel behind it, and how a drag changes that. Pure.
public static class DockReplacementTray
{
    /// <summary>Whether a 32-bit picture is the shell's stand-in for a program with no large icon: a faint outline along its edges,
    /// empty inside it, the small picture in the middle.</summary>
    public static bool IsFramed(byte[] bgra, int width, int height)
    {
        if (width < 12 || height < 12 || bgra.Length < width * height * 4) return false;
        int Alpha(int x, int y) => bgra[(y * width + x) * 4 + 3];
        // From the middle of each edge inwards: faint at the edge, then nothing within a few pixels.
        bool Side(Func<int, int> at) => at(0) is > 0 and < 128 && (at(1) < 16 || at(4) == 0);
        return Side(i => Alpha(i, height / 2)) && Side(i => Alpha(width - 1 - i, height / 2))
            && Side(i => Alpha(width / 2, i)) && Side(i => Alpha(width / 2, height - 1 - i));
    }

    /// <summary>A tray icon's size beside apps' icons of <paramref name="size"/>: Windows' 16 to 24.</summary>
    public static int IconSize(int size) => (int)Math.Round(size * 2 / 3.0, MidpointRounding.AwayFromZero);

    /// <summary>The icon's id across restarts: its GUID, else its program's path (lower case, version folders as *) and its number.</summary>
    public static string Id(Guid guid, string? exe, uint uid)
    {
        if (guid != Guid.Empty) return guid.ToString("B");
        var path = (exe ?? "").ToLowerInvariant();
        int cut = path.LastIndexOfAny(['\\', '/']) + 1;
        return Unversioned(path[..cut]) + path[cut..] + ":" + uid;
    }

    // A folder named for a version (app-1.0.9175) is the same folder after an update: dotted numbers become *.
    private static string Unversioned(string path)
    {
        var o = new StringBuilder();
        for (int i = 0; i < path.Length;)
        {
            if (!char.IsAsciiDigit(path[i])) { o.Append(path[i++]); continue; }
            int start = i;
            while (i < path.Length && char.IsAsciiDigit(path[i])) i++;
            while (i + 1 < path.Length && path[i] == '.' && char.IsAsciiDigit(path[i + 1]))
                for (i++; i < path.Length && char.IsAsciiDigit(path[i]); i++) { }
            var run = path[start..i];
            o.Append(run.Contains('.') ? "*" : run);
        }
        return o.ToString();
    }

    /// <summary>The icons whose id is in <paramref name="shown"/>, in its order, and the rest: those in <paramref name="hiddenOrder"/> first in its order, then the others as they come.</summary>
    public static (List<DockTrayIcon> Visible, List<DockTrayIcon> Hidden) Split(IReadOnlyList<DockTrayIcon> icons, IReadOnlyList<string> shown, IReadOnlyList<string>? hiddenOrder = null)
    {
        var ids = shown.ToHashSet();
        var rest = icons.Where(i => !ids.Contains(i.Id)).ToList();
        var listed = (hiddenOrder ?? []).Distinct().ToList();
        var first = listed.Where(id => !ids.Contains(id)).SelectMany(id => rest.Where(i => i.Id == id));
        return (shown.SelectMany(id => icons.Where(i => i.Id == id)).ToList(), [.. first, .. rest.Where(i => !listed.Contains(i.Id))]);
    }

    /// <summary><paramref name="shown"/> with <paramref name="id"/> at <paramref name="slot"/>; a kept id moves there, counting its own place.</summary>
    public static List<string> Promote(IReadOnlyList<string> shown, string id, int slot)
    {
        int from = shown.ToList().IndexOf(id);
        var next = shown.Where(s => s != id).ToList();
        next.Insert(Math.Clamp(from >= 0 && slot > from ? slot - 1 : slot, 0, next.Count), id);
        return next;
    }

    public static List<string> Demote(IReadOnlyList<string> shown, string id) => shown.Where(s => s != id).ToList();

    /// <summary>The place in <paramref name="shown"/> of the gap before the bar's <paramref name="slot"/>-th icon; the end past the last.</summary>
    public static int ShownSlot(IReadOnlyList<string> shown, IReadOnlyList<DockTrayIcon> visible, int slot) =>
        slot < visible.Count ? shown.ToList().IndexOf(visible[slot].Id) : shown.Count;

    /// <summary><paramref name="hiddenOrder"/> with <paramref name="id"/> at the panel's <paramref name="slot"/>, ids without an icon now kept in their places, none of <paramref name="shown"/>.</summary>
    public static List<string> PlaceHidden(IReadOnlyList<string> hiddenOrder, IReadOnlyList<string> shown, IReadOnlyList<DockTrayIcon> hidden, string id, int slot)
    {
        var order = hiddenOrder.Where(h => !shown.Contains(h)).Concat(hidden.Select(i => i.Id)).Distinct().ToList();
        return Promote(order, id, ShownSlot(order, hidden, slot));
    }

    /// <summary>Windows' own volume, network and power icons (7820AE73..75): some versions still send them to the tray, where a click
    /// reaches nothing, and the bar's status item shows the same.</summary>
    public static bool WindowsOwn(Guid guid)
    {
        var b = guid.ToByteArray();
        uint first = BitConverter.ToUInt32(b, 0);
        return first is >= 0x7820AE73 and <= 0x7820AE75 && guid.ToString("N")[8..] == "23e3422982c1e41cb67d5b9c";
    }
}
