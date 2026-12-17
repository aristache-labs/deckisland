using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using DeckIsland.Core;

namespace DeckIsland;

// The panel the Screen Time widget opens over the bar: the island's Screen Time page itself (ScreenTimeView), with the date steps, the
// Compare switch, Day / Week / 30d, the chart and the apps or categories. It keeps its own range and date, and reads again every 30 seconds
// unless the pointer is on it (as the island's page does).
internal sealed partial class DockReplacementBar
{
    private const double ScreenTimeWidth = 860, ScreenTimeHeight = 350;

    public void ToggleScreenTime(FrameworkElement from)
    {
        double chrome = 2 * DockReplacementPanels.Pad + 2;
        Panel.Toggle("screentime", from, (ScreenTimeWidth + chrome, ScreenTimeHeight + chrome), ScreenTimeHost, focus: from.IsKeyboardFocused);
    }

    private FrameworkElement ScreenTimeHost()
    {
        var host = new Border { Width = ScreenTimeWidth, Height = ScreenTimeHeight };
        var view = new ScreenTimeView(new ScreenTimeViewState(), Host.Settings, DateTime.Now, PanelTheme.Main, App.ScreenTimeIcon);
        host.Child = view;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        timer.Tick += (_, _) =>
        {
            if (view.IsKeyboardFocusWithin || view.IsMouseOver) return;
            view.Refresh(Host.Settings, DateTime.Now, PanelTheme.Main);
        };
        host.Loaded += (_, _) => timer.Start();
        host.Unloaded += (_, _) => timer.Stop();
        return host;
    }
}
