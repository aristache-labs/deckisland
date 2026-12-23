using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DeckIsland.Core;
using DeckIsland.Native;

namespace DeckIsland;

// The devices page's settings: what the collapsed row shows of the devices (a preview of it, whether it shows them, how and in
// what order), the level at which a battery shows as low, and the list of devices, read while this page is open: each with a
// handle to reorder it, its name (click to rename it) and where it shows, in the collapsed row and on the page. A device the
// user changed anything for is remembered (DeviceLists.Remember) and stays listed, dimmed, while it is not connected, with a
// button to forget it. Whether the page shows, and its size, are set with the other pages under 展开外观.
public partial class SettingsWindow
{
    internal const int DevicesSettingsPage = 12;
    private const double DeviceRowHeight = 56;

    private void DevicesSettings()
    {
        // The devices are read while this page is open, so the list is current even with the panel collapsed.
        var holder = new Border();
        holder.Loaded += (_, _) => _app.WatchDevicesForSettings(true);
        holder.Unloaded += (_, _) => _app.WatchDevicesForSettings(false);
        // The window listens once, and lets go when it closes, unloaded or not; the rows refresh only while this page shows.
        if (!_devicesClosing)
        {
            _devicesClosing = true;
            _app.DevicesChanged += RefreshDeviceRows;
            Closed += (_, _) => { _app.DevicesChanged -= RefreshDeviceRows; _app.WatchDevicesForSettings(false); };
        }
        Target.Children.Add(holder);

        // Whether the notch and the capsule show the devices is set with their other parts (收起外观 › 显示内容).
        SectionTitle(Loc.T("收起时", "When collapsed"), description: Loc.T("收起时设备电量的样子。", "How the batteries look on the collapsed island."));
        _devicePreview = new Border { Height = 96, CornerRadius = new CornerRadius(8), Background = UI.Brush(Inset), BorderBrush = UI.Brush(Divider), BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 0, TileGap) };
        Target.Children.Add(_devicePreview);
        FillDevicePreview();
        Group(Toggle(Loc.T("显示数字", "Show figures"), S.DeviceFigures, value => { Change(s => s.DeviceFigures = value); FillDevicePreview(); }));

        // The thresholds color the page and the collapsed row alike. Getting low stays above low: its choices start above it.
        SectionTitle(Loc.T("电量阈值", "Battery thresholds"), description: Loc.T("电量偏低和过低时的界线。", "Where a battery counts as getting low, and as low."));
        var warning = new ComboBox { Width = GeneralCombo, Style = (Style)FindResource("SettingsCombo") };
        var low = new ComboBox { Width = GeneralCombo, Style = (Style)FindResource("SettingsCombo"), ItemsSource = Devices.LowChoices.Select(percent => $"{percent}%").ToList(),
            SelectedIndex = Math.Max(0, Devices.LowChoices.ToList().IndexOf(S.DeviceLowPercent)) };
        bool filling = false;
        void FillWarning()
        {
            filling = true;
            var choices = Devices.WarningChoices.Where(percent => percent > S.DeviceLowPercent).ToList();
            warning.ItemsSource = choices.Select(percent => $"{percent}%").ToList();
            warning.SelectedIndex = Math.Max(0, choices.IndexOf(S.DeviceWarningPercent));
            filling = false;
        }
        FillWarning();
        AutomationProperties.SetName(warning, Loc.T("预警阈值", "Warning threshold")); PopupMotion.Attach(warning);
        AutomationProperties.SetName(low, Loc.T("告警阈值", "Critical threshold")); PopupMotion.Attach(low);
        warning.SelectionChanged += (_, _) =>
        {
            if (filling || warning.SelectedIndex < 0) return;
            int percent = Devices.WarningChoices.Where(choice => choice > S.DeviceLowPercent).ElementAt(warning.SelectedIndex);
            Change(s => s.DeviceWarningPercent = percent);
            FillDevicePreview();
        };
        low.SelectionChanged += (_, _) =>
        {
            if (low.SelectedIndex < 0) return;
            Change(s => { s.DeviceLowPercent = Devices.LowChoices[low.SelectedIndex]; s.Normalize(); });
            FillWarning(); FillDevicePreview();
        };
        Group(Row(Loc.T("预警阈值", "Warning threshold"), warning, help: () => Loc.T("电量不高于此值时显示为偏低，使用预警颜色。", "At or under this level a battery shows as getting low, in its warning color.")),
            Row(Loc.T("告警阈值", "Critical threshold"), low, help: () => Loc.T("电量不高于此值时显示为低电量，使用告警颜色。", "At or under this level a battery shows as low, in its critical color.")));

