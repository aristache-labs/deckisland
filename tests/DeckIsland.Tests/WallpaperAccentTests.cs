using DeckIsland.Core;

internal static class WallpaperAccentTests
{
    public static void Run(Action<string, bool> check)
    {
        void Is(string name, bool ok) => check("Wallpaper accent: " + name, ok);
        ThemeColor dark = new(255, 20, 20, 24), light = new(255, 248, 248, 250);
        ThemeColor blue = new(255, 30, 60, 200), grey = new(255, 120, 122, 121), night = new(255, 6, 8, 40), yellow = new(255, 250, 230, 60);
        foreach (var (name, picked, surface) in new[] { ("blue on dark", blue, dark), ("yellow on light", yellow, light), ("very dark blue on dark", night, dark) })
            Is(name + " can be seen", PanelThemes.AccentFrom([picked], surface) is { } accent && ThemeColor.Contrast(accent, surface) >= PanelThemes.GraphicContrast);
        Is("a colour already clear is kept", PanelThemes.AccentFrom([blue], light) == blue);
        Is("greys give none", PanelThemes.AccentFrom([grey, ThemeColor.Black, ThemeColor.White], dark) is null);
        Is("the first colour wins over a grey before it", PanelThemes.AccentFrom([grey, blue], light) == blue);
        Is("no picture gives none", PanelThemes.AccentFrom([], dark) is null);
        Is("off by default", !new DeckSettings().AccentFromWallpaper);
    }
}
