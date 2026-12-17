using System.Windows;
using System.Windows.Controls;
using DeckIsland.Core;

namespace DeckIsland;

// The panel the system-load widgets open over the bar: the island's Hardware page (MonitorView, via MainWindow.DockMonitorPage).
internal sealed partial class DockReplacementBar
{
    private const double HardwareWidth = 700, HardwareHeight = 300, HardwareTitle = 30;

    public void ToggleHardware(FrameworkElement from)
    {
        if (Host.Deck is not { } deck) return;
        double chrome = 2 * DockReplacementPanels.Pad + 2;
        Panel.Toggle("hardware", from, (HardwareWidth + chrome, HardwareHeight + HardwareTitle + chrome), () =>
        {
            var look = PanelTheme.Main;
            var stack = new StackPanel();
            var title = UI.Centered(Loc.T("硬件", "Hardware"), 15, look.Primary, FontWeights.SemiBold);
            title.HorizontalAlignment = HorizontalAlignment.Left; title.Margin = new Thickness(2, 2, 0, 8);
            stack.Children.Add(title);
            stack.Children.Add(deck.DockMonitorPage(HardwareWidth, HardwareHeight));
            return stack;
        }, focus: from.IsKeyboardFocused);
    }
}
