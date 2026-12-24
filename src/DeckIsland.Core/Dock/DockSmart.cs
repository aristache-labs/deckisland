using System.Globalization;
using System.Text.RegularExpressions;

namespace DeckIsland.Core;

// What the dock's search can do with a typed line, after lumabar's Smart Search: settings for the dock and the volume said in plain
// words ("volume 30", "dock to the top", "make the dock bigger"), in English, Romanian or Chinese, a sum worked out, or a web search.
public enum DockCommandKind { None, Volume, Mute, Brightness, Edge, Bigger, Smaller, AutoHide, Lock, OpenSettings, OpenWidgets, TaskManager, Answer, WebSearch }
public sealed record DockCommand(DockCommandKind Kind, string Text, int Number = 0, DockEdge Edge = DockEdge.Bottom, bool On = false);

public static partial class DockSmart
{
    // The command a line asks for; None when it asks for nothing the dock knows (apps are matched apart).
    public static DockCommand Parse(string line)
    {
        var text = line.Trim();
        var lower = text.ToLowerInvariant();
        if (lower.Length == 0) return new(DockCommandKind.None, text);
        if (VolumePattern().Match(lower) is { Success: true } volume && int.TryParse(volume.Groups["n"].Value, out var level))
            return new(DockCommandKind.Volume, text, Math.Clamp(level, 0, 100));
        if (BrightnessPattern().Match(lower) is { Success: true } bright && int.TryParse(bright.Groups["n"].Value, out var light))
            return new(DockCommandKind.Brightness, text, Math.Clamp(light, 0, 100));
        if (MutePattern().Match(lower) is { Success: true } mute) return new(DockCommandKind.Mute, text, On: mute.Groups["on"].Success);
        bool dock = Has(lower, "dock", "bara", "程序坞", "任务栏");
        if (dock && Has(lower, "top", "sus", "顶")) return new(DockCommandKind.Edge, text, Edge: DockEdge.Top);
        if (dock && Has(lower, "bottom", "jos", "底")) return new(DockCommandKind.Edge, text, Edge: DockEdge.Bottom);
        if (dock && Has(lower, "bigger", "larger", "mai mare", "大")) return new(DockCommandKind.Bigger, text);
        if (dock && Has(lower, "smaller", "mai mic", "小")) return new(DockCommandKind.Smaller, text);
        if (Has(lower, "auto-hide", "autohide", "auto hide", "ascunde automat", "自动隐藏"))
            return new(DockCommandKind.AutoHide, text, On: !Has(lower, " off", "dezactiv", "opreste", "关"));
        if (dock && Has(lower, "unlock", "deblocheaza", "解锁")) return new(DockCommandKind.Lock, text, On: false);
        if (dock && Has(lower, "lock", "blocheaza", "锁定")) return new(DockCommandKind.Lock, text, On: true);
        if (Has(lower, "task manager", "taskmgr", "manager de activitati", "任务管理器")) return new(DockCommandKind.TaskManager, text);
        if (Has(lower, "widget", "小组件")) return new(DockCommandKind.OpenWidgets, text);
        if (Has(lower, "settings", "setari", "setări", "设置")) return new(DockCommandKind.OpenSettings, text);
        if (Sum(lower) is { } answer) return new(DockCommandKind.Answer, answer.ToString("0.########", CultureInfo.InvariantCulture));
        return new(DockCommandKind.None, text);
    }

    private static bool Has(string text, params string[] words) => words.Any(word => text.Contains(word, StringComparison.Ordinal));

    private const string Set = @"^(?:(?:set|turn|change|put|make|把|将)\s*)?(?:the\s+|my\s+)?", Level = @"\s*(?:(?:up|down)\s+)?(?:to|at|la|设为|调到|到)?\s*(?<n>\d{1,3})\s*(?:%|percent)?$";
    [GeneratedRegex(Set + "(?:screen\\s+)?(?:brightness|luminozitate|屏幕亮度|亮度)" + Level)]
    private static partial Regex BrightnessPattern();
    // "on" is the sound off.
    [GeneratedRegex(@"^(?:(?<on>mute|silence|静音)|unmute|取消静音)(?:\s+(?:the\s+|my\s+)?(?:sound|volume|audio|pc|computer))?$|^turn\s+(?:the\s+)?(?:sound|audio)\s+(?:(?<on>off)|on)$|^turn\s+(?:(?<on>off)|on)\s+(?:the\s+)?(?:sound|audio)$")]
    private static partial Regex MutePattern();

    [GeneratedRegex(Set + "(?:volume|volum|vol|音量)" + Level)]
    private static partial Regex VolumePattern();

    [GeneratedRegex(@"^[\d\s\.\+\-\*/\(\)]+$")]
    private static partial Regex SumPattern();

    // A sum of numbers, + - * / and brackets, worked out; null for anything else, a sum that does not parse or a division by zero.
    public static double? Sum(string text)
    {
        if (!SumPattern().IsMatch(text) || !text.Any(char.IsDigit) || !text.Any(c => c is '+' or '-' or '*' or '/')) return null;
        int at = 0;
        try
        {
            double value = Expression(text.Replace(" ", ""), ref at);
            return at == text.Replace(" ", "").Length && double.IsFinite(value) ? value : null;
        }
        catch (FormatException) { return null; }
    }

    private static double Expression(string s, ref int at)
    {
        double value = Term(s, ref at);
        while (at < s.Length && s[at] is '+' or '-') { char op = s[at++]; double right = Term(s, ref at); value = op == '+' ? value + right : value - right; }
        return value;
    }

    private static double Term(string s, ref int at)
    {
        double value = Factor(s, ref at);
        while (at < s.Length && s[at] is '*' or '/') { char op = s[at++]; double right = Factor(s, ref at); value = op == '*' ? value * right : value / right; }
        return value;
    }

    private static double Factor(string s, ref int at)
    {
        if (at < s.Length && s[at] == '-') { at++; return -Factor(s, ref at); }
        if (at < s.Length && s[at] == '(')
        {
            at++;
            double inner = Expression(s, ref at);
            if (at >= s.Length || s[at] != ')') throw new FormatException();
            at++;
            return inner;
        }
        int start = at;
        while (at < s.Length && (char.IsDigit(s[at]) || s[at] == '.')) at++;
        return double.Parse(s[start..at], NumberStyles.Float, CultureInfo.InvariantCulture);
    }
}
