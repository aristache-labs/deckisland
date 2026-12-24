using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DeckIsland.Core;

public enum DockHitKind { Answer, App, Window, Tool, Setting, Widget, File, Command, Settings, Ai, Web }
public enum DockSearchDo { Copy, App, Window, Set, Nudge, Toggle, Settings, Widget, File, Reveal, Web, Path, Command, Ai, AiYes, AiNo }
public enum DockSettingId { Height, IconSize, WidgetSize, Transparency, Glass, AutoHide, BatteryPercent, ClockSeconds, Volume }

/// <summary>What a row does, as data; the panel carries it out.</summary>
public sealed record DockSearchAction(DockSearchDo Do, string Text = "", DockSettingId Setting = default, double Number = 0, string? Choice = null);

/// <summary>One row: Action on Enter or a click, Alt on Ctrl+Enter. A weak row shows but is never the one Enter runs unasked.</summary>
public sealed record DockSearchHit(string Key, DockHitKind Kind, string Title, DockSearchAction Action, string? Subtitle = null, string? Icon = null,
    DockSearchAction? Alt = null, bool Weak = false);

/// <summary>A setting the search changes by name: its names (Chinese, English), its page, its kind and limits.</summary>
public sealed record DockSettingSpec(DockSettingId Id, (string Zh, string En) Name, bool OnBar, string? Page, int Min = 0, int Max = 0, int Step = 0, string Unit = "",
    IReadOnlyList<(string Value, string Zh, string En)>? Options = null, bool Toggle = false)
{
    public bool Number => !Toggle && Options is null;
}

/// <summary>One text run from the search, newest first.</summary>
public sealed record DockSearchRecent(string Text);

// The bar's search, after Crest's taskbar/search: the rows each source returns and the order they show in, which row Enter runs, the
// settings changed by name, widgets by name, files, recent searches, a sum worked out, and a typed path or the web as the last row.
public static partial class DockReplacementSearch
{
    private static readonly DockHitKind[] Order = [DockHitKind.Answer, DockHitKind.App, DockHitKind.Window, DockHitKind.Tool, DockHitKind.Setting, DockHitKind.Widget, DockHitKind.File, DockHitKind.Command, DockHitKind.Settings, DockHitKind.Ai, DockHitKind.Web];
    public static readonly IReadOnlyDictionary<DockHitKind, int> GroupLimit = new Dictionary<DockHitKind, int>
    {
        [DockHitKind.Answer] = 1, [DockHitKind.App] = 5, [DockHitKind.Window] = 4, [DockHitKind.Tool] = 3, [DockHitKind.Setting] = 4, [DockHitKind.Widget] = 3,
        [DockHitKind.File] = 6, [DockHitKind.Command] = 1, [DockHitKind.Settings] = 1, [DockHitKind.Ai] = 1, [DockHitKind.Web] = 1,
    };
    private static readonly HashSet<DockHitKind> Local = [DockHitKind.Answer, DockHitKind.App, DockHitKind.Window, DockHitKind.Tool, DockHitKind.Setting, DockHitKind.Widget, DockHitKind.File];
    public const int RecentMax = 5;

    /// <summary>The rows in group order, each group cut to its limit, in the order its source gave them.</summary>
    public static List<DockSearchHit> Arrange(IEnumerable<DockSearchHit> hits)
    {
        var all = hits.ToList();
        return Order.SelectMany(kind => all.Where(h => h.Kind == kind).Take(GroupLimit[kind])).ToList();
    }

    /// <summary>The row Enter runs as the list appears: the best sure row on this PC; else a command said in words; else never the
    /// Settings' search nor a weak guess, the path or the web search. -1 for none.</summary>
    public static int FirstSelected(IReadOnlyList<DockSearchHit> hits)
    {
        int local = IndexOf(hits, h => Local.Contains(h.Kind) && !h.Weak);
        if (local >= 0) return local;
        int command = IndexOf(hits, h => h.Kind == DockHitKind.Command);
        if (command >= 0) return command;
        return IndexOf(hits, h => h.Kind != DockHitKind.Settings && !h.Weak);
    }

    /// <summary>The selected row once the list changed (files arrive late): the same row while it is there.</summary>
    public static int KeepSelected(string? key, IReadOnlyList<DockSearchHit> hits)
    {
        int at = key is null ? -1 : IndexOf(hits, h => h.Key == key);
        return at >= 0 ? at : FirstSelected(hits);
    }

    private static int IndexOf(IReadOnlyList<DockSearchHit> hits, Func<DockSearchHit, bool> test)
    {
        for (int i = 0; i < hits.Count; i++) if (test(hits[i])) return i;
        return -1;
    }

