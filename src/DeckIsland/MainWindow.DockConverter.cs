using System.Windows;
using System.Windows.Controls;
using DeckIsland.Core;

namespace DeckIsland;

// The island's Converter for the taskbar's panel (DockReplacementBar.ConverterPanel): the same two sides, mode switch, pickers and rates
// note (BuildConverterBody), built again when its settings or the rates change. It shares the page's boxes (_converterAmount ...), so the
// two are not meant to be on screen together.
public partial class MainWindow
{
    // Redraws the taskbar's open converter panel; null while none is open.
    private Action? DockConverterRefresh;

    internal FrameworkElement DockConverterPage(double width, Action resized)
    {
        double lines = MoreCurrenciesHeight;
        var host = new Border { Width = width };
        void Build()
        {
            if (Shared.ConverterMode == ConverterMode.Currency) RefreshRates();
            host.Child = BuildConverterBody(dock: true);
            UpdateConversion();
            // Another number of currencies needs another height, which the panel gives by building the page again.
            if (lines != MoreCurrenciesHeight) { lines = MoreCurrenciesHeight; resized(); }
        }
        host.Loaded += (_, _) => DockConverterRefresh = Build;
        host.Unloaded += (_, _) => DockConverterRefresh = null;
        Build();
        return host;
    }
}
