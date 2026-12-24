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
        Panel.ToggleSized("shelf", from, DockPanelResize.Inside((ShelfPanelWidth, ShelfPanelHeight), (440, 170), size => deck.DockShelfPage(size.W, size.H)), focus: from.IsKeyboardFocused);
    }
}
