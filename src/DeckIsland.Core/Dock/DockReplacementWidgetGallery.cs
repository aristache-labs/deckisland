namespace DeckIsland.Core;

/// <summary>One version a widget can be drawn in; the digital clock's two differ by <see cref="Date"/>.</summary>
public sealed record DockWidgetChoice(string? Variant, bool? Date = null);

// Settings → Dock → Widgets (Step 24), after Crest's widgets.ts and WidgetsPage.tsx: every widget's versions, which one the bar
// draws, what picking one saves, the arrow keys over the versions, and the page's search. Pure; `t` is Loc.T.
public static class DockReplacementWidgetGallery
{
    /// <summary>Crest's WIDGET_VARIANTS: each widget's versions, the first its default.</summary>
    public static readonly IReadOnlyDictionary<string, string[]> Variants = new Dictionary<string, string[]>
    {
        ["weather"] = ["temp", "icon", "condition", "hours", "range", "details", "forecast", "sun", "sky"],
        ["github"] = ["today", "overview"],
        ["clock"] = ["digital", "analog", "zones", "flip", "segment", "weather", "cardclock", "cardtoday", "cardflip"],
        ["readings"] = ["dials", "bars", "line", "net", "netcard"],
        ["timer"] = ["countdown", "ring"],
        ["disk"] = ["system", "all", "fullest"],
        ["title"] = ["text", "play", "cover", "disc", "track"],
        ["processes"] = ["cpu", "ram"],
        ["battery"] = ["ring", "cells", "gauge", "dots", "classic"],
        ["mic"] = ["mic", "both"],
        ["progress"] = ["day", "month", "year"],
        ["date"] = ["fulldate", "sheet", "week"],
        ["world"] = ["world", "cities"],
        ["bluetooth"] = ["lowest", "devices"],
        ["keepawake"] = ["icon", "left"],
        ["unread"] = ["badge", "each", "whatsapp"],
        ["screentime"] = ["total", "apps", "hourly", "card"],
        ["timeline"] = ["fullday", "ahead", "card"],
        ["wallpaper"] = ["thumb", "keys"],
    };

    private static readonly string[] ClockFaces = ["analog", "flip", "segment", "weather", "cardclock", "cardtoday", "cardflip"];

    /// <summary>The widgets whose right-click menu has rows of its own before DeckIsland's (Crest's hasWidgetMenu, with the clock and
    /// the date, whose menu opens Weather).</summary>
    public static bool HasMenu(string id) => id is "title" or "stopwatch" or "todo" or "keepawake" or "unread" or "wallpaper" or "clock" or "date";

    /// <summary>The clock's versions that can show seconds.</summary>
    public static bool ShowsSeconds(string? clock) => clock is "digital" or "cardclock" or "cardtoday";

    public static bool HasVersions(string id) => Variants.ContainsKey(id);

    /// <summary>The versions offered: the clock's digital one with and without the date, its faces, and Two time zones once a zone is set.</summary>
    public static IReadOnlyList<DockWidgetChoice> Choices(string id, bool zones)
    {
        if (id == "clock")
            return [new("digital", true), new("digital", false), .. ClockFaces.Select(f => new DockWidgetChoice(f)), .. zones ? [new DockWidgetChoice("zones")] : Array.Empty<DockWidgetChoice>()];
        return Variants.TryGetValue(id, out var list) ? [.. list.Select(v => new DockWidgetChoice(v))] : [new(null)];
    }

    /// <summary>The version a widget draws: its saved one, or its first for anything it does not know.</summary>
    public static string? VariantOf(IReadOnlyDictionary<string, string> saved, string id) =>
        !Variants.TryGetValue(id, out var list) ? null : saved.TryGetValue(id, out var v) && list.Contains(v) ? v : list[0];

    /// <summary>The index in Choices of the version the bar draws; the digital clock's by its date, also for Two time zones without a zone.</summary>
    public static int Chosen(string id, IReadOnlyDictionary<string, string> saved, bool date, bool zones)
    {
        if (id == "clock")
        {
            string? v = VariantOf(saved, "clock");
            int i = v == "digital" ? -1 : Choices("clock", zones).ToList().FindIndex(c => c.Variant == v);
            return i >= 0 ? i : date ? 0 : 1;
        }
        return Variants.TryGetValue(id, out var list) ? Array.IndexOf(list, VariantOf(saved, id)) : 0;
    }

    /// <summary>What picking `choice` saves: the version, or for the digital clock its date and no clock version; null when that is saved already.</summary>
    public static (Dictionary<string, string> Variants, bool Date)? Apply(IReadOnlyDictionary<string, string> saved, bool date, string id, DockWidgetChoice choice)
    {
        if (!HasVersions(id) || choice.Variant is null) return null;
        var next = new Dictionary<string, string>(saved);
        bool nextDate = date;
        if (id == "clock" && choice.Variant == "digital") { next.Remove("clock"); nextDate = choice.Date ?? date; }
        else next[id] = choice.Variant;
        bool same = nextDate == date && next.Count == saved.Count && next.All(p => saved.TryGetValue(p.Key, out var v) && v == p.Value);
        return same ? null : (next, nextDate);
    }

