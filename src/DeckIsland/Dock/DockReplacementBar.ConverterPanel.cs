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
        DockPanelResize Sized()
        {
            double height = ConverterPanelHeight + deck.MoreCurrenciesHeight;
            return DockPanelResize.Inside((ConverterPanelWidth, height), (380, height),
                size => deck.DockConverterPage(size.W, () => Panel.Refresh("converter", Sized())), taller: false, stretches: true);
        }
        Panel.ToggleSized("converter", from, Sized(), focus: from.IsKeyboardFocused);
    }
}
