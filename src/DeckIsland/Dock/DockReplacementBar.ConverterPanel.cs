using System.Windows;
using DeckIsland.Core;

namespace DeckIsland;

// The panel the currency widget opens over the bar: the island's Converter (MainWindow.DockConverterPage), units and currency.
internal sealed partial class DockReplacementBar
{
    private const double ConverterPanelWidth = 440, ConverterPanelHeight = 190;

    /// <summary>The island's Converter over the bar, where the pair is chosen.</summary>
    public void ToggleConverter(FrameworkElement from)
    {
        if (Host.Deck is not { } deck) return;
        Panel.ToggleSized("converter", from, DockPanelResize.Inside((ConverterPanelWidth, ConverterPanelHeight), (380, ConverterPanelHeight),
            size => deck.DockConverterPage(size.W), taller: false, stretches: true), focus: from.IsKeyboardFocused);
    }
}
