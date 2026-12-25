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
    private Border DockCaution(string text) => StatusBox(BoxTone.Caution, text, "");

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

    private FrameworkElement DockChoice<T>(string title, T value, Action<T> set, string? description, Func<T, string> name, bool rebuild = false) where T : struct, Enum
    {
        var options = Enum.GetValues<T>();
        var combo = ProfileCombo(title, options.Select(name).ToList(), Array.IndexOf(options, value), i => DockEdit(_ => set(options[i]), rebuild));
        return Row(title, combo, description is null ? null : DockCaption(description));
    }

    // A segmented choice, as the preview's chips: every option visible, the chosen one raised.
    private FrameworkElement DockSegment<T>(string title, T value, Action<T> set, string? description, Func<T, string> name, double width, int columns, bool rebuild = false) where T : struct, Enum
    {
        var grid = new UniformGrid { Columns = columns, Width = width };
        foreach (var option in Enum.GetValues<T>())
        {
            var choice = new RadioButton { Style = (Style)FindResource("SettingsSegment"), Content = name(option), IsChecked = option.Equals(value), GroupName = "Dock" + title };
            AutomationProperties.SetName(choice, name(option));
            choice.Checked += (_, _) => DockEdit(_ => set(option), rebuild);
            grid.Children.Add(choice);
        }
        return Row(title, SegmentBorder(grid), description is null ? null : DockCaption(description));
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
        if (_app.DockReplacement.Error is { } error) Outer.Children.Add(StatusBox(BoxTone.Problem, error, ""));
    }

    private void DockGeneral(DockReplacementSettings d)
    {
        string Style(DockStatusStyle style) => style == DockStatusStyle.Apple ? Loc.T("iPhone 和 Mac", "iPhone and Mac") : style.ToString();
        var on = Badge(Loc.T("已开启", "On"), BoxTone.Good); on.Visibility = S.DockEnabled ? Visibility.Visible : Visibility.Collapsed;
        var enable = new CheckBox { Style = (Style)FindResource("SettingsToggle"), IsChecked = S.DockEnabled, Padding = new Thickness(0) };
        AutomationProperties.SetName(enable, Loc.T("启用 Dock", "Turn on the dock"));
        void Enable(bool value) { on.Visibility = value ? Visibility.Visible : Visibility.Collapsed; Change(s => s.DockEnabled = value); }
        enable.Checked += (_, _) => Enable(true); enable.Unchecked += (_, _) => Enable(false);
        string purpose = Loc.T("隐藏 Windows 任务栏，并在每个显示器上显示 DeckIsland 的。关闭，或 DeckIsland 退出时，Windows 任务栏会恢复。",
            "Hides the Windows taskbar and shows DeckIsland's on every display. Turned off, or when DeckIsland ends, the Windows one comes back.");
        AutomationProperties.SetHelpText(enable, purpose);
        var about = TextLine(purpose, 13, TextSecondary); about.TextWrapping = TextWrapping.Wrap; about.Margin = new Thickness(0, 4, 0, 10);
        Outer.Children.Add(Banner("M3 14h18v6H3zM7 17h.01M11 17h.01M15 17h.01M12 3v7M9 7l3 3 3-3", "#4C8DFF", Loc.T("启用 Dock", "Turn on the dock"), on, enable, about,
            KeyLine(Loc.T("随时恢复：{Ctrl} {Alt} {Shift} {Q}", "Restore it any time with {Ctrl} {Alt} {Shift} {Q}"))));
        var rows = new List<FrameworkElement>
        {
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
            Loc.T("Win+1 到 Win+9 和 Win+0 打开栏上的应用，Win+T 移动到应用，Win+B 移动到通知区域。",
                "Win+1 to Win+9 and Win+0 open the bar's apps, Win+T moves to its apps and Win+B to the notification area.")));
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
            displays.Add(DockChoice(Loc.T("其他屏幕的小组件", "Widgets on other taskbars"), d.OtherWidgets, v => d.OtherWidgets = v,
                Loc.T("主显示器以外的栏显示哪些小组件。", "Which widgets the bars on your other screens show."), w => w switch
                {
                    DockOtherWidgets.None => Loc.T("无", "None"),
                    DockOtherWidgets.Same => Loc.T("与主屏幕相同", "Same as main"),
                    _ => Loc.T("单独选择", "Different"),
                }, rebuild: true));
            if (d.OtherWidgets == DockOtherWidgets.None)
                displays.Add(DockSwitch(Loc.T("所有栏上显示时钟", "Clock on every taskbar"), d.ClockOnAllBars, v => d.ClockOnAllBars = v,
                    Loc.T("关闭后只有主显示器的栏显示时钟。", "Off, only the main display's bar shows the clock.")));
            if (d.OtherWidgets == DockOtherWidgets.Different)
                foreach (var id in DockReplacementItems.Widgets)
                    displays.Add(DockSwitch(DockItemInfo.Name(id), d.OtherBarWidgets.Contains(id),
                        v => d.OtherBarWidgets = v ? [.. d.OtherBarWidgets, id] : [.. d.OtherBarWidgets.Where(other => other != id)]));
        }
        rows.Add(DockSwitch(Loc.T("应用闪烁提示", "Show flashing on apps"), d.Flashing, v => d.Flashing = v,
            Loc.T("应用需要你注意时，它的按钮会闪烁。", "An app's button flashes when it needs your attention.")));
        rows.Add(DockSwitch(Loc.T("鼠标滚轮调节音量", "Mouse wheel changes the volume"), d.WheelVolume, v => d.WheelVolume = v,
            Loc.T("在应用上调节它自己的音量，其他位置调节 Windows 音量。在状态上始终调节 Windows 音量。",
                "Over an app its own, elsewhere Windows' volume. Over Status always.")));
        rows.Add(DockChoice(Loc.T("双击空白区域", "Double click on empty space"), d.EmptySpaceDoubleClick, v => d.EmptySpaceDoubleClick = v, Loc.T("双击栏的空白处时执行的操作。", "What happens when you double-click the bar."), a => a switch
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
        status.Add(FooterRule());
        var panels = KeyLine(Loc.T("音量、网络、电池和通知可用 {Win + A} 和 {Win + N} 打开", "Volume, network, battery and notifications are on {Win + A} and {Win + N}"));
        var info = LineIcon(InfoIcon, 14, _palette.Link); info.Margin = new Thickness(0, 0, 8, 0); info.VerticalAlignment = VerticalAlignment.Center;
        panels.Children.Insert(0, info); panels.Margin = new Thickness(0, 0, 0, 6); panels.Tag = NoDivider;
        status.Add(panels);

        DockGeneralSection(Loc.T("行为", "Behaviour"), Loc.T("栏如何移动、播放动画和响应。", "How the bar moves, animates and reacts."), rows);
        DockGeneralSection(Loc.T("显示器", "Displays"), Loc.T("哪些显示器显示栏、应用与时钟。", "Which monitors show the bar, its apps and the clock."), displays);
        DockGeneralSection(Loc.T("状态图标", "Status icons"), Loc.T("状态中 Wi-Fi、音量和电池的外观。", "The look of Wi-Fi, volume and battery in Status."), status);
    }

    private Button DockRestoreButton() => ActionButton(Loc.T("恢复默认", "Restore defaults"), () =>
    {
        if (!Confirm(Loc.T("恢复默认", "Restore defaults"),
            Loc.T("重置新 Dock 的设置和已导入的配置？", "Reset replacement Dock settings, including imported layouts and pins?"),
            Loc.T("重置", "Reset"))) return;
        _app.DockReplacement.Reset();
        ShowPage(DockSettingsPage);
    });

    private StackPanel DockGeneralSection(string title, string description, IEnumerable<FrameworkElement> rows, FrameworkElement? action = null)
    {
        var body = CardFrame(title, description, action, null, body: true);
        CardRows(body, rows);
        return body;
    }

    // How many a card's list holds, at the right of its header.
    private Border CountPill(string text) => new()
    {
        CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 4, 10, 5), Background = UI.Brush(_palette.Dark ? "#222228" : "#E8EAF0"),
        Child = TextLine(text, 12, TextPrimary, FontWeights.SemiBold)
    };

    // The card's heading takes a dragged row too: dropped there, it goes first.
    private void HeadingDrop(StackPanel body, string format, Action<string> drop)
    {
        if (body.Parent is not StackPanel frame || frame.Children[0] is not DockPanel heading) return;
        frame.Children.RemoveAt(0);
        var target = new Grid { Background = Brushes.Transparent, AllowDrop = true, Children = { heading } };
        frame.Children.Insert(0, target);
        AttachDrop(target, format, top: true, (dragged, _) => drop(dragged));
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
