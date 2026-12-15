using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using DeckIsland.Core;
using DeckIsland.Native;

namespace DeckIsland;

public partial class MainWindow
{
    private Border DevicesWidget(Border frame, bool detailed)
    {
        const int perPage = 3;
        frame.CornerRadius = new CornerRadius(Corner(16));
        frame.Padding = new Thickness(12, 4, 12, 4);
        var title = WeatherText(Loc.T("设备", "Devices"), 14);
        title.FontWeight = FontWeights.SemiBold;
        var count = WeatherText("", 11.5);
        count.Foreground = UI.Brush(Look.Secondary);
        count.TextAlignment = TextAlignment.Center;
        var badge = new Border { Background = UI.Brush(Look.Hex("fillSelected")), CornerRadius = new CornerRadius(8),
            Margin = new Thickness(6, 0, 0, 0), MinWidth = 17, Height = 17, VerticalAlignment = VerticalAlignment.Center, Child = count };
        var heading = new StackPanel { Orientation = Orientation.Horizontal, Children = { title, badge } };
        var tiles = new UniformGrid { Rows = 1, Margin = new Thickness(0, 2, 0, 0) };
        string action = detailed ? Loc.T("打开设备", "Open Display and devices") : Loc.T("设备设置", "Device battery settings");
        var link = WidgetSurface(tiles, action, OpenDevices);
        link.Padding = new Thickness(0);
        var home = WidgetSurface(heading, action, OpenDevices);
        home.Padding = new Thickness(3, 0, 3, 0);
        var position = WeatherText("", 11);
        position.Foreground = UI.Brush(Look.Secondary);
        int page = 0, pages = 1, lowest = -1;
        var pager = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(pager, System.Windows.Controls.Dock.Right);
        var warning = WeatherText("", 11);
        warning.FontWeight = FontWeights.SemiBold;
        var jump = WidgetSurface(warning, "", () => { page = lowest / perPage; ShowTiles(ShownDevices, Inks); });
        jump.Padding = new Thickness(5, 0, 5, 0);
        jump.HorizontalAlignment = HorizontalAlignment.Left;
        pager.Children.Add(Arrow(-1));
        pager.Children.Add(position);
        pager.Children.Add(Arrow(1));
        var header = new DockPanel { Height = 23, Children = { pager, home, jump } };
        frame.Child = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { header, link } };

        void OpenDevices()
        {
            if (detailed) SelectPage(DeckPage.Devices);
            else _app.OpenSettingsPage(SettingsWindow.DevicesSettingsPage);
        }

        Button Arrow(int step)
        {
            string glyph = step < 0 ? "M15 5L8 12L15 19" : "M9 5L16 12L9 19";
            string label = step < 0 ? Loc.T("上一组设备", "Previous devices") : Loc.T("下一组设备", "Next devices");
            var button = WidgetSurface(AgendaDraw.CentredIcon(glyph, 15, Look.Primary), label, () =>
            {
                page = (page + step + pages) % pages;
                Render();
            });
            button.Width = 22;
            button.Padding = new Thickness(0);
            button.ToolTip = label;
            return button;
        }

        void Render()
        {
            var devices = ShownDevices;
            var inks = Inks;
            pages = Math.Max(1, (devices.Count + perPage - 1) / perPage);
            page = Math.Min(page, pages - 1);
            count.Text = devices.Count > 0 ? devices.Count.ToString(Loc.Culture) : "";
            badge.Visibility = devices.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            pager.Visibility = pages > 1 ? Visibility.Visible : Visibility.Collapsed;
            // Keep the user's order. A warning can jump straight to a low battery on another page.
            lowest = Enumerable.Range(0, devices.Count).Where(i => inks.Level(devices[i]) != MemoryLevel.Normal)
                .OrderBy(i => devices[i].Lowest).FirstOrDefault(-1);
            jump.Visibility = lowest >= 0 ? Visibility.Visible : Visibility.Collapsed;
            if (lowest >= 0)
            {
                var low = devices[lowest];
                warning.Text = Loc.T($"电量低 {low.Lowest}%", $"Low {low.Lowest}%");
                warning.Foreground = UI.Brush(inks.Figure(low));
                jump.ToolTip = $"{low.Name} · {warning.Text}";
                AutomationProperties.SetName(jump, (string)jump.ToolTip);
            }
            ShowTiles(devices, inks);
        }

