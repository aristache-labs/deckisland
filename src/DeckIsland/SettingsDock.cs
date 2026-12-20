using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using DeckIsland.Core;

namespace DeckIsland;

// DeckIsland Dock's page. The switch is an island setting (DeckSettings.DockEnabled); everything else on the page is the dock's
// own, kept in dock-replacement.json (App.DockReplacement), never in DeckSettings. Every setting has an info tip.
public sealed partial class SettingsWindow
{
    // DockSettingsPage is the General page (it holds the switch); the other sections follow the last fixed page.
    internal const int DockSettingsPage = 29, DockItemsPage = 44, DockWidgetsPage = 45, DockAppsPage = 46, DockAppearancePage = 47;

    private static bool IsDockPage(int page) => page is DockSettingsPage or DockItemsPage or DockWidgetsPage or DockAppsPage or DockAppearancePage;

    private void DockSettings(DockSection section)
    {
        DockPage(section);
    }

    // An item dragged on the live bar: Items shows where it went at once, as Crest's.
    private void DockEditedOnBar() { if (_page == DockItemsPage) ShowPage(_page); }

    private void DockEdit(Action<DockReplacementSettings> change, bool rebuild = false)
    {
        // The page shows the edit even if something that follows the settings fails; that failure is still recorded.
        try { _app.DockReplacement.Edit(change); }
        finally { if (rebuild) ShowPage(_page); }
    }

    // A caution under a row, as Crest's General warnings.
    private TextBlock DockCaution(string text)
    {
        var line = DockCaption("⚠ " + text); line.Foreground = UI.Brush(DockWarning); line.Margin = new Thickness(0, 0, 0, 8);
        return line;
    }

    private TextBlock DockCaption(string text)
    {
        var line = TextLine(text, 11.5, TextSecondary); line.TextWrapping = TextWrapping.Wrap; line.Margin = new Thickness(0, 2, 0, 0);
        return line;
    }

    // The label and its description at the left, the control at the right.
    private FrameworkElement DockSwitch(string title, bool value, Action<bool> set, string? description = null, bool rebuild = false, bool enabled = true)
    {
        var box = new CheckBox { Style = (Style)FindResource("SettingsToggle"), IsChecked = value, Padding = new Thickness(0), IsEnabled = enabled };
        AutomationProperties.SetName(box, title);
        box.Checked += (_, _) => DockEdit(_ => set(true), rebuild); box.Unchecked += (_, _) => DockEdit(_ => set(false), rebuild);
        return Row(title, box, description is null ? null : DockCaption(description));
    }

    private FrameworkElement DockChoice<T>(string title, T value, Action<T> set, string? description, Func<T, string> name) where T : struct, Enum
    {
        var options = Enum.GetValues<T>();
        var combo = ProfileCombo(title, options.Select(name).ToList(), Array.IndexOf(options, value), i => DockEdit(_ => set(options[i])));
        return Row(title, combo, description is null ? null : DockCaption(description));
    }

    // A segmented choice, as the preview's chips: every option visible, the chosen one raised.
    private FrameworkElement DockSegment<T>(string title, T value, Action<T> set, string? description, Func<T, string> name, double width, int columns, bool rebuild = false) where T : struct, Enum
    {
        var options = Enum.GetValues<T>();
        bool preview = typeof(T) == typeof(DockBarShape) || typeof(T) == typeof(DockIndicator);
        var grid = new UniformGrid { Columns = columns, Width = width };
        foreach (var option in options)
        {
            var choice = new RadioButton { Style = (Style)FindResource("SettingsSegment"), Content = name(option), IsChecked = option.Equals(value), GroupName = "Dock" + title };
            if (preview)
            {
                choice.Style = (Style)FindResource("SettingsTile");
                choice.Margin = new Thickness(4);
                choice.Content = DockOptionPreview(option, name(option));
            }
            AutomationProperties.SetName(choice, name(option));
            choice.Checked += (_, _) => DockEdit(_ => set(option), rebuild);
            grid.Children.Add(choice);
        }
        if (preview)
        {
            grid.Width = double.NaN;
            grid.HorizontalAlignment = HorizontalAlignment.Left;
            var panel = new StackPanel { Margin = new Thickness(0, 12, 0, 8), Children = { TextLine(title, 14, TextPrimary, FontWeights.SemiBold), grid } };
            panel.SizeChanged += (_, e) =>
            {
                grid.Columns = e.NewSize.Width < columns * 124 ? 2 : columns;
                grid.Width = Math.Min(e.NewSize.Width, grid.Columns * 168);
            };
            return panel;
        }
        return Row(title, SegmentBorder(grid), description is null ? null : DockCaption(description));
    }

