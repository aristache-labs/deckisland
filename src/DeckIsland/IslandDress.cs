using DeckIsland.Core;

namespace DeckIsland;

// The island's dressing stays with IslandBorder in the app (it draws liquid glass); the theme itself lives in DeckIsland.UI.
internal static class IslandDress
{
    // Gives an island the theme's layers over its base color: the gradient, the motifs, the scan lines or texture, the rim and a pixel
    // theme's steps and bevel. The base color is the caller's, as the panel animates it between the surface and the indicator.
    public static void Dress(this PanelLook look, IslandBorder island, PanelPalette? palette = null, double dpiScale = 1)
    {
        palette ??= look.Current;
        island.Gradient = look.SurfaceGradient(palette); island.Pattern = look.Texture(palette, dpiScale) ?? look.Scanlines(palette, dpiScale);
        island.Decor = IslandDecor.For(palette);
        island.RimBrush = look.RimBrush(palette); island.RimWidth = palette.Effects.RimWidth;
        island.Pixel = palette.Effects.Pixel; island.BevelBrush = look.BevelBrush(palette);
    }

}
