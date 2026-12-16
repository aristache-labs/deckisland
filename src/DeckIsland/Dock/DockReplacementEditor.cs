using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using DeckIsland.Core;

namespace DeckIsland;

internal enum DockSection { General, Items, Widgets, Apps, Appearance }

internal sealed class DockReplacementEditor : StackPanel
{
    // Set when the editor shows one section (a page of Settings → Dock); null shows every section as tabs (the standalone preview).
    private readonly DockSection? _section;
    private readonly DockReplacementSession _session;
    private readonly Func<DockSettings> _importSource;
    private readonly Func<bool> _confirmReset;
    private readonly TabControl _tabs = new() { Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
    private readonly StackPanel _page = new() { Margin = new Thickness(12) };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
    private Grid? _desktop;
    private string? _message;
    private DockReplacementSettings S => _session.Settings;

    public DockReplacementEditor(DockReplacementSession session, Func<DockSettings> importSource,
        Action? openLegacy, Func<bool> confirmReset, DockSection? section = null)
    {
        _session = session;
        _importSource = importSource;
        _confirmReset = confirmReset;
        _section = section;
        if (section is null or DockSection.General)
        {
            Children.Add(Caption(Loc.T("此处的设置会保存到新 Dock。预览使用示例数据；当前任务栏仍使用现有 Dock。",
                "Settings here are saved for the replacement Dock. The preview uses sample data. The current taskbar uses its own settings.")));
            if (openLegacy is not null)
                Children.Add(Button(Loc.T("当前 Dock 设置", "Current Dock settings"), openLegacy));
        }
        Children.Add(_status);
        if (section is null)
        {
            foreach (var name in new[] { Loc.T("常规", "General"), Loc.T("项目", "Items"), Loc.T("小组件", "Widgets"),
                Loc.T("应用和窗口", "Apps and windows"), Loc.T("外观", "Appearance") })
                _tabs.Items.Add(Tab(name));
            Children.Add(_tabs);
            _tabs.SelectedIndex = 0;
            _tabs.SelectionChanged += (_, e) => { if (ReferenceEquals(e.Source, _tabs)) RenderPage(); };
        }
        else Children.Add(_page);
        Loaded += (_, _) =>
        {
            _session.Changed += DrawBar;
            _session.SaveStatusChanged += UpdateStatus;
            UpdateStatus();
            DrawBar();
        };
        Unloaded += (_, _) =>
        {
            _session.Changed -= DrawBar;
            _session.SaveStatusChanged -= UpdateStatus;
        };
        RenderPage();
        UpdateStatus();
    }

    private static TabItem Tab(string name)
    {
        var frame = new FrameworkElementFactory(typeof(Border), "Frame");
        frame.SetValue(Border.PaddingProperty, new Thickness(10, 7, 10, 7));
        frame.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
        frame.SetValue(Border.BackgroundProperty, Brushes.Transparent);
        var header = new FrameworkElementFactory(typeof(ContentPresenter), "HeaderContent");
        header.SetValue(ContentPresenter.ContentSourceProperty, "Header");
        header.SetResourceReference(TextBlock.ForegroundProperty, "SettingsTextPrimary");
        frame.AppendChild(header);
        var template = new ControlTemplate(typeof(TabItem)) { VisualTree = frame };
        AddState(TabItem.IsMouseOverProperty, "SettingsInset");
        AddState(TabItem.IsSelectedProperty, "SettingsAccentFill");
        var tab = new TabItem { Header = name, Template = template, Margin = new Thickness(0, 0, 3, 0) };
        AutomationProperties.SetName(tab, name);
        tab.SetResourceReference(FocusVisualStyleProperty, "SettingsFocus");
        return tab;

        void AddState(DependencyProperty property, string brush)
        {
            var trigger = new Trigger { Property = property, Value = true };
            trigger.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension(brush), "Frame"));
            if (property == TabItem.IsSelectedProperty)
                trigger.Setters.Add(new Setter(TextBlock.ForegroundProperty, Brushes.White, "HeaderContent"));
            template.Triggers.Add(trigger);
        }
    }

    private void RenderPage()
    {
        foreach (TabItem tab in _tabs.Items)
            if (ReferenceEquals(tab.Content, _page)) tab.Content = null;
        _desktop = null;
        _page.Children.Clear();
        switch (_section is { } section ? (int)section : _tabs.SelectedIndex)
        {
            case 0: General(); break;
            case 1: Items(); break;
            case 2: Widgets(); break;
            case 3: Apps(); break;
            case 4: Appearance(); break;
        }
        if (_section is null && _tabs.SelectedItem is TabItem selected) selected.Content = _page;
    }

    private void General()
    {
        Note(Loc.T("这些行为将在新 Dock 接管任务栏时生效。", "These behaviors apply when the replacement Dock takes over the taskbar."));
        Check(Loc.T("自动隐藏", "Auto-hide"), S.AutoHide, v => S.AutoHide = v, refresh: true);
        if (S.AutoHide)
        {
            Check(Loc.T("始终隐藏", "Always hide"), S.AlwaysHide, v => S.AlwaysHide = v);
            Choice(Loc.T("隐藏动画", "Hide animation"), S.HideMotion, v => S.HideMotion = v);
            if (S.Displays == DockDisplays.All)
                Check(Loc.T("只在当前屏幕自动隐藏", "Auto-hide on the active screen only"), S.AutoHideOnlyOnActiveScreen, v => S.AutoHideOnlyOnActiveScreen = v);
        }
        Choice(Loc.T("显示器", "Displays"), S.Displays, v => S.Displays = v, refresh: true);
        if (S.Displays == DockDisplays.All)
        {
            Choice(Loc.T("应用显示位置", "Show apps on"), S.AppsOn, v => S.AppsOn = v);
            Check(Loc.T("所有屏幕显示时钟", "Clock on all bars"), S.ClockOnAllBars, v => S.ClockOnAllBars = v);
        }
        Check(Loc.T("显示闪烁提示", "Show flashing on apps"), S.Flashing, v => S.Flashing = v);
        Choice(Loc.T("双击空白区域", "Double-click empty space"), S.EmptySpaceDoubleClick, v => S.EmptySpaceDoubleClick = v);
        Choice(Loc.T("窗口动画", "Window animation"), S.WindowAnimation, v => S.WindowAnimation = v);
        Check(Loc.T("在 Dock 中使用 Windows 快捷键", "Windows keys on the bar"), S.WindowsKeys, v => S.WindowsKeys = v);
        Note(Loc.T("在 Windows 中启用这些快捷键可能需要重启资源管理器。", "Enabling these shortcuts on Windows may require an Explorer restart."));
        Check(Loc.T("滚轮调节音量", "Wheel changes volume"), S.WheelVolume, v => S.WheelVolume = v);
        Check(Loc.T("电池百分比", "Battery percentage"), S.BatteryPercentage, v => S.BatteryPercentage = v);
        Choice(Loc.T("网络图标", "Network icon"), S.StatusIcons.Network, v => S.StatusIcons = S.StatusIcons with { Network = v });
        Choice(Loc.T("音量图标", "Volume icon"), S.StatusIcons.Sound, v => S.StatusIcons = S.StatusIcons with { Sound = v });
        Choice(Loc.T("电池图标", "Battery icon"), S.StatusIcons.Battery, v => S.StatusIcons = S.StatusIcons with { Battery = v });
        _page.Children.Add(Button(Loc.T("恢复默认", "Restore defaults"), () =>
        {
            if (!_confirmReset()) return;
            _session.Reset();
            RenderPage();
        }));
    }

    private void Items()
    {
        Note(Loc.T("查看栏的项目顺序。可在此导入旧配置；拖动和添加将在项目编辑中提供。",
            "Review the item order or apply an imported layout. Adding and reordering items comes with item editing."));
        Zone(Loc.T("左侧", "Left"), S.Zones.Left);
        Zone(Loc.T("居中", "Center"), S.Zones.Center);
        Zone(Loc.T("右侧", "Right"), S.Zones.Right);
        _page.Children.Add(Button(Loc.T("导入以前的 Dock 设置", "Import previous Dock configuration"), () =>
        {
            var source = _importSource();
            _session.Edit(settings =>
            {
                var (pins, profiles, skipped) = DockReplacementImport.Import(settings, source);
                _message = Loc.T($"已导入 {pins} 个固定应用、{profiles} 个布局；跳过 {skipped} 个小组件。",
                    $"Imported {pins} pins and {profiles} layouts. Skipped {skipped} unsupported widgets.");
            });
            UpdateStatus();
            RenderPage();
        }));
        Note(Loc.T("兼容的小组件将合并到对应的项目。旧 Dock 保留原配置。",
            "Compatible widgets are combined into their corresponding items. The current Dock keeps its original configuration."));
        if (S.ImportedProfiles.Count > 0)
        {
            var select = new ComboBox { MinWidth = 128, ItemsSource = S.ImportedProfiles, DisplayMemberPath = nameof(DockImportedProfile.Name), SelectedIndex = 0 };
            select.SetResourceReference(StyleProperty, "SettingsCombo");
            Row(Loc.T("已导入的布局", "Imported layout"), select);
            _page.Children.Add(Button(Loc.T("应用布局", "Apply layout"), () =>
            {
                if (select.SelectedItem is not DockImportedProfile profile) return;
                _session.Edit(settings => DockReplacementImport.ApplyProfile(settings, profile));
                RenderPage();
            }));
        }
    }

    private void Widgets()
    {
        Note(Loc.T("设置时钟和搜索。完整的小组件库将在小组件迁移时加入。",
            "Configure the clock and search. The full gallery comes with the widget migration."));
        Check(Loc.T("显示日期", "Show date"), S.ClockDate, v => S.ClockDate = v);
        Check(Loc.T("显示秒数", "Show seconds"), S.ClockSeconds, v => S.ClockSeconds = v);
        Check(Loc.T("搜索框彩色效果", "Search box glow"), S.SearchGlow, v => S.SearchGlow = v);
        Preview();
    }

    private void Apps()
    {
        Note(Loc.T("为新 Dock 保存窗口分组和应用菜单选项。", "Save window grouping and app menu preferences for the replacement Dock."));
        Choice(Loc.T("合并任务栏按钮", "Combine taskbar buttons"), S.Combine, v => S.Combine = v);
        Check(Loc.T("显示所有桌面上的窗口", "Show windows from all desktops"), S.AllVirtualDesktops, v => S.AllVirtualDesktops = v);
        Check(Loc.T("显示窗口数量", "Show window count"), S.WindowCount, v => S.WindowCount = v);
        Choice(Loc.T("鼠标中键", "Middle click"), S.MiddleClick, v => S.MiddleClick = v);
        Check(Loc.T("应用菜单中显示结束任务", "End task in app menu"), S.EndTask, v => S.EndTask = v);
        Note(Loc.T($"已固定应用：{S.Pins?.Count ?? 0}", $"Saved custom pins: {S.Pins?.Count ?? 0}"));
    }

    private void Appearance()
    {
        Preview();
        Choice(Loc.T("位置", "Position"), S.Edge, v => S.Edge = v);
        Choice(Loc.T("形状", "Shape"), S.Shape, v => S.Shape = v, refresh: true);
        if (S.Shape != DockBarShape.Docked)
            Check(Loc.T("为 Dock 保留空间", "Keep room for the bar"), S.KeepRoom, v => S.KeepRoom = v, enabled: !S.AutoHide);
        Size(Loc.T("高度", "Height"), S.Height, DockReplacementLayout.MinHeight, DockReplacementLayout.MaxHeight, v => S.Height = v);
        Size(Loc.T("图标大小", "Icon size"), S.IconSize, DockReplacementLayout.MinIconSize, DockReplacementLayout.MaxIconSize, v => S.IconSize = v);
        Size(Loc.T("小组件大小", "Widget size"), S.WidgetScale, DockReplacementLayout.MinWidgetScale, DockReplacementLayout.MaxWidgetScale, v => S.WidgetScale = v, "%");
        Choice(Loc.T("打开指示", "Open app mark"), S.Indicator, v => S.Indicator = v);
        Check(Loc.T("放大图标", "Magnify icons"), S.Magnification, v => S.Magnification = v);
        Choice(Loc.T("开始图标", "Start icon"), S.StartIcon, v => S.StartIcon = v);
        Choice(Loc.T("背景", "Background"), S.Background, v => S.Background = v);
        Size(Loc.T("透明度", "Transparency"), S.Transparency, 0, 100, v => S.Transparency = v, "%");
        Choice(Loc.T("玻璃", "Glass"), S.Glass, v => S.Glass = v, refresh: true);
        if (S.Glass != DockBarGlass.LiquidGlassPlus) return;
        Size(Loc.T("折射", "Refraction"), S.GlassRefraction, 0, 200, v => S.GlassRefraction = v, "%");
        Size(Loc.T("磨砂", "Frost"), S.GlassFrost, 0, 200, v => S.GlassFrost = v, "%");
        Size(Loc.T("边缘高光", "Rim light"), S.GlassRim, 0, 200, v => S.GlassRim = v, "%");
        Check(Loc.T("应用到灵动岛工具栏", "Apply to island toolbar"), S.GlassOnIslandToolbar, v => S.GlassOnIslandToolbar = v);
    }

    private void Preview()
    {
        _desktop = new Grid { Height = 90, Margin = new Thickness(0, 0, 0, 10), ClipToBounds = true };
        _page.Children.Add(_desktop);
        DrawBar();
    }

    private DockPreviewScene? _scene;
    private void DrawBar()
    {
        if (_desktop is not { } desktop) return;
        _scene ??= new DockPreviewScene(false);
        desktop.Background ??= new ImageBrush(_scene.Image);
        desktop.Children.Clear();
        desktop.Children.Add(new DockReplacementBar(S, desktop, _scene, false));
    }

    private void UpdateStatus()
    {
        _status.Text = _session.Error ?? _message ?? "";
        _status.Visibility = _status.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
    }

    internal static string ItemName(string id) => id switch
    {
        "start" => Loc.T("开始", "Start"), "apps" => Loc.T("应用", "Apps"), "weather" => Loc.T("天气", "Weather"),
        "tray" => Loc.T("通知区域", "Notification area"), "status" => Loc.T("状态", "Status"),
        "clock" => Loc.T("时钟", "Clock"), "deckisland" => "DeckIsland", _ => id,
    };

    private void Zone(string name, List<string> ids)
    {
        var text = Caption(ids.Count == 0 ? Loc.T("空", "Empty") : string.Join(" · ", ids.Select(ItemName)));
        text.MaxWidth = 220;
        text.TextAlignment = TextAlignment.Right;
        Row(name, text);
    }

    private void Check(string name, bool value, Action<bool> set, bool refresh = false, bool enabled = true)
    {
        var input = new CheckBox { IsChecked = value, IsEnabled = enabled };
        input.SetResourceReference(StyleProperty, "SettingsToggle");
        input.Checked += (_, _) => Edit(() => set(true), refresh);
        input.Unchecked += (_, _) => Edit(() => set(false), refresh);
        Row(name, input);
    }

    private void Choice<T>(string name, T value, Action<T> set, bool refresh = false) where T : struct, Enum
    {
        var input = new ComboBox { MinWidth = 128 };
        input.SetResourceReference(StyleProperty, "SettingsCombo");
        foreach (T option in Enum.GetValues<T>())
            input.Items.Add(new ComboBoxItem { Content = OptionName(option), Tag = option, IsSelected = option.Equals(value) });
        input.SelectionChanged += (_, _) =>
        {
            if (input.SelectedItem is ComboBoxItem { Tag: T selected }) Edit(() => set(selected), refresh);
        };
        Row(name, input);
    }

    private static string OptionName<T>(T value) where T : struct, Enum => value switch
    {
        DockBarGlass.LiquidGlassPlus => "Liquid Glass +",
        DockIndicator.LargeDot => Loc.T("大圆点", "Large dot"),
        DockAppsOn.OwnMonitor => Loc.T("窗口所在屏幕", "Own monitor"),
        DockAppsOn.MainAndOwnMonitor => Loc.T("主屏幕和窗口所在屏幕", "Main and own monitor"),
        DockAppsOn.AllMonitors => Loc.T("所有屏幕", "All monitors"),
        DockAppCombining.WhenFull => Loc.T("空间不足时", "When full"),
        DockMiddleClick.NewInstance => Loc.T("新窗口", "New instance"),
        DockEmptySpaceAction.ShowDesktop => Loc.T("显示桌面", "Show desktop"),
        DockEmptySpaceAction.TaskManager => Loc.T("任务管理器", "Task Manager"),
        _ => value.ToString(),
    };

    private void Size(string name, int value, int min, int max, Action<int> set, string unit = "")
    {
        var input = new Slider { Width = 112, Minimum = min, Maximum = max, Value = value, IsSnapToTickEnabled = true, TickFrequency = 1 };
        AutomationProperties.SetName(input, name);
        input.SetResourceReference(StyleProperty, "SettingsSlider");
        var number = new TextBlock { Text = value + unit, MinWidth = 40, TextAlignment = TextAlignment.Right };
        number.SetResourceReference(TextBlock.ForegroundProperty, "SettingsTextSecondary");
        var control = new StackPanel { Orientation = Orientation.Horizontal, Children = { input, number } };
        input.ValueChanged += (_, e) =>
        {
            int next = (int)e.NewValue;
            number.Text = next + unit;
            Edit(() => set(next), false);
        };
        Row(name, control);
    }

    private void Edit(Action change, bool refresh)
    {
        _session.Edit(_ => change());
        if (refresh) RenderPage();
    }

    private void Row(string name, FrameworkElement control)
    {
        var row = new Grid { MinHeight = 38, Margin = new Thickness(0, 1, 0, 1) };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MaxWidth = 240 });
        var label = Caption(name);
        label.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(label);
        control.VerticalAlignment = VerticalAlignment.Center;
        if (control is Control) AutomationProperties.SetName(control, name);
        Grid.SetColumn(control, 1);
        row.Children.Add(control);
        _page.Children.Add(row);
    }

    private void Note(string text) => _page.Children.Add(Caption(text));
    private static TextBlock Caption(string text)
    {
        var label = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 12, 6) };
        label.SetResourceReference(TextBlock.ForegroundProperty, "SettingsTextPrimary");
        return label;
    }
    private static Button Button(string name, Action action)
    {
        var button = new Button { Content = name, HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 6, 0, 6) };
        button.SetResourceReference(StyleProperty, "SettingsButton");
        button.Click += (_, _) => action();
        return button;
    }
}
