using System.Windows;
using DeckIsland.Core;

namespace DeckIsland;

// The panel the device-batteries widget opens over the bar: the island's Devices page (MainWindow.DockDevicesPage), the rings of each device.
internal sealed partial class DockReplacementBar
{
    private const double DevicesWidth = 560, DevicesHeight = 200;

    public void ToggleDevices(FrameworkElement from)
    {
        if (Host.Deck is not { } deck) return;
        double chrome = 2 * DockReplacementPanels.Pad + 2;
        Panel.Toggle("devices", from, (DevicesWidth + chrome, DevicesHeight + chrome), () => deck.DockDevicesPage(DevicesWidth, DevicesHeight), focus: from.IsKeyboardFocused);
    }
}
