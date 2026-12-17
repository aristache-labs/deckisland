using System.Windows;
using DeckIsland.Core;

namespace DeckIsland;

// The panel the downloads widget opens over the bar, after Crest's: the island's file transfer (MainWindow.DockShelfPage).
internal sealed partial class DockReplacementBar
{
    private const double ShelfPanelWidth = 640, ShelfPanelHeight = 230;

    public void ToggleShelf(FrameworkElement from)
    {
        if (Host.Deck is not { } deck) return;
        double chrome = 2 * DockReplacementPanels.Pad + 2;
        Panel.Toggle("shelf", from, (ShelfPanelWidth + chrome, ShelfPanelHeight + chrome), () => deck.DockShelfPage(ShelfPanelWidth, ShelfPanelHeight), focus: from.IsKeyboardFocused);
    }
}