        SectionTitle(Loc.T("设备", "Devices"), description: Loc.T("每台设备的颜色，以及在哪里显示。", "Each device's colors, and where it shows."));
        var head = new Border();
        void FillHead()
        {
            var headings = DeviceColumns(); headings.Height = 34; headings.Margin = new Thickness(11, 0, 11, 0);
            var columns = new[]
            {
                (Loc.T("名称", "Name"), 0, ""), (Loc.T("主题", "Theme"), 4, Loc.T("电量正常时圆环的颜色。", "The ring's color while the battery is normal.")),
                (Loc.T("充电", "Charging"), 5, Loc.T("充电时圆环的颜色。", "The ring's color while charging.")),
                (Loc.T("预警", "Warning"), 6, Loc.T("电量不高于预警阈值时的颜色。", "The color at or under the warning threshold.")),
                (Loc.T("告警", "Critical"), 7, Loc.T("电量不高于告警阈值时的颜色。", "The color at or under the critical threshold.")),
                (Loc.T("收起时", "Collapsed"), 8, ""), (Loc.T("展开页", "Page"), 9, ""),
                (Loc.T("读取", "Read"), 10, Loc.T("关闭后不再向该设备发送任何请求。读取时设备出现异常会自动关闭。", "Turned off, nothing is sent to the device. It turns off by itself if the device misbehaves while read."))
            };
            AddHeadings(headings, columns.Where(column => !_devicesNarrow || column.Item2 > 0).Select(column => _devicesNarrow ? (column.Item1, column.Item2, "") : column));
            // Too narrow for the help marks: the explanation shows over the heading itself.
            if (_devicesNarrow)
                foreach (var (heading, help) in headings.Children.OfType<FrameworkElement>().Zip(columns.Where(column => column.Item2 > 0).Select(column => column.Item3)))
                    if (help.Length > 0) { heading.ToolTip = help; AutomationProperties.SetHelpText(heading, help); }
            head.Child = headings;
        }
        _deviceRows = new StackPanel();
        Target.Children.Add(head); Target.Children.Add(_deviceRows);
        _deviceRowsKey = "";
        FillHead(); FillDeviceRows(_deviceRows);
        var list = _deviceRows;
        head.SizeChanged += (_, e) =>
        {
            bool narrow = e.NewSize.Width < (Loc.IsEnglish ? 790 : 700);
            if (narrow == _devicesNarrow) return;
            _devicesNarrow = narrow; _deviceRowsKey = "";
            FillHead(); FillDeviceRows(list);
        };
    }
    private StackPanel? _deviceRows;
    // In a narrow window a device takes two lines: its name, then its colors and switches.
    private bool _devicesNarrow;
    private double DeviceHeight => _devicesNarrow ? 98 : DeviceRowHeight;
    private Border? _devicePreview;
    private bool _devicesClosing;
    private void RefreshDeviceRows()
    {
        if (_page != DevicesSettingsPage) return;
        if (_deviceRows is not null) FillDeviceRows(_deviceRows);
        FillDevicePreview();
    }
    // What the rows were built for (each device's key, name and switches, and whether it is connected), and each row's detail line
    // and ring by key, so a new reading only changes those and the switches keep the keyboard's focus.
    private string _deviceRowsKey = "";
    private readonly Dictionary<string, (TextBlock Detail, DeviceRing Ring)> _deviceDetails = [];

    private Grid DeviceColumns()
    {
        var grid = new Grid { Background = Brushes.Transparent };
        // The handle, the ring, the name and the line under it, the forget button, the four colors, the three switches.
        var swatch = new GridLength(_devicesNarrow ? 67 : Loc.IsEnglish ? 84 : 60);
        foreach (var width in new[] { new GridLength(28), new GridLength(_devicesNarrow ? 0 : 44), new GridLength(1, GridUnitType.Star), GridLength.Auto, swatch, swatch, swatch, swatch, new GridLength(68), new GridLength(64), new GridLength(52) })
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        return grid;
    }

    // The collapsed row's devices as they would show, in a capsule of the panel's own colors.
    private void FillDevicePreview()
    {
        if (_devicePreview is null) return;
        var all = _app.Devices?.All ?? [];
        var devices = DeviceLists.Collapsed(all, S.DeviceChoices);
        if (devices.Count == 0)
        {
            var empty = EmptyBox(_app.Devices?.Settled == true ? Loc.T("没有要显示的设备", "No devices to show") : Loc.T("正在查找设备…", "Looking for devices…"));
            empty.Margin = new Thickness(0);
            _devicePreview.Child = empty; _devicePreview.Background = null; _devicePreview.BorderThickness = new Thickness(0);
            return;
        }
        _devicePreview.Background = UI.Brush(Inset); _devicePreview.BorderThickness = new Thickness(1);
        var inks = new DeviceInks(MonitorThemeColors.For(S), S.DeviceChoices, S.DeviceWarningPercent, S.DeviceLowPercent);
        var strip = new DeviceStrip(new([.. devices.Select(device => StripDevice.Of(device, inks))], S.DeviceFigures), 1, S.QuotaRingStyle);
        strip.Width = strip.PreferredWidth;
        var capsule = new Border { Height = 32, CornerRadius = new CornerRadius(16), Background = UI.Brush(PanelTheme.Hex("surface")), Padding = new Thickness(14, 4, 14, 4),
            Child = strip, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, LayoutTransform = new ScaleTransform(1.5, 1.5) };
        AutomationProperties.SetName(capsule, Loc.T("收起时的预览", "Collapsed preview"));
        _devicePreview.Child = capsule;
    }

    // A row per device read now, and one per device remembered that is not connected.
    private void FillDeviceRows(StackPanel rows)
    {
        var all = _app.Devices?.All ?? [];
        var listed = DeviceLists.Remember(all, S.DeviceChoices);
        string key = string.Join("|", listed.Select(choice => $"{choice.Key}={choice.Name}={choice.Label}={choice.Collapsed}={choice.Expanded}={choice.Color}={choice.ChargeColor}={choice.WarningColor}={choice.CriticalColor}={ReadState(all.FirstOrDefault(device => device.Key == choice.Key), choice)}={all.Any(device => device.Key == choice.Key)}"))
            + "#" + (_app.Devices?.Settled == true);
        if (key == _deviceRowsKey && rows.Children.Count > 0)
        {
            foreach (var device in all)
                if (_deviceDetails.TryGetValue(device.Key, out var parts)) { parts.Detail.Text = DeviceDetail(device); parts.Ring.Show(device); }
            return;
        }
        _deviceRowsKey = key;
        rows.Children.Clear(); _deviceDetails.Clear();
        if (listed.Count == 0)
        {
            rows.Children.Add(EmptyBox(_app.Devices?.Settled == true ? Loc.T("没有已连接的无线设备。连接后会自动出现在这里。", "No wireless devices connected. They show here once connected.")
                : Loc.T("正在查找设备…", "Looking for devices…")));
            return;
        }
        foreach (var choice in listed) rows.Children.Add(DeviceRow(choice, all.FirstOrDefault(device => device.Key == choice.Key), rows));
    }

    private Border DeviceRow(DeviceChoice choice, DeviceBattery? device, StackPanel rows)
    {
        string name = choice.Label ?? choice.Name;
        if (name.Length == 0) name = choice.Key;
        var row = DeviceColumns();
        var handle = new GripHandle { Width = 22, Background = Brushes.Transparent, Cursor = Cursors.SizeAll, HorizontalAlignment = HorizontalAlignment.Left, Child = Grip(TextTertiary) };
        row.Children.Add(handle);
        var ring = new DeviceRing(TextPrimary, TextTertiary, Divider) { Width = 32, Height = 32, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        if (device is not null) ring.Show(device); else ring.Show(choice.Kind);
        Grid.SetColumn(ring, 1); row.Children.Add(ring);

        // The name, which a click turns into a box: Enter or leaving it keeps the new name, Esc the old; an empty name goes back to
        // the device's own.
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        var title = new Button { Content = name, Style = (Style)FindResource("SettingsCardName"), HorizontalAlignment = HorizontalAlignment.Left, FontSize = 13,
            Foreground = UI.Brush(TextPrimary), Margin = new Thickness(-4, 0, 0, 0), ToolTip = Loc.T("单击重命名", "Click to rename") };
        AutomationProperties.SetName(title, Loc.T("重命名 ", "Rename ") + name);
        var box = new TextBox { Style = (Style)FindResource("SettingsField"), Height = 26, FontSize = 12.5, Padding = new Thickness(6, 0, 6, 0), Width = 260,
            HorizontalAlignment = HorizontalAlignment.Left, Visibility = Visibility.Collapsed, MaxLength = DeviceLists.MaximumLabel };
        AutomationProperties.SetName(box, Loc.T("设备名称", "Device name"));
        var detail = TextLine(device is null ? Loc.T("未连接", "Not connected") : DeviceDetail(device), 11.5, TextSecondary);
        detail.TextTrimming = TextTrimming.CharacterEllipsis;
        bool editing = false;
        void Finish(bool keep)
        {
            if (!editing) return;
            editing = false;
            string text = box.Text.Trim();
            box.Visibility = Visibility.Collapsed; title.Visibility = Visibility.Visible;
            detail.Text = device is null ? Loc.T("未连接", "Not connected") : DeviceDetail(device);
            if (!keep || text == name) return;
            string? label = text.Length == 0 || text == choice.Name ? null : text;
            EditDevices(choices => DeviceLists.Find(choices, choice.Key)!.Label = label);
        }
        title.Click += (_, _) =>
        {
            editing = true; box.Text = name;
            title.Visibility = Visibility.Collapsed; box.Visibility = Visibility.Visible;
            // The device's own name stays in sight while renaming it.
            if (choice.Name.Length > 0 && choice.Name != name) detail.Text = Loc.T("原名 ", "Was ") + choice.Name;
            box.Focus(); box.SelectAll();
        };
        box.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { Finish(true); e.Handled = true; }
            else if (e.Key == Key.Escape) { Finish(false); e.Handled = true; }
        };
        box.LostKeyboardFocus += (_, _) => Finish(true);
        labels.Children.Add(title); labels.Children.Add(box); labels.Children.Add(detail);
        Grid.SetColumn(labels, 2); row.Children.Add(labels);

        // A device not connected can be forgotten: it leaves the list, and shows everywhere again if it comes back.
        if (device is null)
        {
            var forget = ActionButton(Loc.T("忘记", "Forget"), () => EditDevices(choices => choices.RemoveAll(other => other.Key == choice.Key)));
            forget.FontSize = 11; forget.VerticalAlignment = VerticalAlignment.Center; forget.Margin = new Thickness(0, 0, 8, 0);
            AutomationProperties.SetName(forget, Loc.T("忘记 ", "Forget ") + name);
            Grid.SetColumn(forget, 3); row.Children.Add(forget);
            ring.Opacity = .55; labels.Opacity = .55;
        }

        CheckBox Switch(bool on, string label, Action<DeviceChoice, bool> set, int column)
        {
            var toggle = new CheckBox { Style = (Style)FindResource("SettingsToggle"), Padding = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, IsChecked = on };
            AutomationProperties.SetName(toggle, label + " " + name);
            toggle.Checked += (_, _) => EditDevices(choices => set(DeviceLists.Find(choices, choice.Key)!, true));
            toggle.Unchecked += (_, _) => EditDevices(choices => set(DeviceLists.Find(choices, choice.Key)!, false));
            Grid.SetColumn(toggle, column); row.Children.Add(toggle);
            return toggle;
        }
        // The device's four colors; "默认" returns one to the default (DeviceInks).
        var colors = MonitorThemeColors.For(S);
        void Swatch(string label, string? own, string standard, Action<DeviceChoice, string?> set, int column)
        {
            var button = ColorSwatch(name, label, own ?? standard, own is null, value => EditDevices(choices => set(DeviceLists.Find(choices, choice.Key)!, value.Length > 0 ? value : null)),
                applied: () => { });
            button.HorizontalAlignment = HorizontalAlignment.Center; button.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(button, column); row.Children.Add(button);
        }
        Swatch(Loc.T("主题", "theme"), choice.Color, UI.Primary, (c, value) => c.Color = value, 4);
        Swatch(Loc.T("充电", "charging"), choice.ChargeColor, DevicesView.Charging, (c, value) => c.ChargeColor = value, 5);
        Swatch(Loc.T("预警", "warning"), choice.WarningColor, colors.Warning, (c, value) => c.WarningColor = value, 6);
        Swatch(Loc.T("告警", "critical"), choice.CriticalColor, colors.Critical, (c, value) => c.CriticalColor = value, 7);
        // Dimmed, its choice kept, while neither the notch nor the capsule shows the devices.
        var collapsed = Switch(choice.Collapsed, Loc.T("收起时显示", "Show when collapsed"), (c, on) => c.Collapsed = on, 8);
        collapsed.Opacity = S.NotchDevices || S.CapsuleDevices ? 1 : .4;
        Switch(choice.Expanded, Loc.T("在展开页显示", "Show on the page"), (c, on) => c.Expanded = on, 9);
        // Only the readers that send requests or listen (DeviceReadSwitches). The switch is the hardware's: every remembered key
        // of it takes it. A device stopped for misbehaving shows off, and turned on is tried afresh (DeviceReadBook.Resume).
        if (ReadSwitchable(device, choice) is { } hardware)
        {
            var reading = new CheckBox { Style = (Style)FindResource("SettingsToggle"), Padding = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center, IsChecked = ReadState(device, choice) == true };
            AutomationProperties.SetName(reading, Loc.T("读取电量", "Read battery") + " " + name);
            void SetReading(bool on) => EditDevices(choices =>
            {
                DeviceLists.Find(choices, choice.Key)!.Hardware ??= hardware;
                DeviceLists.SetRead(choices, hardware, on);
                if (on) DeviceReadStore.Book.Resume(hardware);
            });
            reading.Checked += (_, _) => SetReading(true);
            reading.Unchecked += (_, _) => SetReading(false);
            Grid.SetColumn(reading, 10); row.Children.Add(reading);
        }

        if (device is not null) _deviceDetails[choice.Key] = (detail, ring);
        AttachDrag(handle, name, () => rows, DeviceHeight + ListGap, list =>
        {
            var order = list.Children.OfType<Border>().Where(b => b.Tag is string).Select(b => (string)b.Tag).ToList();
            EditDevices(_ => { }, order);
        });
        if (_devicesNarrow)
        {
            row.RowDefinitions.Add(new RowDefinition { Height = new GridLength(DeviceRowHeight - 2) }); row.RowDefinitions.Add(new RowDefinition());
            foreach (UIElement part in row.Children) if (Grid.GetColumn(part) >= 4) Grid.SetRow(part, 1);
            Grid.SetColumnSpan(ring, 4);
            Grid.SetColumn(labels, 1); Grid.SetColumnSpan(labels, device is null ? 7 : 10); labels.Margin = new Thickness(44, 0, 8, 0);
            if (row.Children.OfType<Button>().FirstOrDefault(button => Grid.GetColumn(button) == 3) is { } forgetting)
            { Grid.SetColumn(forgetting, 8); Grid.SetColumnSpan(forgetting, 3); forgetting.HorizontalAlignment = HorizontalAlignment.Right; }
        }
        return ListTile(row, DeviceHeight, choice.Key);
    }

    // Saves a change to the list: every device read now and every one remembered, in the list's order (or the one given), changed
    // as asked; then shows it.
    private void EditDevices(Action<List<DeviceChoice>> edit, IEnumerable<string>? order = null)
    {
        var all = _app.Devices?.All ?? [];
        Change(s => { var choices = DeviceLists.Remember(all, s.DeviceChoices, order); edit(choices); s.DeviceChoices = choices; });
        // Out of the drag or the click that made it, so the row it came from is not replaced under the pointer.
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, RefreshDeviceRows);
    }

    // The hardware whose reading the user can turn off: a device read through its USB collections (a choice keeps hardware
    // only for those, DeviceLists.Remember).
    private static string? ReadSwitchable(DeviceBattery? device, DeviceChoice choice)
        => device is null ? choice.Hardware : DeviceLists.ReadSwitchable(device.Source) ? device.Hardware ?? choice.Hardware : null;
    // Whether the device is read: not turned off for its hardware by any of its keys, and not stopped for misbehaving; null
    // where it has no switch.
    private bool? ReadState(DeviceBattery? device, DeviceChoice choice)
        => ReadSwitchable(device, choice) is { } hardware
            ? !DeviceLists.ReadOff(S.DeviceChoices).Contains(hardware, StringComparer.OrdinalIgnoreCase) && !DeviceReadStore.Book.Stopped(hardware) : null;

    private static string DeviceDetail(DeviceBattery device) => string.Join(" · ", new[] { Devices.KindName(device.Kind), Devices.SourceName(device.Source),
        device.Parts.Count > 0 ? string.Join("  ", device.Parts.Select(part => Devices.PartName(part.Part) + " " + Devices.Figure(part.Percent)))
            : device.Lowest is not null ? Devices.Figure(device.Lowest)
            : device.Hardware is { } hardware && DeviceReadStore.Book.Stopped(hardware) ? Loc.T("读取时设备异常，已停止读取", "Stopped: the device misbehaved while read")
            : device.Hardware is { } off && DeviceReadSwitches.IsOff(off) ? Loc.T("已关闭读取", "Reading off")
            : Loc.T("未报告电量", "No battery reported") }
        .Concat(device.Charging ? [Loc.T("充电中", "Charging")] : []));



    // A device's ring in the settings' colors: the charge as an arc on a track, the device's icon inside.
    internal sealed class DeviceRing(string ink, string faint, string track) : FrameworkElement
    {
        private DeviceKind _kind = DeviceKind.Other;
        private int? _percent;
        public void Show(DeviceBattery device) { _kind = device.Kind; _percent = device.Lowest; InvalidateVisual(); }
        public void Show(DeviceKind kind) { _kind = kind; _percent = null; InvalidateVisual(); }
        protected override void OnRender(DrawingContext drawing)
        {
            double size = Math.Min(ActualWidth, ActualHeight), stroke = 3, icon = 14;
            var center = new Point(ActualWidth / 2, ActualHeight / 2);
            DevicesView.Ring(drawing, center, size, stroke, _percent is { } p ? Devices.Clamp(p) / 100.0 : null, ink, track);
            DeviceGlyphs.Draw(drawing, _kind, new Rect(center.X - icon / 2, center.Y - icon / 2, icon, icon), _percent is null ? faint : ink);
        }
    }
}