    /// <summary>The version an arrow key moves to from `at` of `count`, wrapping: Right and Down the next, Left and Up the previous, Home and End the ends.</summary>
    public static int? Step(string key, int at, int count) => key switch
    {
        "Right" or "Down" => (at + 1) % count,
        "Left" or "Up" => (at - 1 + count) % count,
        "Home" => 0,
        "End" => count - 1,
        _ => null,
    };

    /// <summary>Whether a widget's row shows for the page's search: its name or a version's, any case; everything for an empty search.</summary>
    public static bool Matches(string id, string name, string query, Func<string, string, string> t)
    {
        query = query.Trim();
        if (query.Length == 0) return true;
        bool Has(string s) => s.Contains(query, StringComparison.CurrentCultureIgnoreCase);
        return Has(name) || Has(id) || Choices(id, true).Any(c => Has(Label(c, t)));
    }

    /// <summary>A version's name under its preview, as Crest's VARIANT_LABEL.</summary>
    public static string Label(DockWidgetChoice c, Func<string, string, string> t) => c.Variant switch
    {
        null => "",
        "digital" => c.Date == false ? t("仅时间", "Time only") : t("时间和日期", "Time and date"),
        "temp" => t("温度", "Temperature"), "icon" => t("仅图标", "Icon only"), "condition" => t("图标和天气", "Icon and conditions"),
        "hours" or "ahead" => t("未来几小时", "Next hours"), "analog" => t("模拟", "Analog"), "zones" => t("两个时区", "Two time zones"),
        "dials" => t("圆盘", "Dials"), "bars" => t("条形", "Bars"), "line" => t("CPU 曲线", "CPU line"), "countdown" => t("倒计时", "Countdown"),
        "ring" => t("圆环", "Ring"), "system" => t("系统盘", "System drive"), "all" => t("所有驱动器", "All drives"), "fullest" => t("最满的驱动器", "Fullest drive"),
        "net" => t("网络曲线", "Network line"), "netcard" => t("网络卡片", "Card Network"), "cpu" => t("按 CPU", "By CPU"), "ram" => t("按内存", "By memory"), "cells" => t("格子", "Cells"),
        "gauge" => t("指针", "Needle"), "dots" => t("圆点", "Dots"), "classic" => t("经典", "Classic"), "coin" => t("币种", "Coin"), "stock" => t("股票", "Stock"),
        "portfolio" => t("组合", "Portfolio"), "text" => t("标题", "Title line"), "play" => t("带播放键", "With play button"), "cover" => t("封面和按键", "Cover and controls"),
        "disc" => t("圆形", "Round"), "track" => t("带进度", "With progress"), "mic" => t("仅麦克风", "Microphone only"), "both" => t("麦克风和声音", "Microphone and sound"),
        "flip" => t("翻页", "Flip"), "segment" => t("数码管", "Segment display"), "weather" => t("时间和天气", "Time and weather"), "cardclock" => t("时钟卡片", "Card Clock"), "cardtoday" => t("今日卡片", "Card Today"), "cardflip" => t("翻页卡片", "Card Flip"), "fulldate" => t("星期和日期", "Weekday and date"),
        "sheet" => t("日历页", "Calendar sheet"), "week" => t("周", "Week"), "world" => t("其他城市", "Another city"), "cities" => t("世界时钟", "World clocks"),
        "day" or "today" => t("今天", "Today"), "overview" => t("概览", "Overview"), "month" => t("本月", "Month"), "year" => t("今年", "Year"),
        "range" => t("最高和最低", "High and low"), "details" => t("详情", "Details"), "forecast" => t("未来几天", "Next days"), "sun" => t("日出和日落", "Sunrise and sunset"), "sky" => t("天气状况卡片", "Weather Conditions card"),
        "history" => t("最近 10 分钟", "Last 10 minutes"), "fans" => t("风扇", "Fans"), "lowest" => t("电量最低", "Lowest battery"), "devices" => t("所有设备", "All devices"),
        "left" => t("带剩余时间", "With time left"), "badge" => t("图标和计数", "Icon with count"), "each" => t("每个应用", "Each app on its own"), "whatsapp" => t("WhatsApp 卡片", "WhatsApp card"), "total" => t("总时间", "Total time"),
        "apps" => t("常用应用", "Top apps"), "hourly" => t("按小时", "By hour"), "fullday" => t("全天", "Whole day"), "card" => t("卡片", "Card"), "thumb" => t("预览", "Preview"),
        "keys" => t("预览和按键", "Preview and buttons"), "mrr" => "MRR", "visits" => t("访问", "Visits"), "traffic" => t("流量", "Traffic"), "workers" => "Workers",
        _ => c.Variant,
    };
}
