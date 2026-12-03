using System.IO;

namespace DeckIsland;

// The built-in icons ("brand:<name>"), ported from BrimDeck's AppBrandIcons: here the coding tools' that may be installed as a
// command line alone ("brand:agent-<id>", Assets\Agents, AgentIcons). step 9 adds the mail services' ("brand:mail-<id>").
internal static class AppBrandIcons
{
    // The PNG of a built-in icon; null for a name that is not one of them.
    public static byte[]? Read(string name)
    {
        string? resource = AgentIcons.IsBrand(name) ? "DeckIsland.Agents." + name["agent-".Length..] + ".png" : null;
        if (resource is null) return null;
        using var stream = typeof(AppBrandIcons).Assembly.GetManifestResourceStream(resource);
        if (stream is null) return null;
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
