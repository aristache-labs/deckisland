using System.Windows;
using System.Windows.Media;
using DeckIsland.Core;

namespace DeckIsland;

// The app's side of Soft (now in DeckIsland.UI): which profile animates, and which panel something on screen belongs to.
internal static class SoftPanels
{
    public static void Install(App app)
    {
        Soft.ActiveSettings = () => app.Settings;
        Soft.PanelSettingsOf = element => PanelOf(element)?.PanelSettings;
    }

    // The panel something belongs to. A menu or pop-up belongs to what it opens from, and a window a panel opened (the model
    // details' date and filter windows) to its owner, so the walk goes through those as well as through parents.
    private static MainWindow? PanelOf(DependencyObject? element)
    {
        for (int step = 0; element is not null && step < 512; step++)
        {
            switch (element)
            {
                case MainWindow deck: return deck;
                case Window window: element = window.Owner; continue;
                case System.Windows.Controls.ContextMenu { PlacementTarget: { } target }: element = target; continue;
                case System.Windows.Controls.ToolTip { PlacementTarget: { } target }: element = target; continue;
                case System.Windows.Controls.Primitives.Popup { PlacementTarget: { } target }: element = target; continue;
            }
            // The logical parent first: a pop-up's content has the pop-up as its parent there, and nothing above it visually.
            element = LogicalTreeHelper.GetParent(element) ?? (element is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(element) : null);
        }
        return null;
    }
}