    private FrameworkElement DockSlider(string title, int value, int min, int max, Action<int> set, string unit, string? help = null) =>
        SliderRow(title, value, min, max, 1, unit, v => DockEdit(_ => set((int)v)), help);

    private FrameworkElement DockNote(string title, string description) => Row(title, new TextBlock(), DockCaption(description));

    // Built here, not with Group: a card page's rows are reshaped to put the control beside the label, and Crest's sit at the right edge.
    private void DockCard(IEnumerable<FrameworkElement> rows)
    {
        var body = new StackPanel { Margin = new Thickness(_referenceLayout ? 24 : 20, 2, _referenceLayout ? 24 : 20, 2) };
        foreach (var row in rows)
        {
            if (body.Children.Count > 0) body.Children.Add(Divide());
            body.Children.Add(row);
        }
        Outer.Children.Add(new Border
        {
            Background = UI.Brush(_palette.Card), BorderBrush = UI.Brush(_palette.Border), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(_referenceLayout ? 16 : 12), Margin = new Thickness(0, 0, 0, _referenceLayout ? 24 : 20), Child = body,
            Tag = _referenceLayout ? ReferenceCardTag : null,
        });
    }

    private void DockPage(DockSection section)
    {
        var d = _app.DockReplacement.Settings;
        switch (section)
        {
            case DockSection.General: DockGeneral(d); break;
            case DockSection.Items: DockItems(d); break;
            case DockSection.Widgets: DockWidgetsPageRows(d); break;
            case DockSection.Apps: DockApps(d); break;
            case DockSection.Appearance: DockAppearance(d); break;
        }
        if (_app.DockReplacement.Error is { } error) DockCard([Row(error, new TextBlock())]);
    }

