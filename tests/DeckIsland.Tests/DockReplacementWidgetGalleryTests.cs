using DeckIsland.Core;
using G = DeckIsland.Core.DockReplacementWidgetGallery;

internal static class DockReplacementWidgetGalleryTests
{
    public static void Run(Action<string, bool> check)
    {
        string T(string zh, string en) => en;
        var none = new Dictionary<string, string>();

        check("Dock gallery: every widget with versions is a widget", G.Variants.Keys.All(DockReplacementItems.Widgets.Contains));
        check("Dock gallery: clock choices", G.Choices("clock", false).Count == 9 && G.Choices("clock", true).Count == 10
            && G.Choices("clock", false)[0] == new DockWidgetChoice("digital", true) && G.Choices("clock", false)[1] == new DockWidgetChoice("digital", false));
        check("Dock gallery: a widget without versions has one", G.Choices("todo", false) is [{ Variant: null }]);
        check("Dock gallery: unknown saved versions fall back", G.VariantOf(new Dictionary<string, string> { ["weather"] = "bogus" }, "weather") == "temp"
            && G.VariantOf(none, "todo") is null);
        check("Dock gallery: the clock's chosen by its date", G.Chosen("clock", none, true, false) == 0 && G.Chosen("clock", none, false, false) == 1
            && G.Chosen("clock", new Dictionary<string, string> { ["clock"] = "flip" }, true, false) == 3
            && G.Chosen("clock", new Dictionary<string, string> { ["clock"] = "zones" }, false, false) == 1);
        check("Dock gallery: chosen version", G.Chosen("battery", new Dictionary<string, string> { ["battery"] = "dots" }, true, false) == 3);

        var picked = G.Apply(none, true, "battery", new("gauge"));
        check("Dock gallery: picking saves the version", picked is { } p && p.Variants["battery"] == "gauge" && p.Date);
        check("Dock gallery: picking what is saved saves nothing", G.Apply(new Dictionary<string, string> { ["battery"] = "gauge" }, true, "battery", new("gauge")) is null
            && G.Apply(none, true, "todo", new(null)) is null);
        var digital = G.Apply(new Dictionary<string, string> { ["clock"] = "flip" }, true, "clock", new("digital", false));
        check("Dock gallery: the digital clock saves its date and drops the face", digital is { } d && !d.Variants.ContainsKey("clock") && !d.Date);

        check("Dock gallery: arrow keys wrap", G.Step("Right", 2, 3) == 0 && G.Step("Left", 0, 3) == 2 && G.Step("Home", 2, 3) == 0
            && G.Step("End", 0, 3) == 2 && G.Step("A", 0, 3) is null);
        check("Dock gallery: search", G.Matches("battery", "Battery", "", T) && G.Matches("battery", "Battery", "needle", T)
            && G.Matches("battery", "Battery", "BATT", T) && !G.Matches("battery", "Battery", "weather", T));
        check("Dock gallery: labels", G.Label(new("digital", false), T) == "Time only" && G.Label(new("sun"), T) == "Sunrise and sunset"
            && G.Variants.Values.SelectMany(v => v).All(v => G.Label(new(v), T) != v || v is "mrr" or "workers"));
        check("Dock gallery: widget menus", G.HasMenu("clock") && G.HasMenu("todo") && !G.HasMenu("battery"));
    }
}
