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
        public List<MonitorBrightness.Screen> Screens = [];
        // Null until read: Windows takes most of a second to name them.
        public List<AudioMixer.Output>? Outputs;
        public bool Read;
    }

    private enum QuickPage { Main, Wifi, Bluetooth, Mixer, Project, Access, Power }

    // Kept between opens, so the panel opens at the size the last one found while it reads again.
    private static readonly QuickRead Quick = new() { Wifi = false, Bluetooth = false };
    private QuickPage _quickPage;
    private bool _quickOutputs;
    private string _quickNote = "";
    // What the last connect or disconnect came to, said in that network's or device's own row.
    private (string Id, string Text, bool Busy)? _rowNote;
    private Action? _quickRefresh;
    private List<QuickSystem.WifiNetwork>? _wifiNetworks;
    private List<QuickSystem.BluetoothItem>? _btDevices;

    private static App Host => (App)Application.Current;
    private Brush QuickInk => _highContrast ? SystemColors.WindowTextBrush : _ink;
    private Brush QuickTile => _highContrast ? SystemColors.ControlBrush : MediaFill(0.08);
    // White where it can be told from the accent (words want more than symbols), else the theme's own ink for it (dark, on a pale one).
    private Brush OnQuickAccent => WhiteOnAccent(3);
    private Brush IconOnAccent => WhiteOnAccent(1.8);
    private Brush WhiteOnAccent(double contrast) => _highContrast ? SystemColors.HighlightTextBrush
        : GlassReadability.Contrast(1, GlassReadability.Luminance((AccentColor.R / 255.0, AccentColor.G / 255.0, AccentColor.B / 255.0))) >= contrast ? Brushes.White
        : new SolidColorBrush(PanelTheme.ColorOf("onAccent"));
    private Brush QuickAccent => _highContrast ? SystemColors.HighlightBrush : new SolidColorBrush(PanelTheme.ColorOf("accent"));

    public void ToggleQuick()
    {
        if (_statusButton is null) return;
        _quickPage = QuickPage.Main;
        _quickOutputs = false;
        _quickNote = "";
        _rowNote = null;
        _btAll = false;
        _pageScroll = 0;
        // Not while a slider is dragged or a row's menu is open; the open popup holds the mouse capture, so the button itself is asked.
        _quickRefresh = () => { if (Mouse.LeftButton == MouseButtonState.Released && _wifiAsk is null && !_rowMenuOpen) Panel.Swap(QuickSize(), QuickView(), quiet: true); };
        Panel.Toggle("status", _statusButton, QuickSize(), QuickView, focus: _statusButton.IsKeyboardFocused, opened: FollowQuick);
    }

    private void FollowQuick()
    {
        // What they find is drawn once the panel has opened: drawing it again on the way would stop the motion.
        var opened = Task.Delay(DockReplacementMotion.SpringTime(DockBarPanel.OpenVisual));
        ReadQuick(opened);
        ReadOutputs(opened);
        ReadBrightness(opened);
        // While it shows, the volume follows the keys at once rather than at the bar's two-second reads.
        var follow = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        follow.Tick += (_, _) => { if (Panel.OpenKey == "status") Host.ReadDockStatusNow(); else follow.Stop(); FindBluetooth(); };
        follow.Start();
    }

    private async void ReadOutputs(Task opened)
    {
        var found = await Task.Run(AudioMixer.Outputs);
        await opened;
        if (Quick.Outputs is { } known && known.SequenceEqual(found)) return;
        Quick.Outputs = found;
        if (Panel.OpenKey == "status") _quickRefresh?.Invoke();
    }

    // Counts the levels set here, so that a slow read never puts back what a slider has changed since.
    private int _brightnessSet;

    private async void ReadBrightness(Task opened)
    {
        int before = _brightnessSet;
        List<MonitorBrightness.Screen> found = Showcase.On ? [new("", "", Showcase.Brightness, true)] : await Task.Run(MonitorBrightness.Read);
        await opened;
        if (before != _brightnessSet || Quick.Screens.SequenceEqual(found)) return;
        Quick.Screens = found;
        if (Panel.OpenKey == "status") _quickRefresh?.Invoke();
    }

    private void SetBrightness(MonitorBrightness.Screen screen, double value)
    {
        int level = (int)Math.Round(value * 100);
        _brightnessSet++;
        Quick.Screens = [.. Quick.Screens.Select(s => s.Id == screen.Id ? s with { Level = level } : s)];
        if (Showcase.On) return;
        MonitorBrightness.Set(screen.Id, level);
        if (!screen.BuiltIn) Host.ShowBrightness(level);
    }

    private async void ReadQuick(Task opened)
    {
        Quick.Wifi = await QuickSystem.RadioOn(RadioKind.WiFi);
        Quick.Bluetooth = await QuickSystem.RadioOn(RadioKind.Bluetooth);
        Quick.MicMuted = Host.MicMuted;
        var (airplane, dnd, saver, hotspot, night, nearby) = await Task.Run(() => (QuickSystem.AirplaneOn(), QuickSystem.DoNotDisturbOn(),
            QuickSystem.EnergySaverOn(), QuickSystem.HotspotOn(), QuickSwitches.NightLightOn(), QuickSwitches.NearbyOn()));
        (Quick.Airplane, Quick.Dnd, Quick.Saver, Quick.Hotspot, Quick.Night, Quick.Nearby) = (airplane, dnd, saver, hotspot, night, nearby);
        await opened;
        Quick.Read = true;
        if (Panel.OpenKey == "status") _quickRefresh?.Invoke();
    }

    private (double W, double H) QuickSize() => _quickPage switch
    {
        QuickPage.Wifi => DockReplacementStatus.ListSize((_wifiNetworks?.Count ?? 0) + (_wifiNetworks?.Any(WifiExpanded) == true ? 1 : 0)),
        QuickPage.Bluetooth => DockReplacementStatus.ListSize(Quick.Bluetooth == true ? DockReplacementStatus.PageMaxRows : 0),
        QuickPage.Mixer => DockReplacementStatus.PageSize(DockReplacementStatus.PageMaxRows),
        QuickPage.Project or QuickPage.Access => DockReplacementStatus.PageSize(4),
        QuickPage.Power => DockReplacementStatus.PageSize(PowerRowCount),
        _ => DockReplacementStatus.QuickSize(Quick.Wifi is not null || Quick.Bluetooth is not null, Quick.Screens.Count,
            _quickOutputs ? Math.Min(MaxOutputs, Quick.Outputs?.Count ?? 0) : 0, Chips().Count),
    };

    private const int MaxOutputs = 6;
    private static AudioMixer.Output? CurrentOutput => Quick.Outputs?.FirstOrDefault(o => o.Default);
    private static string? OutputName => CurrentOutput?.Name;
    private static string OutputGlyph(AudioMixer.Output? output) => output?.Kind switch
    {
        AudioMixer.OutputKind.Headphones => "\uE7F6", AudioMixer.OutputKind.Headset => "\uE95B", AudioMixer.OutputKind.Display => "\uE7F4", _ => "\uE7F5",
    };
    // The mixer's apps, read when it is measured and kept until it is drawn: one that starts playing in between would not fit.
    private List<AudioMixer.AppVolume>? _mixerApps;

    private List<DockQuickChip> Chips() => DockReplacementStatus.Chips(_status?.Network?.Kind == DockNetKind.Wired, mic: true);

    private FrameworkElement QuickView() => _quickPage switch
    {
        QuickPage.Wifi => WifiPage(),
        QuickPage.Bluetooth => BluetoothPage(),
        QuickPage.Mixer => MixerPage(),
        QuickPage.Project => ProjectPage(),
        QuickPage.Access => AccessPage(),
        QuickPage.Power => PowerPage(),
        _ => QuickMain(),
    };

    private void Go(QuickPage page)
    {
        _quickPage = page;
        _powerAsk = null;
        _pageScroll = 0;
        Panel.Swap(QuickSize(), QuickView());
        if (page == QuickPage.Wifi) LoadWifi(scan: true);
        if (page == QuickPage.Bluetooth) LoadBluetooth();
        if (page == QuickPage.Mixer) LoadSpatial();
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
        ReadQuick(Task.CompletedTask);
    }

    // --- The main view ---

    private FrameworkElement QuickMain()
    {
        var stack = new StackPanel();
        void Row(FrameworkElement row) { if (stack.Children.Count > 0) row.Margin = new Thickness(0, 12, 0, 0); stack.Children.Add(row); }
        if (Quick.Wifi is not null || Quick.Bluetooth is not null)
        {
            var radios = new UniformGrid { Rows = 1, Height = 60 };
            if (Quick.Wifi is { } wifi)
            {
                var (en, zh, ssid) = DockReplacementStatus.WifiTile(wifi, _status?.Network);
                radios.Children.Add(SplitTile("WLAN", "Wi-Fi", wifi, ssid ?? Loc.T(zh, en), RadioKind.WiFi, "network-wifi", QuickPage.Wifi));
            }
            if (Quick.Bluetooth is { } bt)
                radios.Children.Add(SplitTile("蓝牙", "Bluetooth", bt, bt ? Loc.T("开启", "On") : Loc.T("关闭", "Off"), RadioKind.Bluetooth, "bluetooth", QuickPage.Bluetooth));
            if (radios.Children.Count == 2)
            {
                ((FrameworkElement)radios.Children[0]).Margin = new Thickness(0, 0, 5, 0);
                ((FrameworkElement)radios.Children[1]).Margin = new Thickness(5, 0, 0, 0);
            }
            Row(radios);
        }
        Row(SliderCard());
        Row(ChipGrid());
        var power = QuickButton(QuickIcon("\uE7E8", 14, QuickInk), Loc.T("电源", "Power"), () => Go(QuickPage.Power));
        power.Width = 36; power.ToolTip = Loc.T("电源", "Power");
        Row(QuickFooter(Loc.T("更多设置", "More settings"), () => QuickSystem.OpenSettings(""), tools: [power]));
        return stack;
    }

    private FrameworkElement RadioIcon(RadioKind kind, double size, Brush ink) => kind == RadioKind.WiFi ? WifiFan(size, 4, ink) : BluetoothRune(size, ink);

    private FrameworkElement SplitTile(string zh, string en, bool on, string line, RadioKind kind, string page, QuickPage opens)
    {
        var disc = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(18), Background = on ? QuickAccent : QuickTile, Child = RadioIcon(kind, 19, on ? IconOnAccent : QuickInk) };
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 4, 0) };
        words.Children.Add(QuickText(Loc.T(zh, en), 13, FontWeights.SemiBold, trim: true));
        var state = QuickText(line, 11.5, opacity: 0.65, trim: true);
        state.Margin = new Thickness(0, 1, 0, 0);
        words.Children.Add(state);
        var face = new DockPanel { Margin = new Thickness(12, 0, 0, 0) };
        DockPanel.SetDock(disc, Dock.Left);
        face.Children.Add(disc); face.Children.Add(words);
        var flip = QuickButton(face, Loc.T(zh, en), () => Run(() => QuickSystem.SetRadio(kind, !on), page), pressed: on);
        flip.SetValue(StateRadiusProperty, new CornerRadius(TileRound, 0, 0, TileRound));
        var open = QuickButton(QuickIcon("\uE76C", 12, QuickInk), kind == RadioKind.WiFi ? Loc.T("显示 WLAN 网络", "Show Wi-Fi networks") : Loc.T("显示蓝牙设备", "Show Bluetooth devices"), () => Go(opens));
        open.Width = 36;
        open.SetValue(StateRadiusProperty, new CornerRadius(0, TileRound, TileRound, 0));
        var split = new Border { Width = 1, Margin = new Thickness(0, 16, 0, 16), Background = MediaFill(0.14) };
        var tile = new DockPanel();
        DockPanel.SetDock(open, Dock.Right); DockPanel.SetDock(split, Dock.Right);
        tile.Children.Add(open); tile.Children.Add(split); tile.Children.Add(flip);
        return new Border { Background = QuickTile, CornerRadius = new CornerRadius(TileRound), Child = tile };
    }

    // Volume and brightness on one card, their tracks the same length, over the output they play on and its list.
    private FrameworkElement SliderCard()
    {
        var sound = _status?.Sound;
        string glyph = DockReplacementStatus.SoundGlyph(sound) switch { DockSoundGlyph.Muted => "\uE74F", DockSoundGlyph.Low => "\uE993", DockSoundGlyph.Mid => "\uE994", _ => "\uE995" };
        var card = new StackPanel { Margin = new Thickness(0, 6, 0, 6) };
        card.Children.Add(SliderRow(glyph, 22, Loc.T("音量", "Volume"), (sound?.Level ?? 0) / 100.0, v => AudioMixer.SetLevel((float)v),
            () => { AudioMixer.SetMuted(!(sound?.Muted ?? false)); Host.ReadDockStatusNow(); }));
        foreach (var screen in Quick.Screens)
            card.Children.Add(SliderRow("\uE706", 19, Loc.T("亮度", "Brightness"), screen.Level / 100.0, v => SetBrightness(screen, v), caption: Quick.Screens.Count > 1 ? screen.Name : null, wheel: true));
        card.Children.Add(new Border { Height = 1, Margin = new Thickness(12, 0, 12, 0), Background = MediaFill(0.08) });
        card.Children.Add(OutputRow());
        if (_quickOutputs) card.Children.Add(OutputList());
        return new Border { Background = QuickTile, CornerRadius = new CornerRadius(TileRound), Child = card };
    }

    private FrameworkElement OutputRow()
    {
        var mixer = QuickButton(QuickIcon("\uE9E9", 16, QuickInk), Loc.T("音量合成器", "Volume mixer"), () => Go(QuickPage.Mixer));
        mixer.ToolTip = Loc.T("音量合成器", "Volume mixer");
        mixer.Width = 40;
        mixer.Margin = new Thickness(0, 4, 6, 4);
        string name = Quick.Outputs is null ? Loc.T("声音输出", "Sound output") : OutputName ?? Loc.T("没有声音输出", "No sound output");
        var face = new DockPanel();
        var icon = new Border { Width = SliderIcon - 12, Margin = new Thickness(0, 0, 6, 0), Child = QuickIcon(OutputGlyph(CurrentOutput), 16, QuickInk) };
        var chevron = QuickIcon(_quickOutputs ? "\uE70E" : "\uE70D", 11, QuickInk);
        chevron.Margin = new Thickness(8, 0, 12, 0);
        DockPanel.SetDock(icon, Dock.Left); DockPanel.SetDock(chevron, Dock.Right);
        face.Children.Add(icon); face.Children.Add(chevron);
        face.Children.Add(QuickText(name, 12, opacity: 0.85, trim: true));
        var outputs = QuickButton(face, $"{Loc.T("选择声音输出", "Choose a sound output")}, {name}",
            () => { _quickOutputs = !_quickOutputs; Panel.Swap(QuickSize(), QuickView(), quiet: true); });
        outputs.Margin = new Thickness(6, 4, 2, 4);
        var row = new DockPanel { Height = 44 };
        DockPanel.SetDock(mixer, Dock.Right);
        row.Children.Add(mixer); row.Children.Add(outputs);
        return row;
    }

    private FrameworkElement OutputList()
    {
        var list = new StackPanel { Margin = new Thickness(6, 0, 6, 0) };
        foreach (var output in (Quick.Outputs ?? []).Take(MaxOutputs))
        {
            var row = new DockPanel { Height = 40 };
            var icon = new Border { Width = SliderIcon - 12, Margin = new Thickness(0, 0, 6, 0), Child = QuickIcon(OutputGlyph(output), 16, QuickInk) };
            DockPanel.SetDock(icon, Dock.Left);
            row.Children.Add(icon);
            if (output.Default)
            {
                var mark = QuickIcon("\uE73E", 14, QuickAccent);
                mark.Margin = new Thickness(0, 0, 13, 0);
                DockPanel.SetDock(mark, Dock.Right);
                row.Children.Add(mark);
            }
            var name = QuickText(output.Name, 12, output.Default ? FontWeights.SemiBold : null, trim: true);
            name.Margin = new Thickness(0, 0, 10, 0);
            row.Children.Add(name);
            list.Children.Add(QuickButton(row, output.Name, () =>
            {
                AudioMixer.SetDefaultOutput(output.Id);
                Quick.Outputs = Quick.Outputs?.Select(o => o with { Default = o.Id == output.Id }).ToList();
                _quickOutputs = false;
                Host.ReadDockStatusNow();
                Panel.Swap(QuickSize(), QuickView(), quiet: true);
            }, pressed: output.Default ? true : null));
        }
        return list;
    }

    private FrameworkElement ChipGrid()
    {
        // The outer half gaps hang over the grid's edges, so its tiles line up with the cards above.
        var chips = new UniformGrid { Columns = DockReplacementStatus.ChipColumns, Margin = new Thickness(-5, 0, -5, -10) };
        foreach (var chip in Chips()) chips.Children.Add(Chip(chip));
        return new Border { Child = chips };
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
        var tile = new Border { Height = 48, CornerRadius = new CornerRadius(TileRound), Background = lit ? QuickAccent : QuickTile, Child = QuickIcon(glyph, 18, lit ? IconOnAccent : QuickInk) };
        var name = QuickText(Loc.T(zh, en), 11, opacity: 0.85, trim: true);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        name.Height = 16;
        name.Margin = new Thickness(0, 6, 0, 0);
        var button = QuickButton(new StackPanel { Children = { tile, name } }, Loc.T(zh, en), act, pressed: on is null ? null : lit);
        button.SetValue(StateInsetProperty, new Thickness(0, 0, 0, 22));
        button.SetValue(StateRadiusProperty, new CornerRadius(TileRound));
        button.Height = 70;
        button.Margin = new Thickness(5, 0, 5, 10);
        button.ToolTip = Loc.T(zh, en);
        return button;
    }

    // Windows 11's Live captions app; false where this Windows has none.
    private static bool StartLiveCaptions()
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("LiveCaptions.exe") { UseShellExecute = true }); return true; }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

    // The link at the right; on a page at the left, with the page's own buttons across from it.
    private FrameworkElement QuickFooter(string link, Action open, bool page = false, IEnumerable<Button>? tools = null)
    {
        var footer = new DockPanel { Height = 32 };
        var gear = QuickIcon("\uE713", 14, QuickInk);
        gear.Margin = new Thickness(0, 0, 8, 0);
        var more = QuickButton(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 12, 0), Children = { gear, QuickText(link, 12, FontWeights.SemiBold) } }, link, open);
        DockPanel.SetDock(more, page ? Dock.Left : Dock.Right);
        footer.Children.Add(more);
        foreach (var tool in tools ?? []) { DockPanel.SetDock(tool, Dock.Right); footer.Children.Add(tool); }
        var note = QuickText(_quickNote, 11, opacity: 0.6, trim: true);
        note.Margin = new Thickness(4, 0, 0, 0);
        AutomationProperties.SetLiveSetting(note, AutomationLiveSetting.Polite);
        footer.Children.Add(note);
        return footer;
    }

    // --- Pages ---

    private double _pageScroll;

    private FrameworkElement Page(string zh, string en, FrameworkElement? header, IEnumerable<FrameworkElement> rows, string settings, string? more = null, IEnumerable<Button>? tools = null)
    {
        // Header, rows and footer fill the panel, so More settings stays in the bottom corner however few rows there are.
        var grid = new Grid { Height = QuickSize().H - 2 * DockReplacementPanels.Pad - 2 };
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });
        grid.RowDefinitions.Add(new RowDefinition());
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(32) });
        var top = new DockPanel();
        var back = QuickButton(QuickIcon("\uE72B", 14, QuickInk), Loc.T("返回", "Back"), () => Go(QuickPage.Main));
        back.Width = 36;
        DockPanel.SetDock(back, Dock.Left);
        top.Children.Add(back);
        if (header is not null) { DockPanel.SetDock(header, Dock.Right); top.Children.Add(header); }
        var title = QuickText(Loc.T(zh, en), 15, FontWeights.SemiBold);
        title.Margin = new Thickness(8, 0, 0, 0);
        top.Children.Add(title);
        grid.Children.Add(top);
        var list = new StackPanel();
        foreach (var row in rows) list.Children.Add(row);
        var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(0, 10, 0, 10), Focusable = false };
        // Drawn again (a device was found), it stays where it was scrolled to.
        double at = _pageScroll;
        scroll.Loaded += (_, _) => { scroll.ScrollToVerticalOffset(at); scroll.ScrollChanged += (_, e) => _pageScroll = e.VerticalOffset; };
        Grid.SetRow(scroll, 1);
        grid.Children.Add(scroll);
        var footer = QuickFooter(more ?? Loc.T("更多设置", "More settings"), () => QuickSystem.OpenSettings(settings), page: true, tools);
        Grid.SetRow(footer, 2);
        grid.Children.Add(footer);
        return grid;
    }

    private FrameworkElement Line(string text) => new Border { Height = DockReplacementStatus.PageRow, Padding = new Thickness(10, 0, 10, 0), Child = QuickText(text, 12, opacity: 0.65) };

    // A page's row: its icon in a rounded tile (lit when it is the one in use), its name over what it is, and an action or mark at the right.
    private Button PageRow(FrameworkElement icon, string title, string? line, FrameworkElement? right, Action click, bool active = false, bool? pressed = null)
    {
        var row = new DockPanel { Height = DockReplacementStatus.PageRow, Margin = new Thickness(6, 0, 10, 0) };
        var tile = IconTile(icon, active);
        DockPanel.SetDock(tile, Dock.Left);
        row.Children.Add(tile);
        if (right is not null) { DockPanel.SetDock(right, Dock.Right); row.Children.Add(right); }
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 8, 0) };
        words.Children.Add(QuickText(title, 13, active || line is not null ? FontWeights.SemiBold : null, trim: true));
        if (line is not null)
        {
            var under = QuickText(line, 11.5, opacity: 0.65, trim: true);
            under.Margin = new Thickness(0, 1, 0, 0);
            words.Children.Add(under);
        }
        row.Children.Add(words);
        return QuickButton(row, line is null ? title : $"{title}, {line}", click, pressed);
    }

    private Border IconTile(FrameworkElement icon, bool active = false) =>
        new() { Width = 34, Height = 34, CornerRadius = new CornerRadius(10), Background = active ? QuickAccent : QuickTile, Child = icon, VerticalAlignment = VerticalAlignment.Center };

    private Brush TileInk(bool active) => active ? IconOnAccent : QuickInk;

    private FrameworkElement RadioSwitch(bool on, RadioKind kind, string page)
    {
        var b = QuickButton(new Border { Padding = new Thickness(8, 0, 8, 0), Child = QuickToggle(on) }, kind == RadioKind.WiFi ? "Wi-Fi" : Loc.T("蓝牙", "Bluetooth"),
            () => Run(() => QuickSystem.SetRadio(kind, !on), page), pressed: on);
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
        var refresh = QuickButton(QuickIcon("\uE72C", 15, QuickInk), Loc.T("刷新", "Refresh"), () => LoadWifi(scan: true, keep: true));
        var speed = QuickButton(QuickIcon("\uEC4A", 16, QuickInk), Loc.T("测试网速", "Test internet speed"), QuickSystem.SpeedTest);
        refresh.Width = speed.Width = 36;
        refresh.ToolTip = Loc.T("刷新", "Refresh");
        speed.ToolTip = Loc.T("测试网速", "Test internet speed");
        refresh.IsEnabled = on;
        _wifiRefresh = refresh;
        ShowWifiScan();
        return Page("WLAN", "Wi-Fi", RadioSwitch(on, RadioKind.WiFi, "network-wifi"), rows, "network-wifi", Loc.T("更多 WLAN 设置", "More Wi-Fi settings"), [refresh, speed]);
    }

    private Button? _wifiRefresh;
    private int _wifiScans;

    // A scan takes some seconds: the refresh button turns meanwhile, and takes no second press.
    private void ShowWifiScan()
    {
        if (_wifiRefresh is not { Content: FrameworkElement icon } button) return;
        bool scanning = _wifiScans > 0;
        button.IsHitTestVisible = !scanning;
        button.Opacity = scanning ? 0.6 : 1;
        icon.RenderTransformOrigin = new Point(0.5, 0.5);
        var turn = new RotateTransform();
        icon.RenderTransform = turn;
        if (scanning && Soft.For(Host.Settings))
            turn.BeginAnimation(RotateTransform.AngleProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 360, TimeSpan.FromSeconds(1)) { RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever });
    }

    private string? _wifiOpen, _wifiAsk;

    // "Connect automatically" as ticked here: for a network Windows has not saved it waits for the connection, a saved one's is saved at once.
    private static readonly Dictionary<string, bool> WifiAutoChoice = [];
    private static bool WifiAuto(QuickSystem.WifiNetwork n) => WifiAutoChoice.TryGetValue(n.Ssid, out bool auto) ? auto : n.Auto;

    private async void FlipWifiAuto(QuickSystem.WifiNetwork n)
    {
        bool auto = WifiAutoChoice[n.Ssid] = !WifiAuto(n);
        if (!n.Saved || await Task.Run(() => WifiProfiles.SetAuto(n.Ssid, auto))) return;
        WifiAutoChoice.Remove(n.Ssid);
        _rowNote = (n.Ssid, Loc.T("未能更改自动连接", "Couldn't change auto-connect"), false);
        _quickRefresh?.Invoke();
    }
    private bool _rowMenuOpen;
    // The network being joined, until it is or Cancel is pressed.
    private (string Ssid, CancellationTokenSource Attempt)? _joining;

    // The clicked network has a line under it: Connect automatically, or its password.
    private bool WifiExpanded(QuickSystem.WifiNetwork n) => _wifiAsk == n.Ssid || (_wifiOpen == n.Ssid && !n.Connected && !RowBusy(n.Ssid));

    private string? RowNote(string id) => _rowNote is { } note && note.Id == id ? note.Text : null;
    private bool RowBusy(string id) => _rowNote is { Busy: true } note && note.Id == id;

    // How it ended; left out when the panel was reopened, or another row's turn began, meanwhile.
    private void EndRowNote(string id, string text)
    {
        if (RowBusy(id)) _rowNote = text.Length > 0 ? (id, text, false) : null;
    }


    // A network's row: its signal, its name over its state, and at the right Disconnect and its settings for the one in use, Connect for
    // the one clicked, with Connect automatically under it; a new secured network asks its password there. A right click has the same.
    private FrameworkElement WifiRow(QuickSystem.WifiNetwork n)
    {
        string caption = RowNote(n.Ssid) ?? (n.Connected ? n.Secured ? Loc.T("已连接，安全", "Connected, secured") : Loc.T("已连接", "Connected") : n.Secured ? Loc.T("安全", "Secured") : Loc.T("开放", "Open"));
        FrameworkElement? act = RowBusy(n.Ssid) ? _joining?.Ssid == n.Ssid ? PillButton(Loc.T("取消", "Cancel"), CancelJoin) : null
            : n.Connected ? InUse()
            : _wifiOpen == n.Ssid && _wifiAsk != n.Ssid ? PillButton(Loc.T("连接", "Connect"), () => JoinWifi(n, null), primary: true) : null;
        var head = PageRow(WifiFan(20, n.Bars, TileInk(n.Connected), n.Secured), n.Ssid, caption, act,
            () => { _wifiOpen = _wifiOpen == n.Ssid ? null : n.Ssid; _wifiAsk = null; Panel.Swap(QuickSize(), QuickView(), quiet: true); }, active: n.Connected);
        if (!RowBusy(n.Ssid)) head.ContextMenu = WifiMenu(n);
        // The bar never takes focus; the menu needs it, or a click elsewhere would not close it.
        head.ContextMenuOpening += (_, _) => { if (_statusButton is { } b && Window.GetWindow(b) is { } bar) DockAppWindows.Focus(new System.Windows.Interop.WindowInteropHelper(bar).Handle); };
        if (!WifiExpanded(n)) return head;
        if (_wifiAsk != n.Ssid) return new StackPanel { Children = { head, QuickCheck(Loc.T("自动连接", "Connect automatically"), WifiAuto(n), () => FlipWifiAuto(n)) } };
        var box = QuickPassword(Loc.T("网络安全密钥", "Network security key"));
        var join = PillButton(Loc.T("连接", "Connect"), () => JoinWifi(n, box.Password), primary: true);
        join.Margin = new Thickness(8, 0, 0, 0);
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) JoinWifi(n, box.Password); };
        DockPanel.SetDock(join, Dock.Right);
        box.Loaded += (_, _) => box.Focus();
        return new StackPanel { Children = { head, new DockPanel { Height = DockReplacementStatus.PageRow, Margin = new Thickness(52, 0, 10, 0), Children = { join, box } } } };

        FrameworkElement InUse()
        {
            var info = QuickButton(QuickIcon("\uE946", 16, QuickInk), Loc.T("属性", "Properties"), () => QuickSystem.OpenSettings("network-wifi"));
            info.Width = 32; info.Margin = new Thickness(4, 0, -6, 0);
            return new StackPanel { Orientation = Orientation.Horizontal, Children = { PillButton(Loc.T("断开连接", "Disconnect"), () => DisconnectWifi(n)), info } };
        }
    }

    // As Windows' own: what can be done with the network, Forget only for one it has saved.
    private ContextMenu WifiMenu(QuickSystem.WifiNetwork n)
    {
        var menu = DockReplacementWindow.DockMenus.Create();
        menu.Resources["DockMenuBack"] = new SolidColorBrush(_tint with { A = 255 });
        menu.Resources["DockMenuText"] = _ink;
        menu.Resources["DockMenuRim"] = MediaFill(0.14);
        menu.Resources["DockMenuHover"] = MediaFill(0.12);
        void Add(string text, Action click)
        {
            var item = new MenuItem { Header = text };
            item.Click += (_, _) => click();
            menu.Items.Add(item);
        }
        if (n.Connected) Add(Loc.T("断开连接", "Disconnect"), () => DisconnectWifi(n));
        else Add(Loc.T("连接", "Connect"), () => { _wifiOpen = n.Ssid; JoinWifi(n, null); });
        if (n.Connected || n.Saved) Add(Loc.T("属性", "Properties"), () => QuickSystem.OpenSettings("network-wifi"));
        if (n.Saved) Add(Loc.T("忘记", "Forget"), () => ForgetWifi(n));
        menu.Opened += (_, _) => _rowMenuOpen = true;
        menu.Closed += (_, _) => _rowMenuOpen = false;
        return menu;
    }

    private async void ForgetWifi(QuickSystem.WifiNetwork n)
    {
        _wifiOpen = _wifiAsk = null;
        bool done = await Task.Run(() => WifiProfiles.Forget(n.Ssid));
        _rowNote = done ? null : (n.Ssid, Loc.T("无法忘记此网络", "Couldn't forget this network"), false);
        // Windows leaves the network as it forgets it.
        await Task.Delay(500);
        Host.ReadDockStatusNow();
        LoadWifi(scan: false);
    }
    private async void JoinWifi(QuickSystem.WifiNetwork n, string? password)
    {
        _rowNote = (n.Ssid, Loc.T("正在连接…", "Connecting…"), true);
        _wifiAsk = null;
        bool auto = WifiAuto(n);
        using var attempt = new CancellationTokenSource();
        _joining = (n.Ssid, attempt);
        Panel.Swap(QuickSize(), QuickView(), quiet: true);
        Windows.Devices.WiFi.WiFiConnectionStatus status = default;
        try { status = await QuickSystem.JoinWifi(n.Ssid, password, auto, attempt.Token); }
        catch (OperationCanceledException) { }
        // Another network's turn may have begun meanwhile: what this one came to then changes only its own row.
        bool latest = _joining is null || _joining.Value.Attempt == attempt;
        if (_joining is { } now && now.Attempt == attempt) _joining = null;
        if (attempt.IsCancellationRequested)
        {
            if (latest) await QuickSystem.DisconnectWifi();
            EndRowNote(n.Ssid, "");
            Host.ReadDockStatusNow();
            LoadWifi(scan: false);
            return;
        }
        // Joining a network Windows has saved keeps what its profile says.
        bool saved = status != Windows.Devices.WiFi.WiFiConnectionStatus.Success || await Task.Run(() => WifiProfiles.SetAuto(n.Ssid, auto));
        EndRowNote(n.Ssid, status switch
        {
            Windows.Devices.WiFi.WiFiConnectionStatus.Success => saved ? "" : Loc.T("已连接，未能更改自动连接", "Connected; auto-connect not changed"),
            Windows.Devices.WiFi.WiFiConnectionStatus.InvalidCredential when password is not null => Loc.T("密码错误", "Wrong password"),
            Windows.Devices.WiFi.WiFiConnectionStatus.InvalidCredential => "",
            Windows.Devices.WiFi.WiFiConnectionStatus.NetworkNotAvailable => Loc.T("网络不可用", "Network not available"),
            Windows.Devices.WiFi.WiFiConnectionStatus.Timeout => Loc.T("连接超时", "Timed out"),
            _ => Loc.T("没有成功", "That didn't work"),
        });
        // A new secured network (or a wrong password) asks for its key in the row.
        if (latest && status == Windows.Devices.WiFi.WiFiConnectionStatus.InvalidCredential) { _wifiOpen = _wifiAsk = n.Ssid; }
        else if (latest && status == Windows.Devices.WiFi.WiFiConnectionStatus.Success) _wifiOpen = null;
        Host.ReadDockStatusNow();
        LoadWifi(scan: false);
    }

    private void CancelJoin()
    {
        if (_joining is not { } join) return;
        _joining = null;
        _rowNote = (join.Ssid, Loc.T("正在取消…", "Canceling…"), true);
        join.Attempt.Cancel();
        Panel.Swap(QuickSize(), QuickView(), quiet: true);
    }

    private async void DisconnectWifi(QuickSystem.WifiNetwork n)
    {
        _rowNote = (n.Ssid, Loc.T("正在断开…", "Disconnecting…"), true);
        Panel.Swap(QuickSize(), QuickView(), quiet: true);
        await QuickSystem.DisconnectWifi();
        _wifiOpen = null;
        await Task.Delay(500);
        EndRowNote(n.Ssid, "");
        Host.ReadDockStatusNow();
        LoadWifi(scan: false);
    }

    // keep: the list stays, and can be used, until the new one is there.
    private async void LoadWifi(bool scan, bool keep = false)
    {
        if (!keep) _wifiNetworks = null;
        if (scan) { _wifiScans++; ShowWifiScan(); }
        var found = await QuickSystem.WifiNetworks(scan);
        if (scan) { _wifiScans--; ShowWifiScan(); }
        _wifiNetworks = found;
        // Windows has these saved: what it says now counts.
        foreach (var n in found.Where(n => n.Saved)) WifiAutoChoice.Remove(n.Ssid);
        // A password being typed meanwhile is not wiped.
        if (keep && _wifiAsk is not null) return;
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
        if (on) rows = rows.Concat(NewBluetoothRows());
        return Page("蓝牙", "Bluetooth", RadioSwitch(on, RadioKind.Bluetooth, "bluetooth"), rows, "bluetooth", Loc.T("更多蓝牙设置", "More Bluetooth settings"));
    }

    // A device's row, as the Wi-Fi rows: Disconnect for a connected audio device, Connect for the one clicked. Windows connects other
    // devices (mice, keyboards) by itself when they wake, so theirs opens Bluetooth settings.
    private FrameworkElement BluetoothRow(QuickSystem.BluetoothItem d)
    {
        string caption = RowNote(d.Id) ?? (d.Connected ? Loc.T("已连接", "Connected") : Loc.T("已配对", "Paired"));
        Button? act = RowBusy(d.Id) ? null : d.Connected && d.Audio ? PillButton(Loc.T("断开连接", "Disconnect"), () => LinkBluetooth(d, false))
            : _btOpen == d.Id && !d.Connected ? d.Audio ? PillButton(Loc.T("连接", "Connect"), () => LinkBluetooth(d, true), primary: true)
                : PillButton(Loc.T("设置", "Settings"), () => QuickSystem.OpenSettings("bluetooth"))
            : null;
        var ink = TileInk(d.Connected);
        var icon = d.Audio ? QuickIcon("\uE7F6", 17, ink) : d.Phone ? QuickIcon("\uE8EA", 17, ink) : BluetoothRune(17, ink);
        return PageRow(icon, d.Name, caption, act, () => { _btOpen = _btOpen == d.Id ? null : d.Id; Panel.Swap(QuickSize(), QuickView(), quiet: true); }, active: d.Connected);
    }

    private async void LinkBluetooth(QuickSystem.BluetoothItem d, bool connect)
    {
        _rowNote = (d.Id, connect ? Loc.T("正在连接…", "Connecting…") : Loc.T("正在断开…", "Disconnecting…"), true);
        Panel.Swap(QuickSize(), QuickView(), quiet: true);
        bool done = await Task.Run(() => BluetoothAudioLink.Connect(d.Address, connect));
        _btOpen = null;
        // The link takes a moment to come up or go down.
        if (done) await Task.Delay(connect ? 2500 : 800);
        EndRowNote(d.Id, done ? "" : connect ? Loc.T("无法连接，请确认设备已开启", "Couldn't connect; is the device on?") : Loc.T("没有成功", "That didn't work"));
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
        var rows = choices.Select(c =>
        {
            bool now = current == c.To;
            return PageRow(ScreensIcon(c.To, TileInk(now)), Loc.T(c.Zh, c.En), null, now ? QuickIcon("\uE73E", 14, QuickAccent) : null, () =>
            {
                _quickNote = QuickSwitches.SetProjection(c.To) ? "" : Loc.T("没有第二个屏幕", "No second screen");
                Panel.Swap(QuickSize(), QuickView(), quiet: true);
            }, active: now, pressed: now ? true : null);
        });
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
            return PageRow(QuickIcon(tool.Glyph, 17, TileInk(on)), Loc.T(tool.Zh, tool.En), null, QuickToggle(on), async () =>
            {
                if (!tool.Set(!on)) QuickSystem.OpenSettings("easeofaccess");
                await Task.Delay(700);
                if (_quickPage == QuickPage.Access) Panel.Swap(QuickSize(), QuickView(), quiet: true);
            }, active: on, pressed: on);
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
        string output = OutputName ?? Loc.T("扬声器", "Speakers");
        var rows = new List<FrameworkElement> { MixerRow(QuickIcon(OutputGlyph(CurrentOutput), 17, QuickInk), output, AudioMixer.Level(), AudioMixer.Muted(),
            v => AudioMixer.SetLevel((float)v), AudioMixer.SetMuted) };
        rows.AddRange((_mixerApps ??= AudioMixer.Apps()).Select(a => MixerRow(
            a.Path is { } path && DockAppWindows.Icon(path, 48) is { } picture ? new Image { Source = picture, Width = 20, Height = 20 } : QuickIcon("\uE767", 17, QuickInk),
            a.Key == "system" ? Loc.T("系统声音", "System sounds") : a.Name, a.Level, a.Muted,
            v => AudioMixer.SetAppLevel(a.Key, (float)v), muted => AudioMixer.SetAppMuted(a.Key, muted))));
        rows.AddRange(SpatialRows());
        var mixer = QuickButton(QuickIcon("\uE713", 15, QuickInk), Loc.T("音量合成器设置", "Volume mixer settings"), () => QuickSystem.OpenSettings("apps-volume"));
        mixer.Width = 36;
        mixer.ToolTip = Loc.T("音量合成器设置", "Volume mixer settings");
        var page = Page("音量合成器", "Volume mixer", mixer, rows, "sound", Loc.T("更多音量设置", "More volume settings"));
        _mixerApps = null;
        return page;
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
    };

    private Button QuickButton(FrameworkElement content, string name, Action click, bool? pressed = null)
    {
        var button = PreviewButton(name, content);
        button.Click += (_, _) => click();
        button.Focusable = true;
        if (pressed is { } p) AutomationProperties.SetHelpText(button, p ? Loc.T("开启", "On") : Loc.T("关闭", "Off"));
        return button;
    }

    private const double SliderIcon = 48, TileRound = 14;

    // A slider row: its glyph (a button with `glyphClick`), the track, and its value in percent; drags and arrow keys set the value.
    private FrameworkElement SliderRow(string glyph, double glyphSize, string name, double value, Action<double> set, Action? glyphClick = null, string? caption = null, bool wheel = false)
    {
        var row = new DockPanel { Height = caption is null ? 44 : DockReplacementStatus.PageRow, Background = Brushes.Transparent };
        FrameworkElement icon = QuickIcon(glyph, glyphSize, QuickInk);
        if (glyphClick is not null) { icon = QuickButton(icon, Loc.T("静音", "Mute"), glyphClick); icon.Width = SliderIcon - 12; icon.Margin = new Thickness(6, 4, 6, 4); }
        else icon = new Border { Width = SliderIcon, Child = icon };
        DockPanel.SetDock(icon, Dock.Left);
        row.Children.Add(icon);
        var (slider, percent) = QuickSlider(caption is null ? name : $"{name} · {caption}", value, set);
        if (wheel) WheelSets(row, slider);
        percent.Margin = new Thickness(0, 0, 14, 0);
        DockPanel.SetDock(percent, Dock.Right);
        row.Children.Add(percent);
        if (caption is null) { row.Children.Add(slider); return row; }
        slider.Height = 20;
        row.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { QuickText(caption, 12, trim: true), slider } });
        return row;
    }

    // The wheel over `row` moves `slider` 2% a notch, before the panel can scroll. A touchpad sends parts of a notch; they add up to a whole one.
    private static void WheelSets(UIElement row, Slider slider)
    {
        int rest = 0;
        row.PreviewMouseWheel += (_, e) =>
        {
            e.Handled = true;
            if (Math.Sign(e.Delta) != Math.Sign(rest)) rest = 0;
            rest += e.Delta;
            int notches = rest / Mouse.MouseWheelDeltaForOneLine;
            rest -= notches * Mouse.MouseWheelDeltaForOneLine;
            if (notches != 0) slider.Value += notches * slider.SmallChange;
        };
    }

    // An app in the mixer: its icon, its name over its track, and its value.
    // Its icon mutes it, as does the slider at 0; moved up again, it sounds again.
    private FrameworkElement MixerRow(FrameworkElement icon, string name, double value, bool muted, Action<double> set, Action<bool> mute)
    {
        var row = new DockPanel { Height = DockReplacementStatus.PageRow, Margin = new Thickness(6, 0, 10, 0) };
        var badge = new Border
        {
            Width = 17, Height = 17, CornerRadius = new CornerRadius(8.5), Margin = new Thickness(0, 0, -4, -4), Background = new SolidColorBrush(_tint with { A = 255 }),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Child = QuickIcon("\uE74F", 10.5, QuickInk),
        };
        Slider slider = null!;
        double heard = Silent(value) ? 0.25 : value;
        Button tile = null!;
        tile = QuickButton(new Grid { Width = 34, Height = 34, Children = { IconTile(icon), badge } }, name, () =>
        {
            // Turned down to 0, it comes back at what it was.
            if (muted && Silent(slider.Value)) slider.Value = heard;
            else { mute(!muted); Show(!muted); }
        });
        tile.Width = tile.Height = 34;
        DockPanel.SetDock(tile, Dock.Left);
        row.Children.Add(tile);
        (slider, var percent) = QuickSlider(name, value, v =>
        {
            set(v);
            if (!Silent(v)) heard = v;
            if (Silent(v) != muted) { mute(Silent(v)); Show(Silent(v)); }
        });
        Show(muted || Silent(value));
        DockPanel.SetDock(percent, Dock.Right);
        row.Children.Add(percent);
        slider.Height = 20;
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0) };
        words.Children.Add(QuickText(name, 12, trim: true));
        words.Children.Add(slider);
        row.Children.Add(words);
        return row;

        static bool Silent(double level) => Math.Round(level * 100) <= 0;
        void Show(bool silent)
        {
            muted = silent;
            badge.Visibility = silent ? Visibility.Visible : Visibility.Collapsed;
            icon.Opacity = silent ? 0.45 : 1;
            string act = silent ? Loc.T("取消静音", "Unmute") : Loc.T("静音", "Mute");
            tile.ToolTip = act;
            AutomationProperties.SetName(tile, $"{act} {name}");
        }
    }

    private (Slider Slider, TextBlock Percent) QuickSlider(string name, double value, Action<double> set)
    {
        var slider = new Slider
        {
            Minimum = 0, Maximum = 1, Value = Math.Clamp(value, 0, 1), SmallChange = 0.02, LargeChange = 0.1, VerticalAlignment = VerticalAlignment.Center,
            IsMoveToPointEnabled = true, Template = SliderTemplate(), FocusVisualStyle = SliderFocus(),
        };
        AutomationProperties.SetName(slider, name);
        static string Words(double v) => $"{Math.Round(v * 100)}%";
        var percent = QuickText(Words(slider.Value), 12, opacity: 0.65);
        percent.Width = 42;
        percent.TextAlignment = TextAlignment.Right;
        slider.ValueChanged += (_, e) => { percent.Text = Words(e.NewValue); set(e.NewValue); };
        return (slider, percent);
    }
}
