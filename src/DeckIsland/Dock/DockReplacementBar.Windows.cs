using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;
using DeckIsland.Core;
using DeckIsland.Native;
using B = DeckIsland.Core.DockReplacementWindowsButtons;

namespace DeckIsland;

// Windows' buttons on the bar (Step 23), after Crest's SysItems.tsx: Search, Task view, Windows widgets, the On-Screen Keyboard and
// the notification centre open Windows' own; Show desktop is a narrow sliver; the input language, the privacy icons, the theme, Do
// not disturb, the desktop's icons, the Recycle Bin, Eject and the hotspot show Windows' state, read as the button comes and as the
// pointer comes over it (at most every 2 s), a few of them on a timer while they show. Recently opened and Eject open menus (the
// window's), the Recycle Bin its confirmation.
internal sealed partial class DockReplacementBar
{
    private readonly Dictionary<string, Action> _windowsRead = [];

    private FrameworkElement WindowsButton(string sys) => sys switch
    {
        "desktop" => Slot(DockItemInfo.Name("sys:desktop"),
            new Border { Width = 1, Height = Math.Round(_icon * 0.75), Background = _ink, Opacity = 0.35, HorizontalAlignment = HorizontalAlignment.Left },
            width: (int)Math.Round(_icon / 2.0 + 8)),
        "input" => InputButton(),
        "privacy" => PrivacyButton(),
        "theme" => Stateful(sys, Glyph("", _icon * 0.75), (face, set) =>
        {
            bool dark = SettingsPalette.IsDark(SettingsTheme.System);
            face.Text = dark ? "" : "";
            set(B.ThemeName(dark, Loc.T));
        }),
        "dnd" => Stateful(sys, Glyph(DockItemInfo.Glyph("sys:dnd"), _icon * 0.75), (face, set) =>
        {
            bool on = QuickSystem.DoNotDisturbOn();
            face.Opacity = on ? 1 : B.Dim;
            set(B.DndName(on, Loc.T));
        }),
        "deskicons" => Stateful(sys, Glyph(DockItemInfo.Glyph("sys:deskicons"), _icon * 0.75), (face, set) =>
        {
            bool shown = QuickSystem.DesktopIconsShown();
            face.Opacity = shown ? 1 : B.Dim;
            set(B.DeskIconsName(shown, Loc.T));
        }),
        "recycle" => Stateful(sys, Glyph(DockItemInfo.Glyph("sys:recycle"), _icon * 0.75), (face, set) =>
        {
            long items = WindowsButtons.RecycleBin()?.Items ?? 0;
            face.Opacity = items > 0 ? 1 : 0.7;
            set(B.RecycleName(items, Loc.T));
        }, every: TimeSpan.FromSeconds(5)),
        "eject" => Stateful(sys, Glyph(DockItemInfo.Glyph("sys:eject"), _icon * 0.75), (face, set) =>
        {
            int drives = WindowsButtons.Removables().Count;
            face.Opacity = drives > 0 ? 1 : B.Dim;
            set(B.EjectName(drives, Loc.T));
        }),
        "hotspot" => HotspotButton(),
        _ => Slot(DockItemInfo.Name("sys:" + sys), Glyph(DockItemInfo.Glyph("sys:" + sys), _icon * 0.75), plate: true),
    };

    // A button whose look follows Windows: `read` sets the face and the name, as the button comes, as the pointer comes over it
    // (at most every HoverGap), on `every` while it shows, and after a click (RereadWindows).
    private FrameworkElement Stateful(string sys, TextBlock face, Action<TextBlock, Action<string>> read, TimeSpan? every = null)
    {
        var item = Slot(DockItemInfo.Name("sys:" + sys), face, plate: true);
        var button = ButtonOf(item);
        var at = DateTime.MinValue;
        void Read()
        {
            at = DateTime.UtcNow;
            read(face, name => { if (button is not null) { AutomationProperties.SetName(button, name); button.ToolTip = name; } });
        }
        _windowsRead[sys] = Read;
        item.MouseEnter += (_, _) => { if (DateTime.UtcNow - at >= B.HoverGap) Read(); };
        Repeat(item, Read, every);
        Read();
        return item;
    }