        void ShowTiles(IReadOnlyList<DeviceBattery> devices, DeviceInks inks)
        {
            position.Text = $"{page + 1}/{pages}";
            tiles.Children.Clear();
            if (devices.Count == 0)
            {
                string message = !DevicesSettled ? Loc.T("正在查找设备…", "Checking devices…")
                    : _app.Devices?.All.Count > 0 ? Loc.T("设备已隐藏", "Devices hidden in settings")
                    : Loc.T("没有已连接的无线设备", "No wireless devices connected");
                var hint = WeatherText(message, 12);
                hint.Foreground = UI.Brush(Look.Secondary);
                hint.TextAlignment = TextAlignment.Center;
                hint.Margin = new Thickness(0, 6, 0, 0);
                var wireless = AgendaDraw.CentredIcon("M7 7L17 17L12 22V2L17 7L7 17", 23, Look.Readable("#62B5FF"));
                tiles.Children.Add(new StackPanel { Margin = new Thickness(0, 8, 0, 5), Children = { wireless, hint } });
                AutomationProperties.SetName(link, $"{action} · {message}");
                return;
            }
            var visible = devices.Skip(page * perPage).Take(perPage).ToList();
            var labels = new List<string> { action };
            foreach (var device in visible)
            {
                string detail = DevicesView.Detail(device, inks.Level(device));
                if (device.Asleep) detail = Loc.T("休眠 · 上次读数", "Asleep · Last reading") + " · " + detail;
                string label = $"{device.Name} · {Devices.Figure(device.Lowest)} · {detail}";
                var tile = DeviceTile(device, inks, visible.Count == 1, detail);
                tile.ToolTip = label;
                labels.Add(label);
                tiles.Children.Add(tile);
            }
            AutomationProperties.SetName(link, string.Join(" · ", labels));
        }

        (IReadOnlyList<DeviceBattery>, DeckSettings, bool)? drawn = null;
        _widgetUpdates.Add(() =>
        {
            var key = (ShownDevices, Settings, DevicesSettled);
            if (drawn == key) return;
            drawn = key;
            Render();
        });
        return frame;
    }

    private FrameworkElement DeviceTile(DeviceBattery device, DeviceInks inks, bool single, string detail)
    {
        double size = single ? 58 : 36;
        string color = inks.Ring(device);
        var center = new Point(size / 2, size / 2);
        var drawing = new DrawingGroup();
        using (var dc = drawing.Open())
        {
            double stroke = single ? 4 : 3;
            double? share = device.Lowest is { } p ? Devices.Clamp(p) / 100d : null;
            DevicesView.Ring(dc, center, size, stroke, share, color, look: Look);
            DeviceGlyphs.Draw(dc, device.Kind, new Rect(size / 4, size / 4, size / 2, size / 2), share is null ? Look.Tertiary : Look.Primary);
            if (device.Charging && share is not null)
                DevicesView.Badge(dc, center, (size - stroke) / 2, size * .29, color, look: Look);
        }
        drawing.Freeze();
        var icon = new Image { Source = new DrawingImage(drawing), Width = size, Height = size, Opacity = device.Asleep ? .55 : 1 };
        var value = WeatherText(Devices.Figure(device.Lowest), single ? 19 : 13);
        value.FontWeight = FontWeights.SemiBold;
        value.Foreground = UI.Brush(inks.Figure(device));
        Typography.SetNumeralAlignment(value, FontNumeralAlignment.Tabular);
        var name = WeatherText(device.Name, single ? 13 : 11);
        name.TextWrapping = TextWrapping.NoWrap;
        name.Margin = new Thickness(1, 0, 1, 0);
        if (single)
        {
            icon.Margin = new Thickness(3, 0, 12, 0);
            var status = WeatherText(detail, 11);
            status.TextWrapping = TextWrapping.NoWrap;
            status.Foreground = UI.Brush(Look.Secondary);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, value, status } };
            return new DockPanel { Height = 70, Children = { icon, words } };
        }
        value.TextAlignment = name.TextAlignment = TextAlignment.Center;
        value.Margin = new Thickness(0, 2, 0, 0);
        name.Foreground = UI.Brush(Look.Secondary);
        // Fit a short model suffix without shrinking long product names to unreadable sizes.
        name.MaxWidth = 85;
        var caption = new Viewbox { StretchDirection = StretchDirection.DownOnly, Height = 15, Margin = new Thickness(4, 0, 4, 0), Child = name };
        return new StackPanel { Children = { icon, value, caption } };
    }
}
