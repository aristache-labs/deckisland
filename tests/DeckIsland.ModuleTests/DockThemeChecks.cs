using System.Reflection;
using System.Windows.Controls;
using System.Windows.Media;
using DeckIsland;
using DeckIsland.Core;

internal static partial class Program
{
    // With Liquid Glass + the bar takes the theme's colours unless its background is the island's, and its panels always do.
    private static void DockThemeChecks()
    {
        string previous = PanelTheme.ShownTheme.Id;
        try
        {
            foreach (string theme in new[] { "light", "nord" })
            foreach (var background in Enum.GetValues<DockBarBackground>())
            {
                PanelTheme.Use(new DeckSettings { PanelTheme = theme }, reload: true);
                var bar = new DockReplacementBar(new DockReplacementSettings { Glass = DockBarGlass.LiquidGlassPlus, Background = background, Zones = new([], [], []) },
                    new Grid(), new DockPreviewScene(false), false);
                Color Read(string name) => typeof(DockReplacementBar).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic) is { } field ? As(field.GetValue(bar))
                    : As(typeof(DockReplacementBar).GetProperty(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(bar));
                Color surface = PanelTheme.ColorOf("surface"), ink = PanelTheme.ColorOf("textPrimary");
                bool island = background == DockBarBackground.Island;
                Check($"the {background} glass bar has its colours in {theme}",
                    Read("_tint") == (island ? Colors.Black : surface) && Read("_ink") == (island ? Colors.White : ink));
                Check($"a panel of the {background} glass bar has the theme's colours in {theme}", Read("PanelTint") == surface && Read("PanelInk") == ink);
            }
        }
        finally { PanelTheme.Use(new DeckSettings { PanelTheme = previous }, reload: true); }

        static Color As(object? value) => value is Color color ? color : ((SolidColorBrush)value!).Color;
    }
}
