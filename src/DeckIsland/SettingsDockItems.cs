using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using DeckIsland.Core;

namespace DeckIsland;

// Settings → Dock → Items, after Crest's TaskbarItems and WidgetRows: each zone's items in order, a row per item with its grip, icon,
// Remove, Move up, Move down and zone menu; each zone's Add widget, Add tool and Add Windows button. Rows drag within and across zones.
public sealed partial class SettingsWindow
{
    private const string DockItemFormat = "DeckIsland.DockItem";
    private static readonly FontFamily DockSymbols = new("Segoe Fluent Icons, Segoe MDL2 Assets");
    private Point? _dockDragFrom;

    private static string DockZoneName(DockZone zone) => zone switch
    {
        DockZone.Left => Loc.T("左侧", "Left"),
        DockZone.Center => Loc.T("居中", "Center"),
        _ => Loc.T("右侧", "Right"),
    };

    private void DockItems(DockReplacementSettings d)
    {
        var rows = new List<FrameworkElement>();
        foreach (var zone in Enum.GetValues<DockZone>())
        {
            var ids = DockReplacementItems.Of(d.Zones, zone);
            rows.Add(DockZoneHeader(d.Zones, zone, ids.Count));
            for (int i = 0; i < ids.Count; i++) rows.Add(DockItemRow(zone, ids[i], i == 0, i == ids.Count - 1));
        }
        if (d.Shape == DockBarShape.Capsule)
            rows.Add(DockNote(Loc.T("胶囊", "Capsule"), Loc.T("胶囊形状会把三个区域在中间排成一行：左、中、右。这里的区域保持不变。",
                "As a capsule, the taskbar lines the three areas up in the middle: left, center, right. The areas here stay as they are.")));
        DockCard(rows);
        DockImportCard(d);
    }

