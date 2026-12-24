using System.Globalization;
using System.Text.RegularExpressions;

namespace DeckIsland.Core;

// The settings the bar's search changes by name (Crest's settingsTable.ts): the bar's size, look and switches, and the volume. A
// word counts where it starts a word of the setting's own name, in Chinese or English; the bar's name only joins one that does.
public static partial class DockReplacementSearch
{
    private static readonly (string Zh, string En) Bar = ("任务栏", "taskbar");

    public static readonly IReadOnlyList<DockSettingSpec> Settings =
    [
        new(DockSettingId.Height, ("高度", "Height"), true, "appearance", DockReplacementLayout.MinHeight, DockReplacementLayout.MaxHeight, 2, "px"),
        new(DockSettingId.IconSize, ("图标大小", "Icon size"), true, "appearance", DockReplacementLayout.MinIconSize, DockReplacementLayout.MaxIconSize, 2, "px"),
        new(DockSettingId.WidgetSize, ("小组件大小", "Widget size"), true, "appearance", DockReplacementLayout.MinWidgetScale, DockReplacementLayout.MaxWidgetScale, 5, "%"),
        new(DockSettingId.Transparency, ("透明度", "Transparency"), true, "appearance", 0, 100, 5, "%"),
        new(DockSettingId.Glass, ("玻璃", "Glass"), true, "appearance", Options: [("off", "关", "Off"), ("glass", "玻璃", "Glass"), ("plus", "Liquid Glass +", "Liquid Glass +")]),
        new(DockSettingId.AutoHide, ("自动隐藏", "Auto-hide"), true, "general", Toggle: true),
        new(DockSettingId.BatteryPercent, ("电池百分比", "Battery percentage"), true, "general", Toggle: true),
        new(DockSettingId.ClockSeconds, ("秒", "Seconds"), true, "items", Toggle: true),
        new(DockSettingId.Volume, ("音量", "Volume"), false, null, 0, 100, 5, "%"),
    ];

    /// <summary>A typed value inside the setting's limits, in whole units.</summary>
    public static int Clamp(DockSettingSpec spec, double value) => (int)Math.Round(Math.Min(spec.Max, Math.Max(spec.Min, value)), MidpointRounding.AwayFromZero);

    /// <summary>One step up or down from <paramref name="current"/>, held to the limits.</summary>
    public static int Nudged(DockSettingSpec spec, double current, int by) => Clamp(spec, current + by * spec.Step);

    [GeneratedRegex(@"^-?\d+(?:[.,]\d+)?(?:%|px)?$")] private static partial Regex NumberToken();
    // Latin words of one or two letters ("a", "to") are glue; CJK names can be short and stay.
    [GeneratedRegex(@"^[a-z]{1,2}$")] private static partial Regex Glue();

    private static readonly HashSet<string> OnWords = ["on", "开", "开启", "打开"], OffWords = ["off", "关", "关闭"];

    private static (List<string> Words, double? Value) Parse(string query)
    {
        double? value = null;
        var words = new List<string>();
        foreach (var token in Words(query))
        {
            if (NumberToken().IsMatch(token)) value = double.Parse(token.Replace("%", "").Replace("px", "").Replace(',', '.'), CultureInfo.InvariantCulture);
            else if (!Glue().IsMatch(token)) words.Add(token);
        }
        return (words, value);
    }

    private static List<string[]> NameWords((string Zh, string En) name) => [Words(name.Zh), Words(name.En)];
    private static bool StartsOne(IEnumerable<string> words, string w) => words.Any(n => n.StartsWith(w, StringComparison.Ordinal));

    /// <summary>The setting rows for the text: set to its number, a step up and down and its page, a switch flipped, or an option
    /// picked. A row is weak unless the whole own name was typed and it says what to do.</summary>
    public static List<DockSearchHit> SettingHits(string query, Func<string, string, string> t)
    {
        var (words, value) = Parse(query);
        var hits = new List<DockSearchHit>();
        if (words.Count == 0) return hits;
        // "on" is short enough to be dropped as glue, so the line itself is asked.
        var typed = Words(query);
        bool? wanted = typed.Any(OnWords.Contains) == typed.Any(OffWords.Contains) ? null : typed.Any(OnWords.Contains);
        foreach (var spec in Settings)
        {
            var own = NameWords(spec.Name);
            var named = words.Where(w => own.Any(ws => StartsOne(ws, w))).ToList();
            if (named.Count == 0) continue;
            var barWords = spec.OnBar ? NameWords(Bar).SelectMany(x => x).ToList() : [];
            var rest = words.Where(w => !named.Contains(w) && !StartsOne(barWords, w)).ToList();
            bool whole = own.Any(ws => string.Concat(ws) == string.Concat(named));
            string name = t(spec.Name.Zh, spec.Name.En);
            DockSearchHit Row(string suffix, string title, DockSearchAction action, bool sure) =>
                new($"setting:{spec.Id}:{suffix}", DockHitKind.Setting, title, action, Icon: "setting", Weak: !sure);
            if (spec.Options is { } options)
            {
                foreach (var o in options)
                    if (rest.All(w => Fold(o.Zh + " " + o.En).Contains(w, StringComparison.Ordinal)))
                        hits.Add(Row(o.Value, $"{name}: {t(o.Zh, o.En)}", new(DockSearchDo.Set, Setting: spec.Id, Choice: o.Value), whole && rest.Count > 0));
                continue;
            }
            if (spec.Toggle && wanted is { } on)
            {
                if (rest.All(w => OnWords.Contains(w) || OffWords.Contains(w) || w == "turn"))
                    hits.Add(Row(on ? "on" : "off", on ? t($"开启{name}", $"Turn on {name}") : t($"关闭{name}", $"Turn off {name}"), new(DockSearchDo.Set, Setting: spec.Id, Number: on ? 1 : 0), whole));
                continue;
            }
            if (rest.Count > 0) continue;
            if (spec.Toggle) { hits.Add(Row("toggle", t($"切换{name}", $"Toggle {name}"), new(DockSearchDo.Toggle, Setting: spec.Id), whole)); continue; }
            if (value is { } v)
            {
                int to = Clamp(spec, v);
                hits.Add(Row("set", t($"将{name}设为 {to} {spec.Unit}", $"Set {name} to {to} {spec.Unit}"), new(DockSearchDo.Set, Setting: spec.Id, Number: to), whole));
                continue;
            }
            hits.Add(Row("up", t($"增大{name}", $"Increase {name}"), new(DockSearchDo.Nudge, Setting: spec.Id, Number: 1), false));
            hits.Add(Row("down", t($"减小{name}", $"Decrease {name}"), new(DockSearchDo.Nudge, Setting: spec.Id, Number: -1), false));
            if (spec.Page is { } page) hits.Add(Row("page", t($"在设置中打开{name}", $"Open {name} in Settings"), new(DockSearchDo.Settings, page, Choice: "page"), whole));
        }
        return hits;
    }
}
