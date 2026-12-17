using System.Windows;
using DeckIsland.Core;

namespace DeckIsland;

// The island's device batteries for the taskbar: the collapsed row's part (DeviceStrip) for the bar's widget, and the Devices page
// (DevicesView) for the panel the widget opens. Both take the same devices, names and colors as the island, so a change in the
// settings shows on both.
public partial class MainWindow
{
    // The collapsed row's devices as a strip of the bar's size, with the words for a screen reader; null while no device reports a charge.
    internal (FrameworkElement? Strip, string Words) DockDeviceStrip(double scale)
    {
        var devices = StripDevices();
        if (!devices.Devices.Any(device => device.Percent is not null)) return (null, "");
        var strip = new DeviceStrip(devices, scale, Settings.QuotaRingStyle);
        strip.Width = strip.PreferredWidth;
        var all = _app.Devices?.All ?? [];
        string words = string.Join(", ", DeviceLists.Collapsed(all, Settings.DeviceChoices).Where(device => device.Percent is not null).Select(device => $"{device.Name} {device.Percent}%"));
        return (strip, words);
    }

    // The Devices page at this size, kept up to date while it is on screen; built again where the roster needs another layout step.
    internal FrameworkElement DockDevicesPage(double width, double height)
    {
        var host = new System.Windows.Controls.Border { Width = width, Height = height };
        DevicesLayout? layout = null;
        DevicesView? view = null;
        void Show(bool animate)
        {
            var next = DevicesLayout.For(width, height, ShownDevices.Count, layout);
            if (view is null || next != layout)
            {
                layout = next;
                view = new DevicesView(next, Inks);
                view.Update(ShownDevices, DevicesSettled, motion: false);
                host.Child = view;
                return;
            }
            view.Update(ShownDevices, DevicesSettled, animate);
        }
        void Changed() => host.Dispatcher.BeginInvoke(() => Show(Animates));
        host.Loaded += (_, _) => { _app.DevicesChanged += Changed; _app.Devices?.Refresh(); };
        host.Unloaded += (_, _) => _app.DevicesChanged -= Changed;
        Show(false);
        return host;
    }
}
