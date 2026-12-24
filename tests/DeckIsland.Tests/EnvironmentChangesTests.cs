using DeckIsland.Core;

internal static class EnvironmentChangesTests
{
    public static void Run(Action<string, bool> check)
    {
        static Dictionary<string, string> Set(params (string Name, string Value)[] all) => all.ToDictionary(v => v.Name, v => v.Value, StringComparer.OrdinalIgnoreCase);
        var before = Set(("PATH", "a"), ("GONE", "1"), ("SAME", "x"), ("OWN", "old"));
        var after = Set(("Path", "a;b"), ("NEW", "2"), ("SAME", "x"), ("OWN", "new"), ("TAKEN", "3"));
        var process = Set(("Path", "a"), ("GONE", "1"), ("SAME", "x"), ("OWN", "mine"), ("TAKEN", "mine"));
        var changes = EnvironmentChanges.Between(before, after, name => process.GetValueOrDefault(name)).ToDictionary(c => c.Name, c => c.Value, StringComparer.OrdinalIgnoreCase);
        check("Environment: a changed, a new and a removed variable follow Windows", changes.Count == 3 && changes["PATH"] == "a;b" && changes["NEW"] == "2" && changes["GONE"] is null);
        check("Environment: a variable given to this process alone stays", !changes.ContainsKey("OWN") && !changes.ContainsKey("TAKEN"));
        check("Environment: nothing to do without a change", EnvironmentChanges.Between(before, before, name => process.GetValueOrDefault(name)).Count == 0);
    }
}
