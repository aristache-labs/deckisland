using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using DeckIsland.Core;

namespace DeckIsland;

// The panel the system-load widgets open over the bar: the island's Hardware page (MonitorView, via MainWindow.DockMonitorPage), with the
// island's listening-ports page behind the plug button at the corner (PortsView, over the monitor page, which keeps running under it).
internal sealed partial class DockReplacementBar
{
    private const double HardwareWidth = 700, HardwareHeight = 300, HardwareTitle = 30;

    // Whether the largest folders are on show, which a panel built again at another size keeps.
    private bool _foldersShown;

    // disk: from the disk widget, whose panel also has the largest folders (FolderSizesView).
    public void ToggleHardware(FrameworkElement from, bool disk = false)
    {
        _foldersShown = false;
        if (Host.Deck is not { } deck) return;
        Panel.ToggleSized("hardware", from, DockPanelResize.Inside((HardwareWidth, HardwareHeight + HardwareTitle), (460, 200 + HardwareTitle),
            size => HardwareView(deck, size.W, size.H - HardwareTitle, disk)), focus: from.IsKeyboardFocused);
    }

    private FrameworkElement HardwareView(MainWindow deck, double width, double height, bool disk)
    {
        var look = PanelTheme.Main;
        var root = new Grid { Width = width };
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(HardwareTitle) });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(height) });
        var title = UI.Centered(Loc.T("硬件", "Hardware"), 15, look.Primary, FontWeights.SemiBold);
        title.HorizontalAlignment = HorizontalAlignment.Left; title.Margin = new Thickness(2, 2, 0, 8);
        root.Children.Add(title);

        var page = deck.DockMonitorPage(width, height);
        var ports = new Border { Visibility = Visibility.Collapsed, Width = width, Height = height };
        Grid.SetRow(page, 1); Grid.SetRow(ports, 1);
        root.Children.Add(page); root.Children.Add(ports);

        // The island's plug icon.
        var canvas = new Canvas { Width = 24, Height = 24 };
        var ink = UI.Brush(look.Secondary);
        canvas.Children.Add(new Path
        {
            Data = Geometry.Parse("M 15,20 L 18,17 H 20 A 2,2 0 0 0 22,15 V 6 A 2,2 0 0 0 20,4 H 4 A 2,2 0 0 0 2,6 V 15 A 2,2 0 0 0 4,17 H 6 L 9,20 Z M 6,8 V 9 M 10,8 V 9 M 14,8 V 9 M 18,8 V 9"),
            Stroke = ink, StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
        });
        var button = new Button
        {
            Content = new Viewbox { Width = 15, Height = 15, Child = canvas }, Width = 26, Height = 24, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Padding = new Thickness(0), Background = Brushes.Transparent, BorderThickness = new Thickness(0), Cursor = System.Windows.Input.Cursors.Hand, Template = PlayerKeyTemplate(),
            ToolTip = Loc.T("监听端口", "Listening ports"),
        };
        System.Windows.Automation.AutomationProperties.SetName(button, Loc.T("监听端口", "Listening ports"));
        void Show(bool on)
        {
            if (on) ports.Child ??= new PortsView(() => Show(false));
            ports.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            page.Opacity = on ? 0 : 1; page.IsHitTestVisible = !on;
            ink = UI.Brush(on ? look.Primary : look.Secondary);
            ((Path)canvas.Children[0]).Stroke = ink;
        }
        root.Children.Add(button);
        Action<bool> showFolders = _ => { };
        button.Click += (_, _) => { showFolders(false); Show(ports.Visibility != Visibility.Visible); };
        if (!disk) return root;

        var folders = new Border { Visibility = Visibility.Collapsed, Width = width, Height = height };
        Grid.SetRow(folders, 1); root.Children.Add(folders);
        var largest = AgendaDraw.Pill(look, Loc.T("最大的文件夹", "Largest folders"), () => { Show(false); showFolders(!_foldersShown); });
        largest.HorizontalAlignment = HorizontalAlignment.Right; largest.VerticalAlignment = VerticalAlignment.Top; largest.Margin = new Thickness(0, 0, 34, 0);
        root.Children.Add(largest);
        showFolders = on =>
        {
            _foldersShown = on;
            if (on) folders.Child ??= new FolderSizesView(() => Panel.OpenKey == "hardware");
            folders.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            page.Opacity = on ? 0 : 1; page.IsHitTestVisible = !on;
        };
        if (_foldersShown) showFolders(true);
        return root;
    }
}
