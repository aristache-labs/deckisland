namespace DeckIsland.Core;

// What a change of Windows' environment variables means for a process that is already running.
public static class EnvironmentChanges
{
    // The variables to set, or to remove (null), when Windows' own go from `before` to `after`. One whose `current` value is not
    // Windows' old one was given to this process alone, as by a terminal that started it, and stays as it is.
    public static IReadOnlyList<(string Name, string? Value)> Between(
        IReadOnlyDictionary<string, string> before, IReadOnlyDictionary<string, string> after, Func<string, string?> current) =>
        before.Keys.Union(after.Keys, StringComparer.OrdinalIgnoreCase)
            .Select(name => (Name: name, Old: before.GetValueOrDefault(name), New: after.GetValueOrDefault(name)))
            .Where(v => v.Old != v.New && current(v.Name) == v.Old)
            .Select(v => (v.Name, v.New)).ToList();
}