    /// <summary>Lower case without accents, as Crest's fold, so "Hohe" finds "Höhe".</summary>
    public static string Fold(string text)
    {
        var d = text.Normalize(NormalizationForm.FormD);
        var b = new StringBuilder(d.Length);
        foreach (var c in d) if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) b.Append(char.ToLowerInvariant(c));
        return b.ToString().Normalize(NormalizationForm.FormC);
    }

    private static string[] Words(string text) => Fold(text).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>A typed path opens with its app (a drive, a path on one, a network share); anything else searches the web. Null for nothing typed.</summary>
    public static DockSearchHit? WebOrPath(string query, Func<string, string, string> t)
    {
        var typed = query.Trim();
        if (typed.Length == 0) return null;
        var bare = typed.Length > 2 && typed[0] == '"' && typed[^1] == '"' ? typed[1..^1].Trim() : typed;
        string? path = DriveOnly().IsMatch(bare) ? bare + "\\" : DrivePath().IsMatch(bare) ? bare.Replace('/', '\\') : Share().IsMatch(bare) ? bare : null;
        if (path is not null)
            return new($"path:{path}", DockHitKind.Web, path, new(DockSearchDo.Path, path), t("回车打开该路径", "Enter opens the path"), "path");
        return new("web", DockHitKind.Web, t($"在网上搜索“{typed}”", $"Search the web for “{typed}”"), new(DockSearchDo.Web, typed), t("回车在浏览器中搜索", "Enter searches in the browser"), "web");
    }

    /// <summary>The Settings window on its Dock pages, for the settings the search does not change itself (DeckIsland's Settings has no search of its own).</summary>
    public static DockSearchHit SettingsSearch(string query, Func<string, string, string> t) =>
        new("settings", DockHitKind.Settings, t("打开 Dock 设置", "Open the Dock settings"), new(DockSearchDo.Settings, "general", Choice: "page"),
            t($"其他设置，例如“{query}”", $"For other settings, such as “{query}”"), "gear");

    // A sum only for text that asks for working out: a digit with an operator, never a date as file names carry it.
    [GeneratedRegex(@"[+\-*/^%×÷()]")] private static partial Regex Work();
    [GeneratedRegex(@"^\d{4}-\d{1,2}-\d{1,2}\b")] private static partial Regex Date();
    [GeneratedRegex(@"^[a-z]:$", RegexOptions.IgnoreCase)] private static partial Regex DriveOnly();
    [GeneratedRegex(@"^[a-z]:[\\/]", RegexOptions.IgnoreCase)] private static partial Regex DrivePath();
    [GeneratedRegex(@"^\\\\[^\\]+")] private static partial Regex Share();

    /// <summary>The row that asks the AI service: only on a click or when picked, never what Enter runs unasked. Null for a line too long to send.</summary>
    public static DockSearchHit? AskAi(string query, Func<string, string, string> t) => query.Trim() is { Length: > 1 and <= DockAiCommands.MaxSentence } text
        ? new("ai", DockHitKind.Ai, t($"问 AI：“{text}”", $"Ask AI: “{text}”"), new(DockSearchDo.Ai, text), t("将这句话发送到你设置的服务", "Sends this sentence to the service you set"), "sparkle", Weak: true) : null;

    /// <summary>The answer row for a sum, or null; Enter copies it.</summary>
    public static DockSearchHit? Answer(string query, Func<string, double?> sum)
    {
        var text = query.Trim();
        if (!text.Any(char.IsDigit) || !Work().IsMatch(text) || Date().IsMatch(text)) return null;
        if (sum(text) is not { } value || double.IsNaN(value) || double.IsInfinity(value)) return null;
        var shown = value.ToString("0.##########", CultureInfo.CurrentCulture);
        return shown == text ? null : new("answer", DockHitKind.Answer, shown, new(DockSearchDo.Copy, shown), text, "calc");
    }

    /// <summary>The files Windows' index found, names starting with the text first, the index's order otherwise; Ctrl+Enter shows the file in its folder.</summary>
    public static List<DockSearchHit> FileHits(IEnumerable<(string Name, string Path, bool Folder)> found, string query)
    {
        var first = Words(query).FirstOrDefault() ?? "";
        return found.OrderBy(f => Fold(f.Name).StartsWith(first, StringComparison.Ordinal) ? 0 : 1).Select(f =>
        {
            int cut = Math.Max(f.Path.LastIndexOf('\\'), f.Path.LastIndexOf('/'));
            return new DockSearchHit($"file:{f.Path}", DockHitKind.File, f.Name, new(DockSearchDo.File, f.Path), cut > 0 ? f.Path[..cut] : f.Path,
                f.Path, new(DockSearchDo.Reveal, f.Path));
        }).ToList();
    }

    /// <summary>The apps for the text, best first: names starting with it, then a word starting with it, then its initials, then
    /// anywhere; "Switch to" on one already open, where Enter brings it forward.</summary>
    public static List<DockSearchHit> AppHits(IEnumerable<(string Name, string Path)> apps, string query, Func<string, bool> running, Func<string, string, string> t)
    {
        var q = Fold(query.Trim());
        if (q.Length == 0) return [];
        int Rank(string name)
        {
            var n = Fold(name);
            if (n.StartsWith(q, StringComparison.Ordinal)) return 0;
            var words = n.Split((char[]?)[' ', '-', '_', '.'], StringSplitOptions.RemoveEmptyEntries);
            if (words.Any(w => w.StartsWith(q, StringComparison.Ordinal))) return 1;
            if (q.Length > 1 && string.Concat(words.Select(w => w[0])).StartsWith(q, StringComparison.Ordinal)) return 2;
            return n.Contains(q, StringComparison.Ordinal) ? 3 : -1;
        }
        return apps.Select(a => (a, rank: Rank(a.Name))).Where(x => x.rank >= 0).OrderBy(x => x.rank).ThenBy(x => x.a.Name.Length).Take(GroupLimit[DockHitKind.App])
            .Select(x => new DockSearchHit($"app:{x.a.Path}", DockHitKind.App, x.a.Name, new(DockSearchDo.App, x.a.Path),
                running(x.a.Path) ? t("切换到", "Switch to") : t("打开", "Open"), x.a.Path)).ToList();
    }

    /// <summary>The open windows whose title or app holds every word typed, titles starting with the first word first. The
    /// titles stay on this PC: they are shown and switched to, never sent or kept.</summary>
    public static List<DockSearchHit> WindowHits(IEnumerable<(long Handle, string Title, string App, string Exe)> windows, string query)
    {
        var words = Words(query);
        if (words.Length == 0) return [];
        return windows.Select(w => (w, Title: Fold(w.Title), All: Fold(w.Title + " " + w.App)))
            .Where(x => x.w.Title.Length > 0 && words.All(word => x.All.Contains(word, StringComparison.Ordinal)))
            .OrderBy(x => x.Title.StartsWith(words[0], StringComparison.Ordinal) ? 0 : 1).Take(GroupLimit[DockHitKind.Window])
            .Select(x => new DockSearchHit($"window:{x.w.Handle}", DockHitKind.Window, x.w.Title,
                new(DockSearchDo.Window, x.w.Handle.ToString(System.Globalization.CultureInfo.InvariantCulture)), x.w.App, x.w.Exe)).ToList();
    }

    /// <summary>Entries whose name, in either language, holds every word; names starting with the first word first.</summary>
    public static List<T> ByName<T>(string query, IEnumerable<T> list, Func<T, (string Zh, string En)> name)
    {
        var words = Words(query);
        if (words.Length == 0) return [];
        return list.Select(item => (item, folded: Fold(name(item).Zh + " " + name(item).En)))
            .Where(x => words.All(w => x.folded.Contains(w, StringComparison.Ordinal)))
            .OrderBy(x => x.folded.StartsWith(words[0], StringComparison.Ordinal) || Fold(name(x.item).En).StartsWith(words[0], StringComparison.Ordinal) ? 0 : 1)
            .Select(x => x.item).ToList();
    }

    /// <summary>The widgets by name: onto the bar, or off it when one is there already.</summary>
    public static List<DockSearchHit> WidgetHits(string query, IEnumerable<(string Id, string Zh, string En)> widgets, IReadOnlySet<string> onBar, Func<string, string, string> t) =>
        ByName(query, widgets, w => (w.Zh, w.En)).Select(w =>
        {
            bool add = !onBar.Contains(w.Id);
            return new DockSearchHit($"widget:{w.Id}", DockHitKind.Widget, t(w.Zh, w.En), new(DockSearchDo.Widget, w.Id, Number: add ? 1 : 0),
                add ? t("添加到任务栏", "Add to the bar") : t("从任务栏移除", "Remove from the bar"), "widget:" + w.Id);
        }).ToList();

    /// <summary><paramref name="text"/> on top of the recent searches, its older copy gone, cut to RecentMax; a blank text changes nothing.</summary>
    public static List<DockSearchRecent> Remember(IReadOnlyList<DockSearchRecent> list, string text)
    {
        text = text.Trim();
        if (text.Length == 0) return [.. list];
        return [new(text), .. list.Where(r => !string.Equals(r.Text.Trim(), text, StringComparison.OrdinalIgnoreCase)).Take(RecentMax - 1)];
    }

    /// <summary>The saved recent searches, or none for anything that is not a list of them.</summary>
    public static List<DockSearchRecent> ReadRecent(string? json)
    {
        try
        {
            var list = JsonSerializer.Deserialize<List<DockSearchRecent>>(json ?? "");
            return list is null || list.Any(r => r?.Text is null) ? [] : list.Take(RecentMax).ToList();
        }
        catch (JsonException) { return []; }
    }
}