    private void DockGeneral(DockReplacementSettings d)
    {
        var session = _app.DockReplacement;
        string Style(DockStatusStyle style) => style == DockStatusStyle.Apple ? Loc.T("iPhone 和 Mac", "iPhone and Mac") : style.ToString();
        var rows = new List<FrameworkElement>
        {
            DockSwitch(Loc.T("启用 Dock", "Turn on the dock"), S.DockEnabled, v => Change(s => s.DockEnabled = v),
                Loc.T("隐藏 Windows 任务栏，并在每个显示器上显示 DeckIsland 的。关闭，或 DeckIsland 退出时，Windows 任务栏会恢复。按 Ctrl+Alt+Shift+Q 可随时恢复。",
                    "Hides the Windows taskbar and shows DeckIsland's on every display. Turned off, or when DeckIsland ends, the Windows one comes back. Press Ctrl+Alt+Shift+Q at any time to restore it.")),
            DockSwitch(Loc.T("自动隐藏", "Auto-hide"), d.AutoHide, v => d.AutoHide = v,
                Loc.T("窗口碰到栏（例如最大化的窗口）时，栏滑走；指针碰到屏幕边缘时，栏回来。",
                    "The bar slides away when a window touches it, for example a maximized one, and comes back when the pointer touches its screen edge."), rebuild: true),
        };
        if (_app.DockSlideBlocked)
            rows.Add(DockCaution(Loc.T("在一个屏幕上栏无法滑走：那里的工作区在边缘之前结束，或边缘外还有另一个屏幕。",
                "On one screen the bar cannot slide away: its work area ends before the edge, or another screen lies beyond it.")));
        if (_app.DockReserveFailed)
            rows.Add(DockCaution(Loc.T("另一个程序占用了 Windows 任务栏的位置：栏没有保留空间，最大化的窗口会伸到它下面。",
                "Another program holds the Windows taskbar's place: the bar keeps no room, and maximized windows reach under it.")));
        if (d.AutoHide)
        {
            rows.Add(DockSwitch(Loc.T("始终隐藏", "Always hide"), d.AlwaysHide, v => d.AlwaysHide = v,
                Loc.T("栏一直隐藏，直到指针碰到屏幕边缘。", "The bar stays hidden until the pointer touches its screen edge.")));
            rows.Add(DockSegment(Loc.T("隐藏和显示", "Hide and show"), d.HideMotion, v => d.HideMotion = v, null,
                m => m == DockHideMotion.Slide ? Loc.T("滑动", "Slide") : Loc.T("滑动并淡入淡出", "Slide and fade"), 240, 2));
            if (d.Displays == DockDisplays.All)
                rows.Add(DockSwitch(Loc.T("只在当前屏幕自动隐藏", "Auto-hide on the active screen only"), d.AutoHideOnlyOnActiveScreen, v => d.AutoHideOnlyOnActiveScreen = v,
                    Loc.T("只有当前使用的屏幕上的栏会隐藏。", "Only the bar on the screen you are using hides.")));
        }
        rows.Add(DockSwitch(Loc.T("窗口动画", "Window animation"), d.WindowAnimation == DockWindowAnimation.Genie,
            v => d.WindowAnimation = v ? DockWindowAnimation.Genie : DockWindowAnimation.Off,
            Loc.T("从栏上最小化和还原的窗口会缩进图标并从中展开。", "Windows you minimize and restore from the bar shrink into their icon and grow out of it.")));
        rows.Add(DockSwitch(Loc.T("切换面板动画", "Animate switching panels"), d.PanelGlide, v => d.PanelGlide = v,
            Loc.T("打开另一个面板时，已打开的面板淡出，新面板弹出。关闭后立即切换。", "When you open another panel, the open one fades out and the new one springs in. Off, it switches at once.")));
        rows.Add(DockSwitch(Loc.T("在栏上使用 Windows 快捷键", "Windows keys on the bar"), d.WindowsKeys, v => d.WindowsKeys = v,
            Loc.T("Win+1 到 Win+9 和 Win+0 打开栏上的应用，Win+T 移动到应用，Win+B 移动到通知区域。开启或关闭会重启 Windows 资源管理器，可能会关闭已打开的文件资源管理器窗口。",
                "Win+1 to Win+9 and Win+0 open the bar's apps, Win+T moves to its apps and Win+B to the notification area. Turning this on or off restarts Windows Explorer, which may close open File Explorer windows.")));
        if (d.WindowsKeys && _app.DockKeysFailed)
            rows.Add(DockCaution(Loc.T("DeckIsland 无法接管这些按键，它们仍归 Windows。", "DeckIsland could not take these keys; they stay with Windows.")));
        var displays = new List<FrameworkElement>();
        displays.Add(DockSwitch(Loc.T("在所有显示器上显示", "Show on all displays"), d.Displays == DockDisplays.All,
            v => d.Displays = v ? DockDisplays.All : DockDisplays.Main,
            Loc.T("关闭后只在主显示器上显示。", "Off, the bar is only on the main display."), rebuild: true));
        if (d.Displays == DockDisplays.All)
        {
            displays.Add(DockChoice(Loc.T("应用显示位置", "Show apps on"), d.AppsOn, v => d.AppsOn = v,
                Loc.T("每个栏显示哪些显示器上的应用。", "Whose apps each bar shows."), a => a switch
                {
                    DockAppsOn.OwnMonitor => Loc.T("窗口所在屏幕", "Own monitor"),
                    DockAppsOn.MainAndOwnMonitor => Loc.T("主屏幕和窗口所在屏幕", "Main and own monitor"),
                    _ => Loc.T("所有屏幕", "All monitors"),
                }));
            displays.Add(DockSwitch(Loc.T("所有栏上显示时钟", "Clock on every taskbar"), d.ClockOnAllBars, v => d.ClockOnAllBars = v,
                Loc.T("关闭后只有主显示器的栏显示时钟。", "Off, only the main display's bar shows the clock.")));
        }
        rows.Add(DockSwitch(Loc.T("应用闪烁提示", "Show flashing on apps"), d.Flashing, v => d.Flashing = v,
            Loc.T("应用需要你注意时，它的按钮会闪烁。", "An app's button flashes when it needs your attention.")));
        rows.Add(DockSwitch(Loc.T("鼠标滚轮调节音量", "Mouse wheel changes the volume"), d.WheelVolume, v => d.WheelVolume = v,
            Loc.T("在应用上调节它自己的音量，其他位置调节 Windows 音量。在状态上始终调节 Windows 音量。",
                "Over an app its own, elsewhere Windows' volume. Over Status always.")));
        rows.Add(DockChoice(Loc.T("双击空白区域", "Double click on empty space"), d.EmptySpaceDoubleClick, v => d.EmptySpaceDoubleClick = v, null, a => a switch
        {
            DockEmptySpaceAction.ShowDesktop => Loc.T("显示桌面", "Show desktop"),
            DockEmptySpaceAction.TaskManager => Loc.T("任务管理器", "Task Manager"),
            _ => Loc.T("无", "Nothing"),
        }));
        var status = new List<FrameworkElement>();
        status.Add(DockSwitch(Loc.T("电池百分比", "Battery percentage"), d.BatteryPercentage, v => d.BatteryPercentage = v,
            Loc.T("显示在状态中的电池旁，以及电池小组件的经典样式中。", "Beside the battery in Status and in the Battery widget's Classic version.")));
        status.Add(DockChoice(Loc.T("Wi-Fi", "Wi-Fi"), d.StatusIcons.Network, v => d.StatusIcons = d.StatusIcons with { Network = v }, Loc.T("状态图标", "Status icons"), Style));
        status.Add(DockChoice(Loc.T("音量", "Volume"), d.StatusIcons.Sound, v => d.StatusIcons = d.StatusIcons with { Sound = v }, Loc.T("状态图标", "Status icons"), Style));
        status.Add(DockChoice(Loc.T("电池", "Battery"), d.StatusIcons.Battery, v => d.StatusIcons = d.StatusIcons with { Battery = v }, Loc.T("状态图标", "Status icons"), Style));
        status.Add(Row(Loc.T("使用 Win+A 和 Win+N 可打开音量、网络、电池和通知。", "Volume, network, battery and notifications are on Win+A and Win+N."), new TextBlock()));

        var enable = new DockPanel { Margin = new Thickness(24, 14, 24, 14) };
        enable.Children.Add(new Border
        {
            Width = 44, Height = 44, CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 16, 0),
            Background = UI.Brush(_palette.Dark ? "#233659" : "#DDEAFF"),
            Child = new TextBlock { Text = "\uE7F4", FontFamily = DockSymbols, FontSize = 22,
                Foreground = UI.Brush(_palette.Dark ? "#80AFFF" : "#2459A8"), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }
        });
        enable.Children.Add(rows[0]);
        Outer.Children.Add(new Border { Child = enable, CornerRadius = new CornerRadius(16), Margin = new Thickness(0, 0, 0, 24),
            Background = UI.Brush(_palette.Dark ? "#1C2230" : "#F0F6FF"), BorderBrush = UI.Brush(_palette.Dark ? "#304364" : "#B7CEEF"), BorderThickness = new Thickness(1) });
        DockGeneralSection(Loc.T("行为", "Behaviour"), Loc.T("栏如何移动、播放动画和响应。", "How the bar moves, animates and reacts."), rows.Skip(1));
        DockGeneralSection(Loc.T("显示器", "Displays"), Loc.T("哪些显示器显示栏、应用与时钟。", "Which monitors show the bar, its apps and the clock."), displays);
        DockGeneralSection(Loc.T("状态图标", "Status icons"), Loc.T("状态中 Wi-Fi、音量和电池的外观。", "The look of Wi-Fi, volume and battery in Status."), status);
        var restore = ActionButton(Loc.T("恢复默认", "Restore defaults"), () =>
        {
            if (!Confirm(Loc.T("恢复默认", "Restore defaults"),
                Loc.T("重置新 Dock 的设置和已导入的配置？", "Reset replacement Dock settings, including imported layouts and pins?"),
                Loc.T("重置", "Reset"))) return;
            session.Reset();
            ShowPage(DockSettingsPage);
        });
        restore.HorizontalAlignment = HorizontalAlignment.Right;
        Group(restore);
    }

    private void DockGeneralSection(string title, string description, IEnumerable<FrameworkElement> rows, bool twoColumns = true)
    {
        var body = CardFrame(title, description, null, null, body: true);
        body.Children.Add(DockTiles(rows, twoColumns));
    }

    private UniformGrid DockTiles(IEnumerable<FrameworkElement> rows, bool twoColumns = true)
    {
        var tiles = new UniformGrid { Columns = 1, Margin = new Thickness(-5, 0, -5, 0) };
        if (twoColumns) tiles.SizeChanged += (_, e) => tiles.Columns = e.NewSize.Width >= 700 ? 2 : 1;
        foreach (var row in rows)
            tiles.Children.Add(new Border
            {
                Child = row, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(5, 0, 5, 10),
                Background = UI.Brush(_palette.Dark ? "#1C1C21" : "#F6F7FA"),
                BorderBrush = UI.Brush(_palette.RowDivider), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10)
            });
        return tiles;
    }

    private UniformGrid DockChoices<T>(string group, (string Name, T Value)[] choices, T current, Action<T> chosen)
    {
        var grid = new UniformGrid { Columns = choices.Length, Width = 80 * choices.Length };
        foreach (var (name, value) in choices)
        {
            var choice = new RadioButton { Style = (Style)FindResource("SettingsSegment"), Content = name, GroupName = group, IsChecked = EqualityComparer<T>.Default.Equals(value, current) };
            AutomationProperties.SetName(choice, name);
            choice.Checked += (_, _) => chosen(value);
            grid.Children.Add(choice);
        }
        return grid;
    }
}
