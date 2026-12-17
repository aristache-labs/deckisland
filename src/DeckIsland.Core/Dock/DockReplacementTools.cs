namespace DeckIsland.Core;

// The new Dock's tool buttons (Step 32), after Crest's TOOL_BUTTONS and toolShown: each opens one of the island's pages. A Crest tool
// DeckIsland has no page for is not offered; a button shows, and Add tool offers it, only while its page is switched on in the island,
// as Crest's needs its tool switched on in the notch.
public static class DockReplacementTools
{
    /// <summary>The island page a tool opens; null for a Crest tool DeckIsland has no page for.</summary>
    public static DeckPage? Page(string tool) => tool switch
    {
        "overview" => DeckPage.Widgets, "media" => DeckPage.Music, "todos" => DeckPage.Calendar, "clipboard" => DeckPage.Clipboard,
        "convert" => DeckPage.Converter, "usage" => DeckPage.Usage, "system" => DeckPage.Monitor, "vault" => DeckPage.Vault,
        "scratchpad" => DeckPage.Scratchpad, "terminal" => DeckPage.Terminal, "notices" => DeckPage.Notifications,
        "capture" => DeckPage.Capture, "colour" => DeckPage.Colour,
        _ => null,
    };

    /// <summary>The page of a bar item's id ("tool:vault"); null for anything else.</summary>
    public static DeckPage? PageOf(string id) =>
        id.StartsWith(DockReplacementItems.ToolPrefix, StringComparison.Ordinal) ? Page(id[DockReplacementItems.ToolPrefix.Length..]) : null;

    /// <summary>Whether the bar draws the item: anything but a tool button, and a tool button while its page is on.</summary>
    public static bool Shown(string id, DeckSettings island) =>
        !id.StartsWith(DockReplacementItems.ToolPrefix, StringComparison.Ordinal) || PageOf(id) is { } page && DeckPages.Shown(island, page);
}
