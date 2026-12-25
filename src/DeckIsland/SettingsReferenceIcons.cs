using System.Windows;
using System.Windows.Controls;
using DeckIsland.Core;

namespace DeckIsland;

public sealed partial class SettingsWindow
{
    private FrameworkElement? ReferenceSectionIcon(string title)
    {
        var (path, tint, edge, ink) = _page switch
        {
            0 when title == "Startup and resources" || title == "启动与资源占用" =>
                ("M12 2v10M6.3 6.3a8 8 0 1 0 11.4 0", "#1F4ADE80", "#4C4ADE80", "#6ee79a"),
            0 when title == "Theme" || title == "主题" =>
                ("M12 3a9 9 0 1 0 0 18V3z", "#1FA78BFA", "#4CA78BFA", "#b9a4ff"),
            0 when title == "Appearance" || title == "外观" =>
                ("M3 5h18v14H3zM3 9h18", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            0 when title == "Typography" || title == "字体" =>
                ("M4 7V5h16v2M9 19h6M12 5v14", "#1FFFB547", "#4CFFB547", "#ffb547"),
            0 when title == "Hover and animation" || title == "悬停与动画" =>
                ("M5 12h14M13 6l6 6-6 6", "#1F2DD4BF", "#4C2DD4BF", "#4fe0c9"),
            0 when title == "Window behavior" || title == "窗口行为" =>
                ("M3 5h18v14H3zM3 9h18", "#1F94A3B8", "#4C94A3B8", "#c2ccd9"),
            0 when title == "Compatibility" || title == "兼容性" =>
                ("M10 14a4 4 0 0 0 5.7 0l3-3a4 4 0 0 0 -5.7-5.7l-1 1M14 10a4 4 0 0 0 -5.7 0l-3 3a4 4 0 0 0 5.7 5.7l1-1", "#1FF472B6", "#4CF472B6", "#f58cc4"),
            1 when title == "Shortcuts" || title == "快捷操作" =>
                ("M8 7l-5 5 5 5M16 7l5 5-5 5", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            1 when title == "Notices" || title == "通知" =>
                ("M6 16v-5a6 6 0 0 1 12 0v5l2 2H4zM10 21h4", "#1FFFB547", "#4CFFB547", "#ffb547"),
            1 when title == "Collapsed style" || title == "收起样式" =>
                ("M3 5h18v14H3zM9 5v2h6V5", "#1FA78BFA", "#4CA78BFA", "#b9a4ff"),
            1 when title.StartsWith("Content · ", StringComparison.Ordinal) || title.StartsWith("显示内容 · ", StringComparison.Ordinal) =>
                ("M4 6h16M4 12h16M4 18h16", "#1F2DD4BF", "#4C2DD4BF", "#4fe0c9"),
            1 when title.StartsWith("Size and position · ", StringComparison.Ordinal) || title.StartsWith("尺寸与位置 · ", StringComparison.Ordinal) =>
                ("M4 9V4h5M20 9V4h-5M4 15v5h5M20 15v5h-5", "#1F94A3B8", "#4C94A3B8", "#c2ccd9"),
            2 when title == Loc.T("显示的页面", "Pages shown") =>
                ("M4 6h16M4 12h16M4 18h16", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            2 when title.StartsWith(Loc.T("页面尺寸 · ", "Page size · "), StringComparison.Ordinal) =>
                ("M4 9V4h5M20 9V4h-5M4 15v5h5M20 15v5h-5", "#1FA78BFA", "#4CA78BFA", "#b9a4ff"),
            2 when title == Loc.T("通用", "General") =>
                ("M4 6h16M4 12h10M4 18h16", "#1F2DD4BF", "#4C2DD4BF", "#4fe0c9"),
            HotkeysPage when title == Loc.T("展开与显示", "Expand and show") =>
                ("M4 9V4h5M20 9V4h-5M4 15v5h5M20 15v5h-5", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            HotkeysPage when title == Loc.T("位置与大小", "Position and size") =>
                ("M12 2v20M2 12h20M5 9l-3 3 3 3M19 9l3 3-3 3M9 5l3-3 3 3M9 19l3 3 3-3", "#1F2DD4BF", "#4C2DD4BF", "#4fe0c9"),
            HotkeysPage =>
                ("M4 6h16M4 12h16M4 18h16", "#1FA78BFA", "#4CA78BFA", "#b9a4ff"),
            CallsSettingsPage =>
                ("M12 3a3 3 0 0 0-3 3v6a3 3 0 0 0 6 0V6a3 3 0 0 0-3-3zM5 11a7 7 0 0 0 14 0M12 18v3", "#1F4ADE80", "#4C4ADE80", "#6ee79a"),
            HudSettingsPage when title == Loc.T("状态提示", "HUDs") =>
                ("M4 5h16v11H9l-5 4z", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            HudSettingsPage =>
                ("M12 3v4M12 17v4M3 12h4M17 12h4M6 6l2.5 2.5M15.5 15.5L18 18M6 18l2.5-2.5M15.5 8.5L18 6", "#1F4ADE80", "#4C4ADE80", "#6ee79a"),
            ThemePage when title == Loc.T("基础", "Basics") =>
                ("M12 3a9 9 0 1 0 0 18V3z", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            ThemePage when title == Loc.T("自定义", "Custom") =>
                ("M12 5v14M5 12h14", "#1F2DD4BF", "#4C2DD4BF", "#4fe0c9"),
            ThemePage when title == Loc.T("当前主题", "Current theme") =>
                ("M12 3a9 9 0 1 0 0 18a9 9 0 1 0 0-18zM12 11v5M12 8h.01", "#1F94A3B8", "#4C94A3B8", "#c2ccd9"),
            ThemePage when title == Loc.T("更多主题", "More themes") =>
                ("M12 3a9 9 0 1 0 0 18c1 0 2-.8 2-2s-1-1.5-1-2.5S14 15 15 15h2a4 4 0 0 0 4-4c0-4.4-4-8-9-8z", "#1FA78BFA", "#4CA78BFA", "#b9a4ff"),
            ThemePage when title == Loc.T("颜色", "Colors") =>
                ("M12 3a9 9 0 1 0 0 18c1 0 2-.8 2-2s-1-1.5-1-2.5S14 15 15 15h2a4 4 0 0 0 4-4c0-4.4-4-8-9-8z", "#1FF472B6", "#4CF472B6", "#f58cc4"),
            ThemePage when title == Loc.T("文字", "Text") =>
                ("M4 7V5h16v2M9 19h6M12 5v14", "#1FFFB547", "#4CFFB547", "#ffb547"),
            ThemePage when title == Loc.T("强调与状态", "Accent and states") =>
                ("M20 6L9 17l-5-5", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            ThemePage when title == Loc.T("时间与律动条", "Clock and equalizer") =>
                ("M12 3a9 9 0 1 0 0 18a9 9 0 1 0 0-18zM12 7v5l3 2", "#1F4ADE80", "#4C4ADE80", "#6ee79a"),
            ThemePage when title == Loc.T("专注计时器", "Focus timer") =>
                ("M12 6a7 7 0 1 0 0 14a7 7 0 0 0 0-14zM12 6c0-2 1-3 3-3", "#1FF87171", "#4CF87171", "#ff8585"),
            ThemePage when title == Loc.T("面板与收起形态", "Panel and collapsed view") =>
                ("M3 5h18v14H3zM9 5v2h6V5", "#1F94A3B8", "#4C94A3B8", "#c2ccd9"),
            ThemePage when title == Loc.T("控件", "Controls") =>
                ("M4 6h10M18 6h2M4 12h4M12 12h8M4 18h12M16 4v4M10 10v4M16 16v4", "#1F2DD4BF", "#4C2DD4BF", "#4fe0c9"),
            ThemePage when title == Loc.T("弹出层与提示", "Pop-ups and tooltips") =>
                ("M4 5h16v11H9l-5 4z", "#1FA78BFA", "#4CA78BFA", "#b9a4ff"),
            ThemePage when title == Loc.T("应用默认颜色", "Default app colors") =>
                ("M4 4h6v6H4zM14 4h6v6h-6zM4 14h6v6H4zM14 14h6v6h-6z", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            ThemePage when title == Loc.T("效果", "Effects") =>
                ("M12 3l2.5 5.5L20 9l-4 4 1 6-5-3-5 3 1-6-4-4 5.5-.5z", "#1FA78BFA", "#4CA78BFA", "#b9a4ff"),
            WidgetsSettingsPage when title == Loc.T("岛上的小组件", "On the island") =>
                ("M4 4h6v6H4zM14 4h6v6h-6zM4 14h6v6H4zM14 14h6v6h-6z", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            WidgetsSettingsPage when title == WidgetLayout.Name(WidgetKind.Clock) =>
                ("M12 3a9 9 0 1 0 0 18a9 9 0 1 0 0-18zM12 7v5l3 2", "#1F4ADE80", "#4C4ADE80", "#6ee79a"),
            WidgetsSettingsPage when title == WidgetLayout.Name(WidgetKind.Monitor) =>
                ("M3 12h4l3-8 4 16 3-8h4", "#1F2DD4BF", "#4C2DD4BF", "#4fe0c9"),
            WidgetsSettingsPage when title == WidgetLayout.Name(WidgetKind.ScreenTime) =>
                ("M3 20h18M6 16v-4M10 16V8M14 16v-6M18 16V5", "#1FFFB547", "#4CFFB547", "#ffb547"),
            WidgetsSettingsPage when title == Loc.T("换算", "Converter") =>
                ("M7 7h13l-3-3M17 17H4l3 3", "#1FF472B6", "#4CF472B6", "#f58cc4"),
            WidgetsSettingsPage when title == Loc.T("终端", "Terminal") =>
                ("M4 5h16v14H4zM8 10l2 2-2 2M12 14h4", "#1F94A3B8", "#4C94A3B8", "#c2ccd9"),
            WidgetsSettingsPage when title == Loc.T("截图与录屏", "Capture") =>
                ("M4 7h4l2-3h4l2 3h4v13H4zM12 10a3.5 3.5 0 1 0 0 7a3.5 3.5 0 1 0 0-7z", "#1FA78BFA", "#4CA78BFA", "#b9a4ff"),
            WidgetsSettingsPage when title == "Vault" =>
                ("M5 11h14v10H5zM8 11V7a4 4 0 0 1 8 0v4", "#1FF87171", "#4CF87171", "#ff8585"),
            ProfilesPage when title == Loc.T("配置", "Profiles") =>
                ("M12 3l9 5-9 5-9-5zM3 13l9 5 9-5", "#1FA78BFA", "#4CA78BFA", "#b9a4ff"),
            ProfilesPage when title == Loc.T("显示器", "Displays") =>
                ("M3 4h18v12H3zM8 20h8M12 16v4", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            ProfilesPage =>
                ("M4 8h13l-3-3M20 16H7l3 3", "#1F2DD4BF", "#4C2DD4BF", "#4fe0c9"),
            3 when title == Loc.T("提示", "Notifications") =>
                ("M6 16v-5a6 6 0 0 1 12 0v5l2 2H4zM10 21h4", "#1FFFB547", "#4CFFB547", "#ffb547"),
            3 when title == Loc.T("配额预测", "Quota forecast") =>
                ("M3 18l6-6 4 3 8-9M16 6h5v5", "#1F2DD4BF", "#4C2DD4BF", "#4fe0c9"),
            3 when title == Loc.T("同步", "Sync") =>
                ("M4 8h13l-3-3M20 16H7l3 3", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            3 when title == Loc.T("配额显示", "Quota display") =>
                ("M12 3a9 9 0 1 0 0 18a9 9 0 1 0 0-18z", "#1FA78BFA", "#4CA78BFA", "#b9a4ff"),
            3 or AgentSpeedSourcesPage =>
                ("M4 6c0-1.7 3.6-3 8-3s8 1.3 8 3-3.6 3-8 3-8-1.3-8-3zM4 6v12c0 1.7 3.6 3 8 3s8-1.3 8-3V6", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            4 or AgentSpeedCostPage =>
                ("M3 5h18v14H3zM3 10h18M9 10v9", "#1F4ADE80", "#4C4ADE80", "#6ee79a"),
            AgentSpeedSettingsPage =>
                ("M4 18a8 8 0 1 1 16 0M12 18l4-6", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            AgentSpeedEffectsPage =>
                ("M12 3l2.5 5.5L20 9l-4 4 1 6-5-3-5 3 1-6-4-4 5.5-.5z", "#1FA78BFA", "#4CA78BFA", "#b9a4ff"),
            AgentSpeedTrafficPage =>
                ("M4 8h13l-3-3M20 16H7l3 3", "#1F2DD4BF", "#4C2DD4BF", "#4fe0c9"),
            5 when title == Loc.T("收起时", "When collapsed") =>
                ("M3 5h18v8H3zM7 9h10", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            5 when title == Loc.T("展开时", "When expanded") =>
                ("M4 9V4h5M20 9V4h-5M4 15v5h5M20 15v5h-5", "#1F2DD4BF", "#4C2DD4BF", "#4fe0c9"),
            5 or 6 =>
                ("M9 18V5l11-2v13M9 18a3 2 0 1 1-6 0a3 2 0 1 1 6 0M20 16a3 2 0 1 1-6 0a3 2 0 1 1 6 0", "#1FA78BFA", "#4CA78BFA", "#b9a4ff"),
            MusicGesturesPage when title == Loc.T("鼠标拖动", "Mouse drag") =>
                ("M12 3a5 5 0 0 0-5 5v8a5 5 0 0 0 10 0V8a5 5 0 0 0-5-5zM12 3v6", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            MusicGesturesPage =>
                ("M3 5h18v14H3zM3 15h18", "#1F2DD4BF", "#4C2DD4BF", "#4fe0c9"),
            AgentsSettingsPage when title == "Tools on this PC" || title == "本机的工具" =>
                ("M4 5h16v14H4zM8 10l2 2-2 2M12 14h4", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            AgentsSettingsPage when title == "Notice styles" || title == "提示样式" =>
                ("M12 3l2.5 5.5L20 9l-4 4 1 6-5-3-5 3 1-6-4-4 5.5-.5z", "#1FA78BFA", "#4CA78BFA", "#b9a4ff"),
            NoticeAppsSettingsPage when title == "Windows notifications" || title == "Windows 通知" =>
                ("M6 16v-5a6 6 0 0 1 12 0v5l2 2H4zM10 21h4", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            NoticeAppsSettingsPage when title == "Other apps" || title == "其他应用" =>
                ("M4 4h6v6H4zM14 4h6v6h-6zM4 14h6v6H4zM14 14h6v6h-6z", "#1FA78BFA", "#4CA78BFA", "#b9a4ff"),
            NoticeAppsSettingsPage when title == "Command line and programs" || title == "命令行与程序" =>
                ("M4 5h16v14H4zM8 10l2 2-2 2M12 14h4", "#1F2DD4BF", "#4C2DD4BF", "#4fe0c9"),
            NoticeAppsSettingsPage when title == "Plugins" || title == "插件" =>
                ("M9 3v4M15 3v4M7 7h10v5a5 5 0 0 1 -10 0zM12 17v4", "#1FF472B6", "#4CF472B6", "#f58cc4"),
            ClipboardSyncSettingsPage when title == Loc.T("本机", "This device") =>
                ("M3 4h18v12H3zM8 20h8M12 16v4", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            ClipboardSyncSettingsPage when title == "Local network" || title == "局域网" =>
                ("M5 12.5a10 10 0 0 1 14 0M8.5 16a5 5 0 0 1 7 0M12 19.5h.01", "#1F2DD4BF", "#4C2DD4BF", "#4fe0c9"),
            ClipboardSyncSettingsPage when title == "Phone (browser)" || title == "手机（浏览器）" =>
                ("M7 2h10v20H7zM11 18h2", "#1FA78BFA", "#4CA78BFA", "#b9a4ff"),
            ClipboardSettingsPage when title == "History" || title == "历史" =>
                ("M3 12a9 9 0 1 0 9-9 9.7 9.7 0 00-6.7 2.8L3 8M3 3v5h5M12 7v5l3 2", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            ClipboardSettingsPage when title == "Clipboard tools" || title == "剪贴板工具" =>
                ("M14.7 6.3a4 4 0 0 1 -5.4 5.4L4 17v3h3l5.3-5.3a4 4 0 0 0 5.4-5.4l-2.5 2.5-2.4-.6-.6-2.4z", "#1F2DD4BF", "#4C2DD4BF", "#4fe0c9"),
            ClipboardSettingsPage when title == "Categories" || title == "分类" =>
                ("M3 7h7l2 2h9v10H3z", "#1FFFB547", "#4CFFB547", "#ffb547"),
            ClipboardSettingsPage when title == "Favorites" || title == "常用" =>
                ("M12 3l2.7 5.6 6.1.8-4.5 4.2 1.1 6.1L12 16.8 6.6 19.7l1.1-6.1L3.2 9.4l6.1-.8z", "#1FF472B6", "#4CF472B6", "#f58cc4"),
            7 when title == "Software update" || title == "软件更新" =>
                ("M12 3v12M7 10l5 5 5-5M4 21h16", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            7 when title == "Project" || title == "项目信息" =>
                ("M4 4h16v16H4zM8 9h8M8 13h8M8 17h5", "#1FA78BFA", "#4CA78BFA", "#b9a4ff"),
            DevicesSettingsPage when title == "When collapsed" || title == "收起时" =>
                ("M3 8h15v8H3zM21 11v2M6 11h6", "#1F4ADE80", "#4C4ADE80", "#6ee79a"),
            DevicesSettingsPage when title == "Battery thresholds" || title == "电量阈值" =>
                ("M12 3l10 18H2zM12 10v5M12 18h.01", "#1FFFB547", "#4CFFB547", "#ffb547"),
            DevicesSettingsPage when title == "Devices" || title == "设备" =>
                ("M4 14v-2a8 8 0 0 1 16 0v2M4 14h3v6H4zM17 14h3v6h-3z", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            MonitorSettingsPage when title == "General" || title == "常规" || title == "通用" =>
                ("M12 3a9 9 0 1 0 0 18c1 0 2-.8 2-2 0-.5-.2-1-.5-1.3-.3-.4-.5-.8-.5-1.2 0-1 .8-1.5 2-1.5H17a4 4 0 0 0 4-4c0-4.4-4-8-9-8zM7.5 11h.01M10 7.5h.01M14 7.5h.01", "#1FF472B6", "#4CF472B6", "#f58cc4"),
            MonitorSettingsPage when title == "When collapsed" || title == "收起时" =>
                ("M3 12h4l3-8 4 16 3-8h4", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            MonitorSettingsPage when title == "System monitor page" || title == "系统监控页面" =>
                ("M3 4h18v12H3zM8 20h8M12 16v4", "#1F2DD4BF", "#4C2DD4BF", "#4fe0c9"),
            MonitorSettingsPage when title == "Order on the page" || title == "页面顺序" =>
                ("M4 6h16M4 12h16M4 18h16", "#1FA78BFA", "#4CA78BFA", "#b9a4ff"),
            MonitorSettingsPage when title == "Sources" || title == "来源" =>
                ("M4 6c0-1.7 3.6-3 8-3s8 1.3 8 3-3.6 3-8 3-8-1.3-8-3zM4 6v12c0 1.7 3.6 3 8 3s8-1.3 8-3V6", "#1F94A3B8", "#4C94A3B8", "#c2ccd9"),
            SensorsPage when title == "Step 1: PawnIO driver" || title == "第一步：PawnIO 驱动" =>
                ("M7 7h10v10H7zM10 10h4v4h-4zM9 3v4M15 3v4M9 17v4M15 17v4M3 9h4M3 15h4M17 9h4M17 15h4", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            SensorsPage when title == "Step 2: Sensor service" || title == "第二步：传感器服务" =>
                ("M12 2v4M12 18v4M4.9 4.9l2.8 2.8M16.3 16.3l2.8 2.8M2 12h4M18 12h4M12 8a4 4 0 1 0 0 8 4 4 0 000-8z", "#1F4ADE80", "#4C4ADE80", "#6ee79a"),
            AgendaSettingsPage when title == "On the island" || title == "可在岛上回答" || title == "可在岛上审批" || title == "岛上提示" || title == "岛上的小组件" || title == "收起时显示" =>
                ("M3 12h4l3-8 4 16 3-8h4", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            AgendaSettingsPage when title == "Month" || title == "月历" =>
                ("M4 6h16v14H4zM4 10h16M8 3v4M16 3v4", "#1F2DD4BF", "#4C2DD4BF", "#4fe0c9"),
            AgendaSettingsPage when title == "Events" || title == "日程" =>
                ("M12 3a9 9 0 1 0 0 18 9 9 0 000-18zM12 7v5l3 2", "#1F4ADE80", "#4C4ADE80", "#6ee79a"),
            AgendaSettingsPage when title == "Reminders" || title == "提醒" =>
                ("M6 16v-5a6 6 0 0 1 12 0v5l2 2H4zM10 21h4", "#1FFFB547", "#4CFFB547", "#ffb547"),
            AgendaSettingsPage when title == "To-dos" || title == "待办" =>
                ("M4 6l2 2 3-3M11 7h9M4 13l2 2 3-3M11 14h9M4 20h.01M11 20h9", "#1FA78BFA", "#4CA78BFA", "#b9a4ff"),
            AgendaSettingsPage when title == "Notices" || title == "通知" =>
                ("M3 6h18v12H3zM3 7l9 6 9-6", "#1FF472B6", "#4CF472B6", "#f58cc4"),
            AgendaSettingsPage when title == "Data" || title == "数据" =>
                ("M4 6c0-1.7 3.6-3 8-3s8 1.3 8 3-3.6 3-8 3-8-1.3-8-3zM4 6v12c0 1.7 3.6 3 8 3s8-1.3 8-3V6M4 12c0 1.7 3.6 3 8 3s8-1.3 8-3", "#1F94A3B8", "#4C94A3B8", "#c2ccd9"),
            TransferSettingsPage when title == "Dragging out" || title == "拖出" =>
                ("M12 3v12M7 10l5 5 5-5M4 21h16", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            TransferSettingsPage when title == "Categories" || title == "分类" =>
                ("M3 7h7l2 2h9v10H3z", "#1FFFB547", "#4CFFB547", "#ffb547"),
            InputMethodsPage when title == "Mode" || title == "工作模式" =>
                ("M3 6h18v12H3zM7 10h1M11 10h1M15 10h1M7 14h10", "#1FFFB547", "#4CFFB547", "#ffb547"),
            InputMethodsPage when title == "Quick switching" || title == "快捷切换" =>
                ("M13 2L4 14h7l-1 8 9-12h-7z", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            InputMethodsPage when title == "Cycle participants and order" || title == "参与循环与顺序" =>
                ("M4 6h16M4 12h16M4 18h16", "#1F2DD4BF", "#4C2DD4BF", "#4fe0c9"),
            MailSettingsPage when title == "Connected mailboxes" || title == "已连接的邮箱" =>
                ("M3 6h18v12H3zM3 7l9 6 9-6", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            MailSettingsPage when title == "Verification codes" || title == "验证码" =>
                ("M5 11h14v10H5zM8 11V7a4 4 0 0 1 8 0v4", "#1F4ADE80", "#4C4ADE80", "#6ee79a"),
            MailSettingsPage when title == "Calendar" || title == "日历" =>
                ("M4 6h16v14H4zM4 10h16M8 3v4M16 3v4", "#1FFFB547", "#4CFFB547", "#ffb547"),
            _ when _page >= _pages.Length && title is "Durations" or "时长" or "Pomodoro" or "番茄钟" =>
                ("M12 6a7 7 0 1 0 0 14a7 7 0 0 0 0-14zM12 6c0-2 1-3 3-3", "#1FF87171", "#4CF87171", "#ff8585"),
            _ when _page >= _pages.Length && title is "Starting time" or "起始时间" or "Countdown" or "倒计时" =>
                ("M6 3h12M6 21h12M7 3c0 5 10 7 10 18M17 3c0 5-10 7-10 18", "#1FFFB547", "#4CFFB547", "#ffb547"),
            _ when _page >= _pages.Length && title is "Laps" or "计圈" or "Stopwatch" or "秒表" =>
                ("M12 9v4M9 2h6M12 5a8 8 0 1 0 0 16a8 8 0 0 0 0-16z", "#1F2DD4BF", "#4C2DD4BF", "#4fe0c9"),
            _ when _page >= _pages.Length && title.Contains(ModuleVersionMark, StringComparison.Ordinal) =>
                ("M12 3a9 9 0 1 0 0 18a9 9 0 1 0 0-18zM12 7v5l3 2", "#1F4ADE80", "#4C4ADE80", "#6ee79a"),
            _ when _page >= _pages.Length && title is "Mini apps" or "小应用" =>
                ("M4 6h16M4 12h16M4 18h16", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            _ when _page >= _pages.Length && title is "Timers" or "计时器" =>
                ("M4 4h6v6H4zM14 4h6v6h-6zM4 14h6v6H4zM14 14h6v6h-6z", "#1FA78BFA", "#4CA78BFA", "#b9a4ff"),
            ModulesPage when title is "View" or "视图" =>
                ("M4 6h16M4 12h16M4 18h10", "#1F94A3B8", "#4C94A3B8", "#c2ccd9"),
            ModulesPage when title == "Plugin system" || title == "插件系统" =>
                ("M4 4h6v6H4zM14 4h6v6h-6zM4 14h6v6H4zM17 14v6M14 17h6", "#1F2DD4BF", "#4C2DD4BF", "#4fe0c9"),
            ModulesPage when title is "Installed modules" or "已安装的模组" =>
                ("M3 7l9-4 9 4-9 4zM3 7v10l9 4 9-4V7", "#1FA78BFA", "#4CA78BFA", "#b9a4ff"),
            ModulesPage when title == "Overview" =>
                ("M3 12h4l3-8 4 16 3-8h4", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            ModulesPage when title == "Timers" =>
                ("M12 3a9 9 0 1 0 0 18 9 9 0 000-18zM12 7v5l3 2", "#1F4ADE80", "#4C4ADE80", "#6ee79a"),
            NoticesSettingsPage when title == "Collapsed view" || title == "收起外观" =>
                ("M3 12h4l3-8 4 16 3-8h4", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            NoticesSettingsPage when title == "Flash" || title == "闪动" =>
                ("M13 2L4 14h7l-1 8 9-12h-7z", "#1FFFB547", "#4CFFB547", "#ffb547"),
            NoticesSettingsPage when title == "Stay" || title == "常驻" =>
                ("M12 3a9 9 0 1 0 0 18 9 9 0 000-18zM12 7v5l3 2", "#1FA78BFA", "#4CA78BFA", "#b9a4ff"),
            NoticesSettingsPage when title == "Sounds" || title == "提示音" =>
                ("M4 9v6h4l5 4V5L8 9zM16 9a4 4 0 0 1 0 6M19 6a8 8 0 0 1 0 12", "#1FF472B6", "#4CF472B6", "#f58cc4"),
            NoticesSettingsPage when title == "Quiet times" || title == "免打扰" =>
                ("M20 14A8 8 0 1 1 10 4a6.5 6.5 0 0 0 10 10z", "#1F2DD4BF", "#4C2DD4BF", "#4fe0c9"),
            NoticesSettingsPage when title == "Notice history" || title == "通知历史" =>
                ("M3 12a9 9 0 1 0 9-9 9.7 9.7 0 00-6.7 2.8L3 8M3 3v5h5M12 7v5l3 2", "#1F94A3B8", "#4C94A3B8", "#c2ccd9"),
            ShelfLayoutSettingsPage when title == "Show" || title == "显示" || title == "显示内容" =>
                ("M2 12s4-7 10-7 10 7 10 7-4 7-10 7-10-7-10-7zM12 9a3 3 0 1 0 0 6 3 3 0 000-6z", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            ShelfLayoutSettingsPage when title == "Column widths" || title == "两栏宽度" =>
                ("M3 5h18v14H3zM12 5v14", "#1F2DD4BF", "#4C2DD4BF", "#4fe0c9"),
            ShelfLayoutSettingsPage when title == "Arrangement" || title == "排列方式" =>
                ("M4 4h7v16H4zM13 4h7v16h-7z", "#1FA78BFA", "#4CA78BFA", "#b9a4ff"),
            ShelfLayoutSettingsPage when title == "How the clipboard shows entries" || title == "剪贴板的显示方式" =>
                ("M9 3h6v3H9zM7 5H5v16h14V5h-2", "#1F4ADE80", "#4C4ADE80", "#6ee79a"),
            ShelfLayoutSettingsPage when title == "How the file transfer shows files" || title == "文件中转的显示方式" =>
                ("M3 7h7l2 2h9v10H3z", "#1FFFB547", "#4CFFB547", "#ffb547"),
            WeatherSettingsPage when title == "Location" || title == "位置" =>
                ("M12 21s-7-6.2-7-11.5A7 7 0 0 1 19 9.5C19 14.8 12 21 12 21zM12 7a2.5 2.5 0 1 0 0 5 2.5 2.5 0 000-5z", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            WeatherSettingsPage when title == "Display" || title == "显示" || title == "显示器" =>
                ("M4 6h10M18 6h2M4 12h4M12 12h8M4 18h12M16 4v4M10 10v4M16 16v4", "#1F2DD4BF", "#4C2DD4BF", "#4fe0c9"),
            WeatherSettingsPage when title == "When collapsed" || title == "收起时" =>
                ("M3 12h4l3-8 4 16 3-8h4", "#1FA78BFA", "#4CA78BFA", "#b9a4ff"),
            WeatherSettingsPage when title == "Alerts" || title == "提醒" =>
                ("M12 3l10 18H2zM12 10v5M12 18h.01", "#1FFFB547", "#4CFFB547", "#ffb547"),
            DockSettingsPage when title == Loc.T("行为", "Behaviour") =>
                ("M4 6h10M18 6h2M4 12h4M12 12h8M4 18h12M16 4v4M10 10v4M16 16v4", "#1F4C8DFF", "#474C8DFF", "#7FB0FF"),
            DockSettingsPage when title == Loc.T("显示器", "Displays") =>
                ("M3 4h18v12H3zM8 20h8M12 16v4", "#1F2DD4BF", "#4C2DD4BF", "#4FE0C9"),
            DockSettingsPage when title == Loc.T("状态图标", "Status icons") =>
                ("M5 12.5a10 10 0 0 1 14 0M8.5 16a5 5 0 0 1 7 0M12 19.5h.01", "#1FA78BFA", "#4CA78BFA", "#B9A4FF"),
            DockAppearancePage when title == Loc.T("栏布局", "Bar layout") =>
                ("M4 4h16v16H4zM4 15h16M8 17.5h1M12 17.5h1M16 17.5h1", "#207fb0ff", "#507fb0ff", "#7fb0ff"),
            DockAppearancePage when title == Loc.T("开始图标", "Start icon") =>
                ("M4 4h7v7H4zM13 4h7v7h-7zM4 13h7v7H4zM13 13h7v7h-7z", "#1F6CD0FB", "#4C6CD0FB", "#6cd0fb"),
            DockAppearancePage when title == Loc.T("大小", "Size") =>
                ("M4 9V4h5M20 15v5h-5M4 4l6 6M20 20l-6-6", "#206ee79a", "#506ee79a", "#6ee79a"),
            DockAppearancePage when title == Loc.T("背景与玻璃", "Background and glass") =>
                ("M12 3l8 4.5v9L12 21l-8-4.5v-9z M12 12l8-4.5M12 12v9M12 12L4 7.5", "#20b9a4ff", "#50b9a4ff", "#b9a4ff"),
            DockAppsPage when title == Loc.T("任务栏按钮", "Taskbar buttons") =>
                ("M3 5h18v14H3zM3 9h18M7 7h.01M10 7h.01", "#207fb0ff", "#507fb0ff", "#7fb0ff"),
            DockAppsPage when title == Loc.T("图标放大", "Icon magnification") =>
                ("M10.5 4a6.5 6.5 0 1 0 0 13a6.5 6.5 0 0 0 0-13zM15.5 15.5L21 21M10.5 8v5M8 10.5h5", "#1F2DD4BF", "#4C2DD4BF", "#4FE0C9"),
            DockAppsPage when title == Loc.T("固定的应用", "Pinned apps") =>
                ("M9 3h6l-1 6 4 3v2H6v-2l4-3zM12 14v7", "#20f58cc4", "#50f58cc4", "#f58cc4"),
            DockItemsPage or DockOtherItemsPage when title == Loc.T("左侧", "Left") =>
                ("M4 5h16v14H4zM9 5v14", "#1F4C8DFF", "#474C8DFF", "#7fb0ff"),
            DockItemsPage or DockOtherItemsPage when title == Loc.T("居中", "Center") =>
                ("M4 5h7v14H4zM13 5h7v14h-7z", "#1F2DD4BF", "#4C2DD4BF", "#4fe0c9"),
            DockItemsPage or DockOtherItemsPage when title == Loc.T("右侧", "Right") =>
                ("M4 5h16v14H4zM15 5v14", "#1FA78BFA", "#4CA78BFA", "#b9a4ff"),
            _ => ("", "", "", "")
        };
        if (path.Length == 0) return null;
        return new Border
        {
            Width = 44, Height = 44, CornerRadius = new CornerRadius(12),
            Margin = new Thickness(0, 0, 16, 0), VerticalAlignment = VerticalAlignment.Center,
            BorderThickness = new Thickness(1), Background = UI.Brush(tint),
            BorderBrush = UI.Brush(edge), IsHitTestVisible = false,
            Child = Stroke(path, 22, 22, _palette.Dark ? ink : TextSecondary)
        };
    }
}
