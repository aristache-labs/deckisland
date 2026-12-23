using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DeckIsland.Core;
using DeckIsland.Native;
using Windows.Devices.Radios;

namespace DeckIsland;

// Quick Settings (Step 20), after Crest's QuickPanel.tsx and its pages, in the bar's shared panel: the Wi-Fi and Bluetooth tiles split
// as in Windows between the switch and the chevron opening their page, the volume with its outputs and the mixer, the built-in screen's
// brightness, a grid of chips, and a footer with what went wrong and Windows' Settings. A switch that does not take opens its page in
// Settings. The system calls are DeckIsland's own (QuickSystem, AudioMixer, MonitorBrightness), shared with the old Dock's toggles.
internal sealed partial class DockReplacementBar
{
    private sealed class QuickRead
    {
        public bool? Wifi, Bluetooth;
        public bool Airplane, Dnd, Saver, MicMuted, Hotspot, Nearby;
        public bool? Night;
        public int? Brightness;
        public bool Read;
    }

    private enum QuickPage { Main, Wifi, Bluetooth, Mixer, Project, Access }

    // Kept between opens, so the panel opens at the size the last one found while it reads again.
    private static readonly QuickRead Quick = new() { Wifi = false, Bluetooth = false };
    private QuickPage _quickPage;
    private bool _quickOutputs;
    private string _quickNote = "";
    private Action? _quickRefresh;
    private List<QuickSystem.WifiNetwork>? _wifiNetworks;
    private List<QuickSystem.BluetoothItem>? _btDevices;