    private FrameworkElement DockZoneHeader(DockZones zones, DockZone zone, int count)
    {
        var row = new Grid { MinHeight = 48, Background = Brushes.Transparent, AllowDrop = true };
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var labels = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 8, 12, 8) };
        labels.Children.Add(TextLine(DockZoneName(zone), 13, TextPrimary, FontWeights.SemiBold));
        if (count > 1) labels.Children.Add(DockCaption(Loc.T("拖动以排序", "Drag to reorder")));
        row.Children.Add(labels);

        var adds = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        AddMenu(Loc.T("添加小组件", "Add widget"), DockReplacementItems.AddableWidgets(zones));
        AddMenu(Loc.T("添加工具", "Add tool"), DockReplacementItems.AddableTools(zones));
        AddMenu(Loc.T("添加 Windows 按钮", "Add Windows button"), DockReplacementItems.AddableWindowsButtons(zones));
        Grid.SetColumn(adds, 1);
        row.Children.Add(adds);

        // A row dropped on the zone's header goes first in the zone (an empty zone has only its header).
        var ids = DockReplacementItems.Of(zones, zone);
        AttachDrop(row, DockItemFormat, top: true, (dragged, _) =>
            DockEdit(s => s.Zones = DockReplacementItems.MoveBefore(s.Zones, dragged, zone, ids.Count > 0 ? ids[0] : null), rebuild: true));
        return row;

        void AddMenu(string title, IReadOnlyList<string> offered)
        {
            if (offered.Count == 0) return;
            var button = DockMenuButton(title, offered.Select(id => (DockItemName(id), (Action)(() =>
                DockEdit(s => s.Zones = DockReplacementItems.Add(s.Zones, id, zone), rebuild: true)))).ToList());
            button.Margin = new Thickness(8, 3, 0, 3);
            adds.Children.Add(button);
        }
    }

    // A rounded "+ title" button that opens its options in a list under it, as Crest's Add menus do.
    private Button DockMenuButton(string title, IReadOnlyList<(string Name, Action Pick)> options)
    {
        var content = new StackPanel { Orientation = Orientation.Horizontal };
        content.Children.Add(new TextBlock { Text = "", FontFamily = DockSymbols, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        content.Children.Add(new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center });
        var button = new Button { Content = content, Style = (Style)FindResource("SettingsButton") };
        AutomationProperties.SetName(button, title);

        var list = new StackPanel { Margin = new Thickness(4) };
        var popup = new Popup
        {
            PlacementTarget = button, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true,
            PopupAnimation = PopupAnimation.Fade, VerticalOffset = 4,
            Child = new Border
            {
                Background = UI.Brush(_palette.Card), BorderBrush = UI.Brush(_palette.Border), BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10), MinWidth = 220,
                Child = new ScrollViewer { Content = list, MaxHeight = 480, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
            },
        };
        foreach (var (name, pick) in options)
        {
            var item = new Button { Style = (Style)FindResource("SettingsNav"), Content = TextLine(name, 12.5, TextPrimary), HorizontalContentAlignment = HorizontalAlignment.Left };
            AutomationProperties.SetName(item, name);
            item.Click += (_, _) => { popup.IsOpen = false; pick(); };
            list.Children.Add(item);
        }
        button.Click += (_, _) => popup.IsOpen = true;
        return button;
    }

    private FrameworkElement DockItemRow(DockZone zone, string id, bool first, bool last)
    {
        var row = new Grid { MinHeight = 40, Background = Brushes.Transparent, AllowDrop = true, Cursor = Cursors.SizeAll };
        foreach (var width in new[] { GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star), new GridLength(28), new GridLength(24), new GridLength(24), GridLength.Auto })
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        AutomationProperties.SetName(row, DockItemName(id));

        Add(0, new TextBlock { Text = "", FontFamily = DockSymbols, FontSize = 12, Foreground = UI.Brush(TextTertiary), Margin = new Thickness(0, 0, 10, 0) });
        Add(1, new TextBlock { Text = DockItemGlyph(id), FontFamily = DockSymbols, FontSize = 15, Foreground = UI.Brush(TextSecondary), Margin = new Thickness(0, 0, 12, 0) });
        var labels = new StackPanel { Margin = new Thickness(0, 6, 12, 6) };
        var name = TextLine(DockItemName(id), 13, TextPrimary); name.TextTrimming = TextTrimming.CharacterEllipsis;
        labels.Children.Add(name);
        if (id == "start")
            labels.Children.Add(DockCaption(Loc.T("开始菜单在 Windows 放置的位置打开，取决于其任务栏的对齐方式。",
                "Start opens where Windows puts it, depending on the alignment of its taskbar.")));
        Add(2, labels);
        if (DockReplacementItems.IsRemovable(id))
            Add(3, DockGlyphButton("", Loc.T("移除", "Remove"), true, () => DockEdit(s => s.Zones = DockReplacementItems.Remove(s.Zones, id), rebuild: true)));
        Add(4, DockGlyphButton("", Loc.T("上移", "Move up"), !first, () => DockEdit(s => s.Zones = DockReplacementItems.Step(s.Zones, id, -1), rebuild: true)));
        Add(5, DockGlyphButton("", Loc.T("下移", "Move down"), !last, () => DockEdit(s => s.Zones = DockReplacementItems.Step(s.Zones, id, 1), rebuild: true)));
        var zones = Enum.GetValues<DockZone>();
        var move = ProfileCombo(Loc.T("区域", "Zone"), zones.Select(DockZoneName).ToList(), Array.IndexOf(zones, zone),
            i => DockEdit(s => s.Zones = DockReplacementItems.MoveTo(s.Zones, id, zones[i]), rebuild: true), width: 130);
        move.Margin = new Thickness(8, 0, 0, 0);
        Add(6, move);

        AttachDrag(row, DockItemFormat, id);
        AttachDrop(row, DockItemFormat, top: null, (dragged, upper) =>
        {
            var ids = DockReplacementItems.Of(_app.DockReplacement.Settings.Zones, zone);
            int at = ids.IndexOf(id);
            string? before = upper ? id : at + 1 < ids.Count ? ids[at + 1] : null;
            // Dropped just below its own row, or just above the next one, it stays.
            if (before == dragged) return;
            DockEdit(s => s.Zones = DockReplacementItems.MoveBefore(s.Zones, dragged, zone, before), rebuild: true);
        });
        return row;

        void Add(int column, FrameworkElement child)
        {
            child.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(child, column);
            row.Children.Add(child);
        }
    }

    // Makes `target` take a dragged row of `format`: a line on the edge it goes to while dragging, then `drop` with the dragged key and
    // whether it went on the upper half (always the upper with `top` true, as a zone's header).
    private void AttachDrop(Grid target, string format, bool? top, Action<string, bool> drop)
    {
        var line = new Border { Height = 2, Background = (Brush)FindResource("SettingsAccent"), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        Grid.SetColumnSpan(line, Math.Max(1, target.ColumnDefinitions.Count));
        target.Children.Add(line);

        bool Upper(DragEventArgs e) => top ?? e.GetPosition(target).Y < target.ActualHeight / 2;
        target.DragOver += (_, e) =>
        {
            e.Effects = e.Data.GetDataPresent(format) ? DragDropEffects.Move : DragDropEffects.None;
            e.Handled = true;
            if (e.Effects == DragDropEffects.None) return;
            line.VerticalAlignment = Upper(e) && top is null ? VerticalAlignment.Top : VerticalAlignment.Bottom;
            line.Visibility = Visibility.Visible;
        };
        target.DragLeave += (_, _) => line.Visibility = Visibility.Collapsed;
        target.Drop += (_, e) =>
        {
            line.Visibility = Visibility.Collapsed;
            if (e.Data.GetData(format) is not string dragged) return;
            e.Handled = true;
            bool upper = Upper(e);
            // After the drag returns: rebuilding the page inside the drop would remove the row being dragged.
            Dispatcher.BeginInvoke(() => drop(dragged, upper));
        };
    }

    // Starts dragging `row` with `key` once the pointer moves past the system's distance from a press outside its buttons and menus.
    private void AttachDrag(Grid row, string format, string key)
    {
        row.PreviewMouseLeftButtonDown += (_, e) => _dockDragFrom = InControl(e.OriginalSource) ? null : e.GetPosition(row);
        row.PreviewMouseMove += (_, e) =>
        {
            if (e.LeftButton != MouseButtonState.Pressed || _dockDragFrom is not { } from) return;
            var now = e.GetPosition(row);
            if (Math.Abs(now.Y - from.Y) < SystemParameters.MinimumVerticalDragDistance &&
                Math.Abs(now.X - from.X) < SystemParameters.MinimumHorizontalDragDistance) return;
            _dockDragFrom = null;
            row.Opacity = 0.5;
            DragDrop.DoDragDrop(row, new DataObject(format, key), DragDropEffects.Move);
            row.Opacity = 1;
        };
    }

    private static bool InControl(object source)
    {
        for (var node = source as DependencyObject; node is not null; node = node is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
            if (node is ButtonBase or ComboBox or Popup) return true;
        return false;
    }

    private Button DockGlyphButton(string glyph, string name, bool enabled, Action action)
    {
        var button = new Button
        {
            Content = new TextBlock { Text = glyph, FontFamily = DockSymbols, FontSize = 11 },
            Style = (Style)FindResource("SettingsGlyphButton"), Width = 24, Height = 24, IsEnabled = enabled, Opacity = enabled ? 1 : 0.35,
            ToolTip = name,
        };
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => action();
        return button;
    }

    private void DockImportCard(DockReplacementSettings d)
    {
        var import = new List<FrameworkElement>
        {
            Row(Loc.T("以前的 Dock 配置", "Previous Dock configuration"), ActionButton(Loc.T("导入", "Import"),
                () => DockEdit(settings => DockReplacementImport.Import(settings, _app.DockSettings), rebuild: true)),
                DockCaption(Loc.T("导入固定应用和布局；旧 Dock 保留原配置。", "Imports pins and layouts. The current Dock keeps its own configuration."))),
        };
        if (d.ImportedProfiles.Count > 0)
        {
            int chosen = 0;
            import.Add(Row(Loc.T("已导入的布局", "Imported layout"),
                ProfileCombo(Loc.T("已导入的布局", "Imported layout"), d.ImportedProfiles.Select(p => p.Name).ToList(), 0, i => chosen = i)));
            import.Add(Row(Loc.T("应用布局", "Apply layout"), ActionButton(Loc.T("应用", "Apply"),
                () => DockEdit(settings => DockReplacementImport.ApplyProfile(settings, settings.ImportedProfiles[Math.Min(chosen, settings.ImportedProfiles.Count - 1)]), rebuild: true))));
        }
        DockCard(import);
    }

    internal static string DockItemName(string id)
    {
        if (id.StartsWith(DockReplacementItems.ToolPrefix, StringComparison.Ordinal)) return DockToolName(id[DockReplacementItems.ToolPrefix.Length..]);
        if (id.StartsWith(DockReplacementItems.WindowsPrefix, StringComparison.Ordinal)) return DockWindowsButtonName(id[DockReplacementItems.WindowsPrefix.Length..]);
        return id switch
        {
            "start" => Loc.T("开始", "Start"),
            "apps" => Loc.T("应用和窗口", "Apps and windows"),
            "tray" => Loc.T("通知区域", "Notification area"),
            "status" => Loc.T("状态", "Status"),
            "deckisland" => Loc.T("DeckIsland 菜单", "DeckIsland menu"),
            "timer" => Loc.T("计时器", "Timer"), "discord" => "Discord", "rings" => Loc.T("AI 用量", "AI Usage"),
            "title" => Loc.T("歌曲标题", "Song title"), "readings" => Loc.T("系统负载", "System load"), "equalizer" => Loc.T("均衡器", "Equalizer"),
            "clock" => Loc.T("时钟", "Clock"), "github" => Loc.T("今日 GitHub", "GitHub today"), "leetcode" => Loc.T("今日 LeetCode", "LeetCode today"),
            "calendar" => Loc.T("下一个日程", "Next event"), "script" => Loc.T("脚本提示 (brim notify)", "Script parts (brim notify)"),
            "downloads" => Loc.T("下载", "Downloads"), "weather" => Loc.T("天气", "Weather"), "disk" => Loc.T("磁盘空间", "Disk space"),
            "processes" => Loc.T("占用最高的应用", "Top apps"), "battery" => Loc.T("电池", "Battery"), "mic" => Loc.T("麦克风", "Microphone"),
            "stopwatch" => Loc.T("秒表", "Stopwatch"), "todo" => Loc.T("下一个待办", "Next to-do"), "note" => Loc.T("笔记预览", "Note preview"),
            "progress" => Loc.T("时间进度", "Time progress"), "date" => Loc.T("日期", "Date"), "world" => Loc.T("世界时间", "World time"),
            "currency" => Loc.T("汇率", "Exchange rate"), "crypto" => Loc.T("加密货币", "Crypto"), "temps" => Loc.T("温度", "Temperatures"),
            "bluetooth" => Loc.T("设备电量", "Device batteries"), "keepawake" => Loc.T("保持唤醒", "Keep awake"), "unread" => Loc.T("未读", "Unread"),
            "screentime" => Loc.T("屏幕使用时间", "Screen Time"), "timeline" => Loc.T("一天时间线", "Day timeline"), "wallpaper" => Loc.T("壁纸", "Wallpaper"),
            "revenue" => Loc.T("收入", "Revenue"), "cloudflare" => "Cloudflare",
            _ => id,
        };
    }

    private static string DockToolName(string tool) => tool switch
    {
        "overview" => Loc.T("概览", "Overview"), "media" => Loc.T("正在播放", "Now Playing"), "todos" => Loc.T("待办", "To-Dos"),
        "notes" => Loc.T("笔记", "Note"), "clipboard" => Loc.T("剪贴板", "Clipboard"), "shelf" => Loc.T("中转站", "Shelf"), "ask" => "Ask",
        "convert" => Loc.T("换算", "Converter"), "trading" => Loc.T("投资组合", "Portfolio"), "usage" => Loc.T("AI 用量", "AI Usage"),
        "system" => Loc.T("硬件", "Hardware"), "vault" => Loc.T("密码库", "Vault"), "water" => Loc.T("喝水", "Water"),
        "scratchpad" => Loc.T("代码草稿", "Code scratchpad"), "terminal" => Loc.T("终端", "Terminal"), "launcher" => Loc.T("启动器", "Launcher"),
        "notices" => Loc.T("通知", "Notices"), "capture" => Loc.T("截图", "Capture"), "recorder" => Loc.T("录音", "Recorder"),
        "camera" => Loc.T("相机", "Camera"), "habits" => Loc.T("习惯", "Habits"), "colour" => Loc.T("颜色", "Colour"), "clocks" => Loc.T("时钟", "Clocks"),
        "teleprompter" => Loc.T("提词器", "Prompter"), "agents" => "Agents", "calc" => Loc.T("计算器", "Calc"), "wallpapers" => Loc.T("壁纸", "Wallpapers"),
        "translate" => Loc.T("翻译", "Translate"), "files" => Loc.T("文件", "Files"), "find" => Loc.T("在屏幕上查找", "Find on screen"),
        _ => tool,
    };

    private static string DockWindowsButtonName(string button) => button switch
    {
        "search" => Loc.T("搜索", "Search"), "taskview" => Loc.T("任务视图", "Task view"), "widgets" => Loc.T("Windows 小组件", "Windows widgets"),
        "desktop" => Loc.T("显示桌面", "Show desktop"), "input" => Loc.T("输入语言", "Input language"), "privacy" => Loc.T("隐私指示器", "Privacy indicators"),
        "recycle" => Loc.T("回收站", "Recycle Bin"), "theme" => Loc.T("深色主题", "Dark theme"), "keyboard" => Loc.T("屏幕键盘", "On-screen keyboard"),
        "notifications" => Loc.T("通知中心", "Notification centre"), "dnd" => Loc.T("勿扰", "Do not disturb"), "recent" => Loc.T("最近打开", "Recently opened"),
        "searchbox" => Loc.T("搜索或打开", "Search or open"), "deskicons" => Loc.T("桌面图标", "Desktop icons"), "eject" => Loc.T("弹出 USB 驱动器", "Eject USB drive"),
        "hotspot" => Loc.T("移动热点", "Mobile hotspot"),
        _ => button,
    };

    // Segoe Fluent Icons glyphs, close to Crest's icons; anything without its own shows its kind's.
    private static string DockItemGlyph(string id) => id switch
    {
        "start" => "", "apps" => "", "tray" => "", "status" => "", "deckisland" => "",
        "weather" => "", "clock" or "stopwatch" or "world" => "", "timer" => "", "battery" => "", "mic" => "",
        "title" or "equalizer" => "", "readings" or "temps" => "", "disk" => "", "calendar" or "date" => "",
        "downloads" => "", "todo" => "", "note" => "", "bluetooth" => "", "unread" => "", "wallpaper" => "",
        "sys:search" => "", "sys:taskview" => "", "sys:desktop" => "", "sys:recycle" => "", "sys:keyboard" => "",
        "sys:notifications" => "", "sys:theme" => "", "sys:eject" => "", "sys:hotspot" => "", "sys:searchbox" => "",
        _ when id.StartsWith(DockReplacementItems.ToolPrefix, StringComparison.Ordinal) => "",
        _ when id.StartsWith(DockReplacementItems.WindowsPrefix, StringComparison.Ordinal) => "",
        _ => "",
    };
}
