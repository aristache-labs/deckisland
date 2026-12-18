namespace DeckIsland.Core;

/// <summary>Explorer progress owned by one active Dock tray lifetime.</summary>
public sealed class DockExplorerProgress
{
    public long Generation { get; private set; }
    public IReadOnlyDictionary<long, DockProgress> Current { get; private set; } = new Dictionary<long, DockProgress>();

    public bool Stop()
    {
        Generation++;
        if (Current.Count == 0) return false;
        Current = new Dictionary<long, DockProgress>();
        return true;
    }

    public bool Complete(long generation, Dictionary<long, DockProgress> progress)
    {
        if (generation != Generation) return false;
        if (progress.Count == Current.Count && progress.All(entry => Current.GetValueOrDefault(entry.Key) == entry.Value)) return false;
        Current = progress;
        return true;
    }
}
