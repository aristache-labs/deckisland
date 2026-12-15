namespace DeckIsland.Core;

public enum WidgetKind { Empty, Weather, Monitor, Focus, Devices, Quotas, Today, Clock, Countdown, Todo, Note, ScreenTime, SunMoon, Progress }

public static class WidgetLayout
{
    public static string Title => Loc.T("小组件", "Widgets");

    // Keep retired timer values in the enum so saved numeric IDs remain stable.
    public static bool Available(WidgetKind kind) =>
        kind is not (WidgetKind.Empty or WidgetKind.Focus or WidgetKind.Countdown) && Enum.IsDefined(kind);

    public static WidgetKind[] Normalize(IEnumerable<WidgetKind>? slots)
    {
        var result = new WidgetKind[4];
        var seen = new HashSet<WidgetKind>();
        int index = 0;
        foreach (var kind in (slots ?? [WidgetKind.Weather, WidgetKind.Monitor, WidgetKind.Progress, WidgetKind.Devices]).Take(4))
            result[index++] = Available(kind) && seen.Add(kind) ? kind : WidgetKind.Empty;
        return result;
    }

    // Music playing does not replace the chosen parts: Minimal shows only them (Music can be one of them).
    public static CompactPart[] MinimalParts(bool focus, bool transfer, CompactPart? first, CompactPart? second)
    {
        CompactPart[] active = [.. new[] { (CompactPart.Focus, focus), (CompactPart.Transfer, transfer) }
            .Where(item => item.Item2).Select(item => item.Item1).Take(2)];
        return active.Length > 0 ? active : [.. new[] { first, second }.OfType<CompactPart>().Where(part => Enum.IsDefined(part) && part != CompactPart.Focus).Distinct()];
    }

    public static string Name(WidgetKind kind) => kind switch
    {
        WidgetKind.Weather => Loc.T("天气", "Weather"),
        WidgetKind.Monitor => Loc.T("系统监控", "System monitoring"),
        WidgetKind.Focus => Loc.T("专注计时器", "Focus timer"),
        WidgetKind.Devices => Loc.T("显示器与设备", "Display and devices"),
        WidgetKind.Today => Loc.T("今日", "Today"),
        WidgetKind.Clock => Loc.T("时钟", "Clock"),
        WidgetKind.Countdown => Loc.T("倒计时", "Countdown"),
        WidgetKind.Todo => Loc.T("待办", "To do"),
        WidgetKind.Note => Loc.T("便签", "Note"),
        WidgetKind.ScreenTime => Loc.T("屏幕使用时间", "Screen time"),
        WidgetKind.SunMoon => Loc.T("日月", "Sun and moon"),
        WidgetKind.Progress => Loc.T("进度", "Progress"),
        WidgetKind.Quotas => Loc.T("配额与用量", "Quotas and usage"),
        _ => Loc.T("空", "Empty")
    };
}
