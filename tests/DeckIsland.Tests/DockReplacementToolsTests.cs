using DeckIsland.Core;
using T = DeckIsland.Core.DockReplacementTools;

internal static class DockReplacementToolsTests
{
    public static void Run(Action<string, bool> check)
    {
        check("Dock tools: every offered tool opens a page", DockReplacementItems.Tools.All(t => T.Page(t) is not null) && DockReplacementItems.Tools.Count == 13);
        check("Dock tools: Crest tools without a page", T.Page("ask") is null && T.Page("find") is null && T.Page("system") == DeckPage.Monitor && T.Page("todos") == DeckPage.Calendar);
        var island = new DeckSettings { VaultPage = false, UsagePage = true };
        check("Dock tools: a button shows while its page is on", T.Shown("tool:usage", island) && !T.Shown("tool:vault", island) && !T.Shown("tool:ask", island) && T.Shown("clock", island));
        var zones = new DockZones(["tool:usage"], ["start", "apps"], []);
        var offered = DockReplacementItems.AddableTools(zones, id => T.Shown(id, island));
        check("Dock tools: Add tool offers what can open and is off the bar", !offered.Contains("tool:usage") && !offered.Contains("tool:vault") && offered.Contains("tool:convert"));
    }
}