    // Runs `read` on `every` while the item is on the bar.
    private void Repeat(FrameworkElement item, Action read, TimeSpan? every)
    {
        if (every is not { } interval) return;
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = interval };
        timer.Tick += (_, _) => read();
        item.Loaded += (_, _) => timer.Start();
        item.Unloaded += (_, _) => timer.Stop();
    }

    private static Button? ButtonOf(DependencyObject element) => element as Button
        ?? LogicalTreeHelper.GetChildren(element).OfType<DependencyObject>().Select(ButtonOf).FirstOrDefault(b => b is not null);

    /// <summary>Reads a Windows button's state again, after a click changed it.</summary>
    public void RereadWindows(string sys) { if (_windowsRead.TryGetValue(sys, out var read)) read(); }

    // The input language, as Windows' indicator by the tray: the language over the region, following the window in front; nothing
    // while Windows has one layout and it is not Chinese, Japanese or Korean.
    private FrameworkElement InputButton()
    {
        var top = Text("", 10.5);
        var bottom = Text("", 10.5);
        foreach (var line in new[] { top, bottom }) { line.FontWeight = FontWeights.Medium; line.LineHeight = 13; }
        var lines = new StackPanel { Children = { top, bottom } };
        var item = Slot(DockItemInfo.Name("sys:input"), lines, width: (int)_icon + 16, plate: true);
        var button = ButtonOf(item);
        void Read()
        {
            var (tag, layouts) = WindowsButtons.Input();
            var shown = B.InputLines(tag, layouts);
            item.Visibility = shown is null ? Visibility.Collapsed : Visibility.Visible;
            if (shown is not { } l) return;
            (top.Text, bottom.Text) = l;
            if (button is not null) AutomationProperties.SetName(button, $"{DockItemInfo.Name("sys:input")}: {CultureInfo.GetCultureInfo(tag).DisplayName}");
        }
        _windowsRead["input"] = Read;
        Repeat(item, Read, TimeSpan.FromSeconds(1));
        Read();
        return item;
    }

    // The microphone, the camera and the location while an app uses them; nothing while none is. A click opens the first one's
    // privacy page.
    private FrameworkElement PrivacyButton()
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var item = Slot(DockItemInfo.Name("sys:privacy"), row, plate: true);
        var button = ButtonOf(item);
        void Read()
        {
            var (mic, camera, location) = WindowsButtons.Privacy();
            var parts = new List<(string Glyph, string Name)>();
            if (mic) parts.Add(("", Loc.T("麦克风正在使用", "Microphone in use")));
            if (camera) parts.Add(("", Loc.T("摄像头正在使用", "Camera in use")));
            if (location) parts.Add(("", Loc.T("位置正在使用", "Location in use")));
            item.Visibility = parts.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
            row.Children.Clear();
            foreach (var (glyph, _) in parts) row.Children.Add(Glyph(glyph, _icon * 0.7));
            if (button?.Content is Grid grid) grid.Width = Math.Max(1, parts.Count) * _icon * 0.7 + 16;
            if (button is not null) AutomationProperties.SetName(button, string.Join(", ", parts.Select(p => p.Name)));
            PrivacyFirst = mic ? "privacy-microphone" : camera ? "privacy-webcam" : "privacy-location";
        }
        _windowsRead["privacy"] = Read;
        Repeat(item, Read, TimeSpan.FromSeconds(2));
        Read();
        return item;
    }

    private string PrivacyFirst { get; set; } = "privacy-microphone";
    private bool _recycleByKeyboard;

    // The mobile hotspot: full while on, dimmed while off or unusable, pulsing while Windows switches it or a click waits.
    private DockHotspotState _hotspot;
    private bool _hotspotAsking;

    private FrameworkElement HotspotButton()
    {
        var face = Glyph(DockItemInfo.Glyph("sys:hotspot"), _icon * 0.75);
        var item = Stateful("hotspot", face, (f, set) =>
        {
            var (state, clients) = WindowsButtons.Hotspot();
            _hotspot = state;
            Pulse(f, _hotspotAsking || state == DockHotspotState.Turning, state == DockHotspotState.On ? 1 : B.Dim);
            set(B.HotspotName(state, clients, Loc.T));
        });
        // Windows turns it off by itself after a while without devices: read every minute while it is on.
        Repeat(item, () => { if (_hotspot is DockHotspotState.On or DockHotspotState.Turning) RereadWindows("hotspot"); }, B.HotspotEvery);
        return item;
    }

    private void Pulse(UIElement face, bool pulsing, double rest)
    {
        if (!pulsing || ReducedMotion)
        {
            face.BeginAnimation(OpacityProperty, null);
            face.Opacity = pulsing ? 0.6 : rest;
            return;
        }
        face.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(1, B.Dim, TimeSpan.FromMilliseconds(700))
        { AutoReverse = true, RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever });
    }

    /// <summary>What a Windows button does when clicked; Recently opened and Eject open the window's menus instead.</summary>
    public void WindowsClick(string sys, FrameworkElement element)
    {
        switch (sys)
        {
            case "search": DockShell.OpenSearch(); break;
            case "taskview": WindowsButtons.TaskView(); break;
            case "widgets": WindowsButtons.Widgets(); break;
            case "desktop": DockShell.ToggleDesktop(); break;
            case "input": WindowsButtons.InputSwitcher(); break;
            case "keyboard": WindowsButtons.OnScreenKeyboard(); break;
            case "notifications": WindowsButtons.NotificationCentre(); break;
            case "privacy": QuickSystem.OpenSettings(PrivacyFirst); break;
            case "theme":
                if (!WindowsButtons.SetDark(!SettingsPalette.IsDark(SettingsTheme.System))) Say(element, Loc.T("没有成功", "That didn't work"));
                RereadWindows("theme");
                break;
            case "dnd":
                if (!QuickSystem.SetDoNotDisturb(!QuickSystem.DoNotDisturbOn())) Say(element, Loc.T("没有成功", "That didn't work"));
                RereadWindows("dnd");
                break;
            case "deskicons":
                QuickSystem.ToggleDesktopIconsShown();
                Dispatcher.BeginInvoke(() => RereadWindows("deskicons"), DispatcherPriority.Background);
                break;
            case "recycle":
                _recycleByKeyboard = element.IsKeyboardFocusWithin;
                Panel.Toggle("recycle", element, B.RecycleSize, RecycleView, focus: _recycleByKeyboard);
                break;
            case "hotspot": _ = SwitchHotspot(element); break;
            case "power": TogglePower(element); break;
        }
    }

    private async Task SwitchHotspot(FrameworkElement element)
    {
        if (B.HotspotOpens(_hotspot)) { QuickSystem.OpenSettings("network-mobilehotspot"); return; }
        _hotspotAsking = true;
        RereadWindows("hotspot");
        bool ok = await QuickSystem.SetHotspot(_hotspot != DockHotspotState.On);
        _hotspotAsking = false;
        if (!ok) Say(element, Loc.T("没有成功", "That didn't work"));
        RereadWindows("hotspot");
    }

    /// <summary>A note over a button for a moment, as Crest's label over the bar: what a click did, or what went wrong.</summary>
    public void Say(FrameworkElement element, string text)
    {
        var tip = new ToolTip { Content = text, PlacementTarget = element, Placement = _settings.Edge == DockEdge.Top ? PlacementMode.Bottom : PlacementMode.Top, IsOpen = true };
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
        timer.Tick += (_, _) => { timer.Stop(); tip.IsOpen = false; };
        timer.Start();
    }

    // The Recycle Bin's confirmation, as Crest's RecyclePanel: the bin in a red circle, what emptying frees and how many items go for
    // good, a link that opens it in File Explorer, and the red button that alone empties it, over Cancel, where the keyboard lands.
    private FrameworkElement RecycleView()
    {
        var (items, bytes) = WindowsButtons.RecycleBin() ?? (0, 0);
        var red = Color.FromRgb(0xFF, 0x45, 0x3A);
        var root = new DockPanel { Margin = new Thickness(24 - DockReplacementPanels.Pad) };

        var head = new StackPanel { Orientation = Orientation.Horizontal };
        var bin = QuickGlyph(DockItemInfo.Glyph("sys:recycle"), 24, new SolidColorBrush(red));
        bin.HorizontalAlignment = HorizontalAlignment.Center;
        head.Children.Add(new Border { Width = 56, Height = 56, CornerRadius = new CornerRadius(28), Background = new SolidColorBrush(Color.FromArgb(0x26, red.R, red.G, red.B)), Child = bin });
        var titles = new StackPanel { Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        titles.Children.Add(QuickText(items > 0 ? Loc.T("清空回收站？", "Empty Recycle Bin?") : Loc.T("回收站", "Recycle Bin"), 17, FontWeights.SemiBold, trim: true));
        if (items > 0) titles.Children.Add(QuickText(Loc.T($"释放 {B.Size(bytes, CultureInfo.CurrentCulture)}", $"Frees {B.Size(bytes, CultureInfo.CurrentCulture)}"), 13, opacity: 0.7));
        head.Children.Add(titles);
        DockPanel.SetDock(head, Dock.Top);
        root.Children.Add(head);

        var warning = QuickText(B.EmptyWarning(items, Loc.T), 13, opacity: 0.7);
        warning.TextWrapping = TextWrapping.Wrap;
        warning.Margin = new Thickness(0, 16, 0, 0);
        DockPanel.SetDock(warning, Dock.Top);
        root.Children.Add(warning);
        var open = QuickButton(QuickText(Loc.T("在文件资源管理器中打开", "Open in File Explorer"), 12, FontWeights.Medium), Loc.T("在文件资源管理器中打开", "Open in File Explorer"),
            () => { Panel.Close(); DockShell.OpenRecycleBin(); });
        ((TextBlock)open.Content).Foreground = new SolidColorBrush(AccentColor);
        open.HorizontalAlignment = HorizontalAlignment.Left;
        open.Margin = new Thickness(0, 6, 0, 0);
        DockPanel.SetDock(open, Dock.Top);
        root.Children.Add(open);

        var empty = PillButton(Loc.T("清空回收站", "Empty Recycle Bin"), () =>
        {
            Panel.Close();
            _ = Task.Run(WindowsButtons.EmptyRecycleBin).ContinueWith(_ => Dispatcher.BeginInvoke(() => RereadWindows("recycle")));
        }, tint: red);
        var cancel = PillButton(Loc.T("取消", "Cancel"), Panel.Close);
        foreach (var b in new[] { empty, cancel }) { b.Height = 44; b.HorizontalAlignment = HorizontalAlignment.Stretch; }
        empty.IsEnabled = items > 0;
        cancel.Margin = new Thickness(0, 8, 0, 0);
        var buttons = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Children = { empty, cancel } };
        cancel.Loaded += (_, _) => { if (_recycleByKeyboard) cancel.Focus(); };
        root.Children.Add(buttons);
        return root;
    }
}
