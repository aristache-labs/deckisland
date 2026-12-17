using DeckIsland.Core;

namespace DeckIsland;

// The names and Segoe glyphs of what the replacement Dock's zones hold, for Settings → Dock → Items and the bar alike.
internal static class DockItemInfo
{
    public static string Name(string id)
    {
        if (id.StartsWith(DockReplacementItems.ToolPrefix, StringComparison.Ordinal)) return ToolName(id[DockReplacementItems.ToolPrefix.Length..]);
        if (id.StartsWith(DockReplacementItems.WindowsPrefix, StringComparison.Ordinal)) return WindowsButtonName(id[DockReplacementItems.WindowsPrefix.Length..]);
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
            "cpuram" => Loc.T("CPU 与内存", "CPU & RAM"),
            "bluetooth" => Loc.T("设备电量", "Device batteries"), "keepawake" => Loc.T("保持唤醒", "Keep awake"), "unread" => Loc.T("未读", "Unread"),
            "screentime" => Loc.T("屏幕使用时间", "Screen Time"), "timeline" => Loc.T("一天时间线", "Day timeline"), "wallpaper" => Loc.T("壁纸", "Wallpaper"),
            "revenue" => Loc.T("收入", "Revenue"), "cloudflare" => "Cloudflare",
            _ => id,
        };
    }

    private static string ToolName(string tool) => tool switch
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

    private static string WindowsButtonName(string button) => button switch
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
    public static string Glyph(string id) => id switch
    {
        "start" => "", "apps" => "", "tray" => "", "status" => "", "deckisland" => "",
        "weather" => "", "clock" or "stopwatch" or "world" => "", "timer" => "", "battery" => "", "mic" => "",
        "title" or "equalizer" => "", "readings" or "temps" or "cpuram" => "", "disk" => "", "calendar" or "date" => "",
        "downloads" => "", "todo" => "", "note" => "", "keepawake" => "", "bluetooth" => "", "unread" => "", "wallpaper" => "",
        "sys:search" => "", "sys:taskview" => "", "sys:desktop" => "", "sys:recycle" => "", "sys:keyboard" => "",
        "sys:notifications" => "", "sys:theme" => "", "sys:eject" => "", "sys:hotspot" => "", "sys:searchbox" => "",
        "sys:widgets" => "", "sys:input" => "", "sys:privacy" => "", "sys:dnd" => "", "sys:recent" => "", "sys:deskicons" => "",
        _ when id.StartsWith(DockReplacementItems.ToolPrefix, StringComparison.Ordinal) => "",
        _ when id.StartsWith(DockReplacementItems.WindowsPrefix, StringComparison.Ordinal) => "",
        _ => "",
    };
}