    private static App Host => (App)Application.Current;
    private Brush QuickInk => _highContrast ? SystemColors.WindowTextBrush : Brushes.White;
    private Brush QuickTile => _highContrast ? SystemColors.ControlBrush : new SolidColorBrush(Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF));
    private Brush QuickAccent => _highContrast ? SystemColors.HighlightBrush : new SolidColorBrush(PanelTheme.ColorOf("accent"));

    public void ToggleQuick()
    {
        if (_statusButton is null) return;
        _quickPage = QuickPage.Main;
        _quickOutputs = false;
        _quickNote = "";
        // Not while a slider is dragged; the open popup holds the mouse capture, so the button itself is asked.
        _quickRefresh = () => { if (Mouse.LeftButton == MouseButtonState.Released && _wifiAsk is null) Panel.Swap(QuickSize(), QuickView(), quiet: true); };
        Panel.Toggle("status", _statusButton, QuickSize(), QuickView, focus: _statusButton.IsKeyboardFocused, opened: FollowQuick);
    }

    private void FollowQuick()
    {
        ReadQuick();
        // While it shows, the volume follows the keys at once rather than at the bar's two-second reads.
        var follow = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        follow.Tick += (_, _) => { if (Panel.OpenKey == "status") Host.ReadDockStatusNow(); else follow.Stop(); };
        follow.Start();
    }

    private async void ReadQuick()
    {
        Quick.Wifi = await QuickSystem.RadioOn(RadioKind.WiFi);
        Quick.Bluetooth = await QuickSystem.RadioOn(RadioKind.Bluetooth);
        Quick.Airplane = QuickSystem.AirplaneOn();
        Quick.Dnd = QuickSystem.DoNotDisturbOn();
        Quick.Saver = QuickSystem.EnergySaverOn();
        Quick.MicMuted = Host.MicMuted;
        Quick.Hotspot = QuickSystem.HotspotOn();
        Quick.Night = QuickSwitches.NightLightOn();
        Quick.Nearby = QuickSwitches.NearbyOn();
        Quick.Brightness = Showcase.On ? Showcase.Brightness : await Task.Run(MonitorBrightness.Read);
        Quick.Read = true;
        if (Panel.OpenKey == "status") _quickRefresh?.Invoke();
    }

    private (double W, double H) QuickSize() => _quickPage switch
    {
        QuickPage.Wifi => DockReplacementStatus.PageSize((_wifiNetworks?.Count ?? DockReplacementStatus.PageMaxRows) + (_wifiAsk is null ? 0 : 1)),
        QuickPage.Bluetooth => DockReplacementStatus.PageSize(_btDevices?.Count ?? 1),
        QuickPage.Mixer => DockReplacementStatus.PageSize(1 + AudioMixer.Apps().Count),
        QuickPage.Project or QuickPage.Access => DockReplacementStatus.PageSize(4),
        // The chips' grid keeps 8 under its last row too.
        _ => Taller(DockReplacementStatus.QuickSize(Quick.Wifi is not null || Quick.Bluetooth is not null, Quick.Brightness is not null,
            _quickOutputs ? Math.Min(6, AudioMixer.Outputs().Count) * 40 + 14 : 0, Chips().Count), 8),
    };

    private static (double W, double H) Taller((double W, double H) size, double by) => (size.W, size.H + by);

    private List<DockQuickChip> Chips() => DockReplacementStatus.Chips(_status?.Network?.Kind == DockNetKind.Wired, mic: true);

    private FrameworkElement QuickView() => _quickPage switch
    {
        QuickPage.Wifi => WifiPage(),
        QuickPage.Bluetooth => BluetoothPage(),
        QuickPage.Mixer => MixerPage(),
        QuickPage.Project => ProjectPage(),
        QuickPage.Access => AccessPage(),
        _ => QuickMain(),
    };

    private void Go(QuickPage page)
    {
        _quickPage = page;
        Panel.Swap(QuickSize(), QuickView());
        if (page == QuickPage.Wifi) LoadWifi(scan: true);
        if (page == QuickPage.Bluetooth) LoadBluetooth();
    }

    // A switch that did not take opens its page in Settings and says so in the footer.
    private async void Run(Func<Task<bool>> flip, string page)
    {
        bool done;
        try { done = await flip(); } catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException) { done = false; }
        _quickNote = done ? "" : Loc.T("没有成功，已打开设置", "That didn't work; Settings opened");
        if (!done) QuickSystem.OpenSettings(page);
        await Task.Delay(300);
        Host.ReadDockStatusNow();
        ReadQuick();
    }

    // --- The main view ---

    private FrameworkElement QuickMain()
    {
        var stack = new StackPanel();
        void Row(FrameworkElement row) { if (stack.Children.Count > 0) row.Margin = new Thickness(0, 10, 0, 0); stack.Children.Add(row); }
        if (Quick.Wifi is not null || Quick.Bluetooth is not null)
        {
            var radios = new UniformGrid { Rows = 1, Height = 56 };
            if (Quick.Wifi is { } wifi)
            {
                var (en, zh, ssid) = DockReplacementStatus.WifiTile(wifi, _status?.Network);
                radios.Children.Add(SplitTile("", "WLAN", "Wi-Fi", wifi, ssid ?? Loc.T(zh, en), RadioKind.WiFi, "network-wifi", QuickPage.Wifi));
            }
            if (Quick.Bluetooth is { } bt)
                radios.Children.Add(SplitTile("", "蓝牙", "Bluetooth", bt, bt ? Loc.T("开启", "On") : Loc.T("关闭", "Off"), RadioKind.Bluetooth, "bluetooth", QuickPage.Bluetooth));
            Row(radios);
        }
        Row(VolumeRow());
        if (_quickOutputs) Row(OutputList());
        if (Quick.Brightness is { } level)
            Row(SliderRow("", Loc.T("亮度", "Brightness"), level / 100.0, v => Task.Run(() => MonitorBrightness.Set((int)Math.Round(v * 100)))));
        var chips = new UniformGrid { Columns = 3 };
        foreach (var chip in Chips()) chips.Children.Add(Chip(chip));
        Row(chips);
        Row(QuickFooter(Loc.T("更多设置", "More settings"), () => QuickSystem.OpenSettings("")));
        return stack;
    }

    private FrameworkElement SplitTile(string glyph, string zh, string en, bool on, string line, RadioKind kind, string page, QuickPage opens)
    {
        var disc = new Border { Width = 32, Height = 32, CornerRadius = new CornerRadius(16), Background = on ? QuickAccent : QuickTile, Child = QuickGlyph(glyph, 16, on ? Brushes.White : QuickInk) };
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
        words.Children.Add(QuickText(Loc.T(zh, en), 13, FontWeights.SemiBold));
        words.Children.Add(QuickText(line, 11, opacity: 0.6));
        var flip = QuickButton(new StackPanel { Orientation = Orientation.Horizontal, Children = { disc, words }, Margin = new Thickness(10, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center },
            Loc.T(zh, en), () => Run(() => QuickSystem.SetRadio(kind, !on), page), pressed: on);
        var open = QuickButton(QuickGlyph("", 12, QuickInk), en == "Wi-Fi" ? Loc.T("显示 WLAN 网络", "Show Wi-Fi networks") : Loc.T("显示蓝牙设备", "Show Bluetooth devices"), () => Go(opens));
        open.Width = 32;
        var grid = new Grid { Margin = new Thickness(0, 0, 4, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var line2 = new Border { Width = 1, Margin = new Thickness(0, 12, 0, 12), Background = new SolidColorBrush(Color.FromArgb(0x30, 0xFF, 0xFF, 0xFF)) };
        Grid.SetColumn(line2, 1); Grid.SetColumn(open, 2);
        grid.Children.Add(flip); grid.Children.Add(line2); grid.Children.Add(open);
        return new Border { Background = QuickTile, CornerRadius = new CornerRadius(12), Child = grid, ClipToBounds = true, Margin = new Thickness(0, 0, 4, 0) };
    }

    private FrameworkElement VolumeRow()
    {
        var sound = _status?.Sound;
        var row = new DockPanel { Height = 40 };
        var mixer = QuickButton(QuickGlyph("", 16, QuickInk), Loc.T("音量合成器", "Volume mixer"), () => Go(QuickPage.Mixer));
        mixer.Width = 40;
        var outputs = QuickButton(QuickGlyph(_quickOutputs ? "" : "", 12, QuickInk), Loc.T("选择声音输出", "Choose a sound output"),
            () => { _quickOutputs = !_quickOutputs; Panel.Swap(QuickSize(), QuickView(), quiet: true); });
        outputs.Width = 32;
        DockPanel.SetDock(mixer, Dock.Right); DockPanel.SetDock(outputs, Dock.Right);
        mixer.Margin = new Thickness(8, 0, 0, 0);
        row.Children.Add(mixer);
        row.Children.Add(outputs);
        string glyph = DockReplacementStatus.SoundGlyph(sound) switch { DockSoundGlyph.Muted => "", DockSoundGlyph.Low => "", DockSoundGlyph.Mid => "", _ => "" };
        row.Children.Add(SliderRow(glyph, Loc.T("音量", "Volume"), (sound?.Level ?? 0) / 100.0, v => AudioMixer.SetLevel((float)v),
            () => { AudioMixer.SetMuted(!(sound?.Muted ?? false)); Host.ReadDockStatusNow(); }));
        return row;
    }

    private FrameworkElement OutputList()
    {
        var list = new StackPanel { Margin = new Thickness(0, 0, 0, 4) };
        foreach (var output in AudioMixer.Outputs().Take(6))
            list.Children.Add(QuickListRow(output.Default ? "" : "", output.Name, null, () =>
            {
                AudioMixer.SetDefaultOutput(output.Id);
                _quickOutputs = false;
                Host.ReadDockStatusNow();
                Panel.Swap(QuickSize(), QuickView(), quiet: true);
            }, selected: output.Default));
        return list;
    }

    private FrameworkElement Chip(DockQuickChip chip)
    {
        var (glyph, zh, en, on, act) = chip switch
        {
            DockQuickChip.Saver => ("", "节能模式", "Energy saver", (bool?)Quick.Saver, (Action)(() => Run(() => QuickSystem.SetEnergySaver(!Quick.Saver), "batterysaver"))),
            DockQuickChip.Airplane => ("", "飞行模式", "Airplane mode", Quick.Airplane, () => Run(() => Task.FromResult(QuickSystem.SetAirplane(!Quick.Airplane)), "network-airplanemode")),
            DockQuickChip.Ethernet => ("", "以太网", "Ethernet", null, () => QuickSystem.OpenSettings("network-ethernet")),
            DockQuickChip.Mic => (Quick.MicMuted ? "" : "", "麦克风", "Microphone", Quick.MicMuted, () => Run(() => { Host.ToggleMicMute(); return Task.FromResult(true); }, "privacy-microphone")),
            DockQuickChip.Cast => ("\uEC15", "投屏", "Cast", null, () => QuickSystem.OpenSettings("connectabledevices:devicediscovery")),
            // Night light's state blob in the CloudStore (QuickSwitches); its page where that is missing.
            DockQuickChip.Night => ("\uE708", "夜间模式", "Night light", Quick.Night, () => Run(() => Task.FromResult(QuickSwitches.SetNightLight(Quick.Night != true)), "nightlight")),
            DockQuickChip.Dnd => ("\uE7ED", "勿扰", "Do not disturb", Quick.Dnd, () => Run(() => Task.FromResult(QuickSystem.SetDoNotDisturb(!Quick.Dnd)), "notifications")),
            DockQuickChip.Access => ("\uE776", "辅助功能", "Accessibility", null, () => Go(QuickPage.Access)),
            DockQuickChip.Hotspot => ("\uE704", "移动热点", "Mobile hotspot", Quick.Hotspot, () => Run(() => QuickSystem.SetHotspot(!Quick.Hotspot), "network-mobilehotspot")),
            DockQuickChip.Captions => ("\uED1E", "实时字幕", "Live captions", QuickSwitches.Running("LiveCaptions"), () => Run(() => Task.FromResult(QuickSwitches.SetRunning("LiveCaptions", "LiveCaptions.exe", !QuickSwitches.Running("LiveCaptions"))), "easeofaccess-hearing")),
            DockQuickChip.Nearby => ("\uE72D", "就近共享", "Nearby sharing", Quick.Nearby, () => Run(() => Task.FromResult(QuickSwitches.SetNearby(!Quick.Nearby)), "crossdevice")),
            _ => ("\uEBC6", "投影", "Project", null, () => Go(QuickPage.Project)),
        };
        bool lit = on == true && Quick.Read;
        var row = new DockPanel { Margin = new Thickness(10, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, LastChildFill = true };
        var icon = QuickGlyph(glyph, 16, lit ? QuickAccent : QuickInk);
        icon.Margin = new Thickness(0, 0, 8, 0);
        DockPanel.SetDock(icon, Dock.Left);
        row.Children.Add(icon);
        row.Children.Add(QuickText(Loc.T(zh, en), 12, FontWeights.SemiBold, trim: true));
        var button = QuickButton(row, Loc.T(zh, en), act, pressed: on is null ? null : lit);
        button.Height = 40;
        button.ToolTip = Loc.T(zh, en);
        return new Border { Background = QuickTile, CornerRadius = new CornerRadius(12), Child = button, ClipToBounds = true, Margin = new Thickness(0, 0, 8, 8) };
    }

    // Windows 11's Live captions app; false where this Windows has none.
    private static bool StartLiveCaptions()
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("LiveCaptions.exe") { UseShellExecute = true }); return true; }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

    private FrameworkElement QuickFooter(string link, Action open)
    {
        var footer = new DockPanel { Height = 32 };
        var more = QuickButton(QuickText(link, 12, FontWeights.SemiBold), link, open);
        more.Padding = new Thickness(10, 0, 10, 0);
        DockPanel.SetDock(more, Dock.Right);
        footer.Children.Add(more);
        var note = QuickText(_quickNote, 11, opacity: 0.6, trim: true);
        note.Margin = new Thickness(4, 0, 0, 0);
        AutomationProperties.SetLiveSetting(note, AutomationLiveSetting.Polite);
        footer.Children.Add(note);
        return footer;
    }

    // --- Pages ---

    private FrameworkElement Page(string zh, string en, FrameworkElement? header, IEnumerable<FrameworkElement> rows, string settings)
    {
        // Header, rows and footer fill the panel, so More settings stays in the bottom corner however few rows there are.
        var grid = new Grid { Height = QuickSize().H - 2 * DockReplacementPanels.Pad - 2 };
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
        grid.RowDefinitions.Add(new RowDefinition());
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
        var top = new DockPanel();
        var back = QuickButton(QuickGlyph("\uE72B", 14, QuickInk), Loc.T("返回", "Back"), () => Go(QuickPage.Main));
        back.Width = 32;
        DockPanel.SetDock(back, Dock.Left);
        top.Children.Add(back);
        if (header is not null) { DockPanel.SetDock(header, Dock.Right); top.Children.Add(header); }
        var title = QuickText(Loc.T(zh, en), 14, FontWeights.SemiBold);
        title.Margin = new Thickness(6, 0, 0, 0);
        top.Children.Add(title);
        grid.Children.Add(top);
        var list = new StackPanel();
        foreach (var row in rows) list.Children.Add(row);
        var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 10, 0, 10), Focusable = false };
        Grid.SetRow(scroll, 1);
        grid.Children.Add(scroll);
        var footer = QuickFooter(Loc.T("更多设置", "More settings"), () => QuickSystem.OpenSettings(settings));
        Grid.SetRow(footer, 2);
        grid.Children.Add(footer);
        return grid;
    }

    private FrameworkElement Line(string text) { var t = QuickText(text, 12, opacity: 0.6); t.Height = 40; t.Padding = new Thickness(8, 12, 8, 0); return t; }

    // The radio's switch in a page's header: a round disc, lit while on, as Crest's.
    private FrameworkElement RadioSwitch(bool on, RadioKind kind, string page)
    {
        var disc = new Border
        {
            Width = 32, Height = 32, CornerRadius = new CornerRadius(16), Background = on ? QuickAccent : QuickTile,
            Child = QuickGlyph(kind == RadioKind.WiFi ? "\uE701" : "\uE702", 15, on ? Brushes.White : QuickInk),
        };
        var b = QuickButton(disc, kind == RadioKind.WiFi ? "Wi-Fi" : Loc.T("蓝牙", "Bluetooth"), () => Run(() => QuickSystem.SetRadio(kind, !on), page), pressed: on);
        b.Margin = new Thickness(4, 0, 0, 0);
        return b;
    }

    private FrameworkElement WifiPage()
    {
        bool on = Quick.Wifi == true;
        IEnumerable<FrameworkElement> rows = !on ? [Line(Loc.T("WLAN 已关闭", "Wi-Fi is off"))]
            : _wifiNetworks is null ? [Line(Loc.T("正在查找网络…", "Looking for networks…"))]
            : _wifiNetworks.Count == 0 ? [Line(Loc.T("未找到网络", "No networks found"))]
            : _wifiNetworks.Select(WifiRow);
        var refresh = QuickButton(QuickGlyph("\uE72C", 14, QuickInk), Loc.T("刷新", "Refresh"), () => LoadWifi(scan: true));
        refresh.Width = 32;
        var header = new StackPanel { Orientation = Orientation.Horizontal, Children = { refresh, RadioSwitch(on, RadioKind.WiFi, "network-wifi") } };
        return Page("WLAN", "Wi-Fi", header, rows, "network-wifi");
    }

    private string? _wifiOpen, _wifiAsk;

    // A network's row, after Crest's: its signal, its name over a lock and its state, and at the right Disconnect for the one in use,
    // Connect for the one clicked; a new secured network asks its password under it.
    private FrameworkElement WifiRow(QuickSystem.WifiNetwork n)
    {
        string caption = n.Connected ? Loc.T("已连接", "Connected") : n.Secured ? Loc.T("安全", "Secured") : Loc.T("开放", "Open");
        var row = new DockPanel { Height = 40, Margin = new Thickness(6, 0, 6, 0) };
        var icon = QuickGlyph(n.Bars >= 4 ? "\uE701" : n.Bars >= 3 ? "\uE874" : n.Bars >= 2 ? "\uE873" : "\uE872", 16, QuickInk);
        icon.Width = 24;
        DockPanel.SetDock(icon, Dock.Left);
        row.Children.Add(icon);
        if (n.Connected || _wifiOpen == n.Ssid && _wifiAsk != n.Ssid)
        {
            var act = n.Connected ? PillButton(Loc.T("断开连接", "Disconnect"), DisconnectWifi) : PillButton(Loc.T("连接", "Connect"), () => JoinWifi(n, null), primary: true);
            DockPanel.SetDock(act, Dock.Right);
            row.Children.Add(act);
        }
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 8, 0) };
        words.Children.Add(QuickText(n.Ssid, 13, FontWeights.SemiBold, trim: true));
        var line = new StackPanel { Orientation = Orientation.Horizontal, Opacity = 0.6 };
        if (n.Secured) { var lockGlyph = QuickGlyph("\uE72E", 9, QuickInk); lockGlyph.Margin = new Thickness(0, 0, 4, 0); line.Children.Add(lockGlyph); }
        line.Children.Add(QuickText(caption, 11));
        words.Children.Add(line);
        row.Children.Add(words);
        var head = QuickButton(row, $"{n.Ssid}, {caption}", () => { _wifiOpen = _wifiOpen == n.Ssid ? null : n.Ssid; _wifiAsk = null; Panel.Swap(QuickSize(), QuickView(), quiet: true); });
        if (_wifiAsk != n.Ssid) return head;
        var box = QuickPassword(Loc.T("网络安全密钥", "Network security key"));
        var join = PillButton(Loc.T("连接", "Connect"), () => JoinWifi(n, box.Password), primary: true);
        join.Margin = new Thickness(8, 0, 0, 0);
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) JoinWifi(n, box.Password); };
        DockPanel.SetDock(join, Dock.Right);
        box.Loaded += (_, _) => box.Focus();
        return new StackPanel { Children = { head, new DockPanel { Height = 44, Margin = new Thickness(40, 0, 6, 0), Children = { join, box } } } };
    }
    private async void JoinWifi(QuickSystem.WifiNetwork n, string? password)
    {
        _quickNote = Loc.T("正在连接…", "Connecting…");
        _wifiAsk = null;
        Panel.Swap(QuickSize(), QuickView(), quiet: true);
        var status = await QuickSystem.JoinWifi(n.Ssid, password);
        _quickNote = status switch
        {
            Windows.Devices.WiFi.WiFiConnectionStatus.Success => "",
            Windows.Devices.WiFi.WiFiConnectionStatus.InvalidCredential when password is not null => Loc.T("密码错误", "Wrong password"),
            Windows.Devices.WiFi.WiFiConnectionStatus.InvalidCredential => "",
            Windows.Devices.WiFi.WiFiConnectionStatus.NetworkNotAvailable => Loc.T("网络不可用", "Network not available"),
            Windows.Devices.WiFi.WiFiConnectionStatus.Timeout => Loc.T("连接超时", "Timed out"),
            _ => Loc.T("没有成功", "That didn't work"),
        };
        // A new secured network (or a wrong password) asks for its key in the row.
        if (status == Windows.Devices.WiFi.WiFiConnectionStatus.InvalidCredential) { _wifiOpen = _wifiAsk = n.Ssid; }
        else if (status == Windows.Devices.WiFi.WiFiConnectionStatus.Success) _wifiOpen = null;
        Host.ReadDockStatusNow();
        LoadWifi(scan: false);
    }

    private async void DisconnectWifi()
    {
        await QuickSystem.DisconnectWifi();
        _wifiOpen = null;
        await Task.Delay(500);
        Host.ReadDockStatusNow();
        LoadWifi(scan: false);
    }

    private async void LoadWifi(bool scan)
    {
        _wifiNetworks = null;
        var found = await QuickSystem.WifiNetworks(scan);
        _wifiNetworks = found;
        if (_quickPage == QuickPage.Wifi && Panel.OpenKey == "status") Panel.Swap(QuickSize(), QuickView(), quiet: true);
    }

    private string? _btOpen;

    private FrameworkElement BluetoothPage()
    {
        bool on = Quick.Bluetooth == true;
        IEnumerable<FrameworkElement> rows = !on ? [Line(Loc.T("蓝牙已关闭", "Bluetooth is off"))]
            : _btDevices is null ? [Line(Loc.T("正在读取设备…", "Reading devices…"))]
            : _btDevices.Count == 0 ? [Line(Loc.T("没有已配对的设备", "No paired devices"))]
            : _btDevices.Select(BluetoothRow);
        return Page("蓝牙", "Bluetooth", RadioSwitch(on, RadioKind.Bluetooth, "bluetooth"), rows, "bluetooth");
    }

    // A device's row, as the Wi-Fi rows: Disconnect for a connected audio device, Connect for the one clicked. Windows connects other
    // devices (mice, keyboards) by itself when they wake, so theirs opens Bluetooth settings.
    private FrameworkElement BluetoothRow(QuickSystem.BluetoothItem d)
    {
        string caption = d.Connected ? Loc.T("已连接", "Connected") : Loc.T("已配对", "Paired");
        var row = new DockPanel { Height = 40, Margin = new Thickness(6, 0, 6, 0) };
        var icon = QuickGlyph(d.Audio ? "\uE7F6" : d.Phone ? "\uE8EA" : "\uE702", 16, d.Connected ? QuickAccent : QuickInk);
        icon.Width = 24;
        DockPanel.SetDock(icon, Dock.Left);
        row.Children.Add(icon);
        Button? act = d.Connected && d.Audio ? PillButton(Loc.T("断开连接", "Disconnect"), () => LinkBluetooth(d, false))
            : _btOpen == d.Id && !d.Connected ? d.Audio ? PillButton(Loc.T("连接", "Connect"), () => LinkBluetooth(d, true), primary: true)
                : PillButton(Loc.T("设置", "Settings"), () => QuickSystem.OpenSettings("bluetooth"))
            : null;
        if (act is not null) { DockPanel.SetDock(act, Dock.Right); row.Children.Add(act); }
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 8, 0) };
        words.Children.Add(QuickText(d.Name, 13, FontWeights.SemiBold, trim: true));
        words.Children.Add(QuickText(caption, 11, opacity: 0.6));
        row.Children.Add(words);
        return QuickButton(row, $"{d.Name}, {caption}", () => { _btOpen = _btOpen == d.Id ? null : d.Id; Panel.Swap(QuickSize(), QuickView(), quiet: true); });
    }

    private async void LinkBluetooth(QuickSystem.BluetoothItem d, bool connect)
    {
        _quickNote = connect ? Loc.T("正在连接…", "Connecting…") : "";
        Panel.Swap(QuickSize(), QuickView(), quiet: true);
        bool done = await Task.Run(() => BluetoothAudioLink.Connect(d.Address, connect));
        _quickNote = done ? "" : connect ? Loc.T("无法连接，请确认设备已开启", "Couldn't connect; is the device on?") : Loc.T("没有成功", "That didn't work");
        _btOpen = null;
        // The link takes a moment to come up or go down.
        await Task.Delay(connect ? 2500 : 800);
        LoadBluetooth();
    }

    // Windows' Project choices, the current one marked, as Win+P.
    private FrameworkElement ProjectPage()
    {
        var current = QuickSwitches.CurrentProjection();
        (QuickSwitches.Projection To, string Zh, string En)[] choices =
        [
            (QuickSwitches.Projection.Internal, "仅电脑屏幕", "PC screen only"), (QuickSwitches.Projection.Clone, "复制", "Duplicate"),
            (QuickSwitches.Projection.Extend, "扩展", "Extend"), (QuickSwitches.Projection.External, "仅第二屏幕", "Second screen only"),
        ];
        var rows = choices.Select(c => QuickListRow(current == c.To ? "\uE73E" : "\uE7F4", Loc.T(c.Zh, c.En), null, () =>
        {
            _quickNote = QuickSwitches.SetProjection(c.To) ? "" : Loc.T("没有第二个屏幕", "No second screen");
            Panel.Swap(QuickSize(), QuickView(), quiet: true);
        }, selected: current == c.To));
        return Page("投影", "Project", null, rows, "display");
    }

    // Windows' accessibility tools, each a switch: on while its program runs (Sticky keys through the system's setting).
    private FrameworkElement AccessPage()
    {
        (string Glyph, string Zh, string En, Func<bool> On, Func<bool, bool> Set)[] tools =
        [
            ("\uE71E", "放大镜", "Magnifier", () => QuickSwitches.Running("Magnify"), on => QuickSwitches.SetRunning("Magnify", "magnify.exe", on)),
            ("\uE7F4", "讲述人", "Narrator", () => QuickSwitches.Running("Narrator"), on => QuickSwitches.SetRunning("Narrator", "narrator.exe", on)),
            ("\uED1E", "实时字幕", "Live captions", () => QuickSwitches.Running("LiveCaptions"), on => QuickSwitches.SetRunning("LiveCaptions", "LiveCaptions.exe", on)),
            ("\uE765", "粘滞键", "Sticky keys", QuickSwitches.StickyOn, QuickSwitches.SetSticky),
        ];
        var rows = tools.Select(tool =>
        {
            bool on = tool.On();
            var row = new DockPanel { Height = 40, Margin = new Thickness(6, 0, 6, 0) };
            var icon = QuickGlyph(tool.Glyph, 16, QuickInk);
            icon.Width = 24;
            DockPanel.SetDock(icon, Dock.Left);
            row.Children.Add(icon);
            var pill = PillButton(on ? Loc.T("开启", "On") : Loc.T("关闭", "Off"), () => { }, primary: on);
            pill.IsHitTestVisible = false;
            DockPanel.SetDock(pill, Dock.Right);
            row.Children.Add(pill);
            var name = QuickText(Loc.T(tool.Zh, tool.En), 13, FontWeights.SemiBold);
            name.Margin = new Thickness(10, 0, 8, 0);
            row.Children.Add(name);
            return (FrameworkElement)QuickButton(row, Loc.T(tool.Zh, tool.En), async () =>
            {
                if (!tool.Set(!on)) QuickSystem.OpenSettings("easeofaccess");
                await Task.Delay(700);
                if (_quickPage == QuickPage.Access) Panel.Swap(QuickSize(), QuickView(), quiet: true);
            }, pressed: on);
        });
        return Page("辅助功能", "Accessibility", null, rows, "easeofaccess");
    }

    private async void LoadBluetooth()
    {
        _btDevices = null;
        var found = await QuickSystem.BluetoothDevices();
        _btDevices = found;
        if (_quickPage == QuickPage.Bluetooth && Panel.OpenKey == "status") Panel.Swap(QuickSize(), QuickView(), quiet: true);
    }

    private FrameworkElement MixerPage()
    {
        // The output itself first, as Windows' mixer, then each app with a session on it.
        var rows = new List<FrameworkElement>
        {
            SliderRow("", AudioMixer.DefaultName() ?? Loc.T("扬声器", "Speakers"), AudioMixer.Level(), v => AudioMixer.SetLevel((float)v), label: AudioMixer.DefaultName() ?? Loc.T("扬声器", "Speakers")),
        };
        rows.AddRange(AudioMixer.Apps().Select(a => SliderRow("", a.Name, a.Level, v => AudioMixer.SetAppLevel(a.Key, (float)v),
            label: a.Key == "system" ? Loc.T("系统声音", "System sounds") : a.Name)));
        return Page("音量合成器", "Volume mixer", null, rows, "apps-volume");
    }

    // --- Pieces ---

    private TextBlock QuickText(string text, double size, FontWeight? weight = null, double opacity = 1, bool trim = false) => new()
    {
        Text = text, FontSize = size, FontWeight = weight ?? FontWeights.Normal, Foreground = QuickInk, Opacity = opacity,
        VerticalAlignment = VerticalAlignment.Center, TextTrimming = trim ? TextTrimming.CharacterEllipsis : TextTrimming.None, TextWrapping = TextWrapping.NoWrap,
    };

    private TextBlock QuickGlyph(string glyph, double size, Brush ink) => new()
    {
        Text = glyph, FontFamily = Symbols, FontSize = size, Foreground = ink, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        // The Wi-Fi glyph sits low in its em square (it shares a baseline with the signal-strength bars): lifted to look centred.
        RenderTransform = glyph == "" ? new TranslateTransform(0, -size / 8) : Transform.Identity,
    };

    private Button QuickButton(FrameworkElement content, string name, Action click, bool? pressed = null)
    {
        var button = PreviewButton(name, content);
        button.Click += (_, _) => click();
        button.Focusable = true;
        if (pressed is { } p) AutomationProperties.SetHelpText(button, p ? Loc.T("开启", "On") : Loc.T("关闭", "Off"));
        return button;
    }

    private FrameworkElement QuickListRow(string glyph, string name, string? line, Action click, bool selected = false)
    {
        var row = new DockPanel { Height = 40, Margin = new Thickness(8, 0, 8, 0) };
        var icon = QuickGlyph(glyph, 16, selected ? QuickAccent : QuickInk);
        icon.Width = 24;
        DockPanel.SetDock(icon, Dock.Left);
        row.Children.Add(icon);
        if (line is not null) { var l = QuickText(line, 11, opacity: 0.6); DockPanel.SetDock(l, Dock.Right); row.Children.Add(l); }
        var title = QuickText(name, 13, trim: true);
        title.Margin = new Thickness(8, 0, 8, 0);
        row.Children.Add(title);
        return QuickButton(row, line is null ? name : $"{name}, {line}", click, pressed: selected ? true : null);
    }

    // A slider row: its glyph (a button with `glyphClick`), then the track; drags and arrow keys set the value.
    private FrameworkElement SliderRow(string glyph, string name, double value, Action<double> set, Action? glyphClick = null, string? label = null)
    {
        var row = new DockPanel { Height = 40 };
        FrameworkElement icon = QuickGlyph(glyph, 16, QuickInk);
        if (glyphClick is not null) { icon = QuickButton(icon, Loc.T("静音", "Mute"), glyphClick); ((Button)icon).Width = 36; }
        else icon = new Border { Width = 36, Child = icon };
        DockPanel.SetDock(icon, Dock.Left);
        row.Children.Add(icon);
        if (label is not null)
        {
            var text = QuickText(label, 12, trim: true);
            text.Width = 110; text.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(text, Dock.Left);
            row.Children.Add(text);
        }
        var slider = new Slider { Minimum = 0, Maximum = 1, Value = Math.Clamp(value, 0, 1), SmallChange = 0.02, LargeChange = 0.1, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 8, 0), IsMoveToPointEnabled = true };
        AutomationProperties.SetName(slider, name);
        slider.ValueChanged += (_, e) => set(e.NewValue);
        slider.Foreground = QuickAccent;
        row.Children.Add(slider);
        return row;
    }
}
