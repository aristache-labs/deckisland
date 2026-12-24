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
        Panel.ToggleSized("devices", from, DockPanelResize.Inside((DevicesWidth, DevicesHeight), (300, 130), size => deck.DockDevicesPage(size.W, size.H)), focus: from.IsKeyboardFocused);
    }
}
