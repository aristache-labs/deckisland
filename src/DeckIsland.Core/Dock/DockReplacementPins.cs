namespace DeckIsland.Core;

// Settings → Dock → Apps and windows: the pinned apps in the bar's order, after Crest's TaskbarApps. Until a list of its own is saved,
// the bar uses the Windows taskbar's pins; the first edit saves that list as its own. Every edit returns a new list.
public static class DockReplacementPins
{
    public static IReadOnlyList<DockPin> Shown(DockReplacementSettings settings) => settings.Pins ?? settings.WindowsPins ?? [];

    public static List<DockPin> Remove(IReadOnlyList<DockPin> pins, DockPin pin) => [.. pins.Where(p => p != pin)];

    // Up (-1) and Down (1); the same order at either end.
    public static List<DockPin> Step(IReadOnlyList<DockPin> pins, DockPin pin, int by)
    {
        int i = IndexOf(pins, pin), to = i + by;
        if (i < 0 || to < 0 || to >= pins.Count) return [.. pins];
        var next = pins.ToList();
        (next[i], next[to]) = (next[to], next[i]);
        return next;
    }

    // `pin` before `before` (last with null), for drag and drop.
    public static List<DockPin> MoveBefore(IReadOnlyList<DockPin> pins, DockPin pin, DockPin? before)
    {
        if (pin == before || IndexOf(pins, pin) < 0) return [.. pins];
        var next = pins.Where(p => p != pin).ToList();
        int at = before is null ? next.Count : next.IndexOf(before);
        next.Insert(at < 0 ? next.Count : at, pin);
        return next;
    }

    private static int IndexOf(IReadOnlyList<DockPin> pins, DockPin pin)
    {
        for (int i = 0; i < pins.Count; i++) if (pins[i] == pin) return i;
        return -1;
    }
}
