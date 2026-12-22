using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DeckIsland.Core;
using DeckIsland.Core.Agents;
using DeckIsland.Native;

namespace DeckIsland;

// "Agent" (AgentsSettingsPage): finds the coding agents installed on this PC and turns each on or off, which adds DeckIsland's
// hooks to its settings or takes them out again. The tools' table says where each tool's approvals and questions are answered,
// and what is still to do once one is on (SettingsAgents.Tools.cs); the styles of the tools' notices and the way to connect a
// tool that is not listed follow (AgentStylesSection, OtherToolsSection).
public sealed partial class SettingsWindow
{
    internal const int AgentsSettingsPage = 31;
    // Why the last turning on (On) or off of a tool failed, by the tool's id, until the tool is turned on or off again or the tools
    // are looked for again.
    private readonly Dictionary<string, (bool On, string Reason)> _agentProblems = new(StringComparer.Ordinal);
    // Set once the user looked for the tools while this window is open: the page then says what was found.
    private bool _agentsLooked;

    // brim.exe beside DeckIsland (or the development router DECKISLAND_HOOK_BRIM names), as the hooks run it; the hooks need it, so
    // without it nothing can be turned on.
    private static string BrimFile => BrimCommand.HookFile;

    // Whether each tool's hooks are in place, whether brim.exe is there, and the change of a tool's hooks (on: install; null when
    // done, else why not). The rendering of this page for checking puts its own in their place, so that no file is read or written.
    internal Func<AgentHarness, HookState> AgentHookState = harness => AgentHookFiles.State(harness, AgentPaths.Current(), BrimFile);
    internal Func<bool> AgentBrimPresent = () => File.Exists(BrimFile);
    internal Func<AgentHarness, bool, string?> AgentHookChange = (harness, on)
        => on ? AgentHookFiles.Install(harness, AgentPaths.Current(), BrimFile) : AgentHookFiles.Uninstall(harness, AgentPaths.Current());

    private void AgentsSettings()
    {
        bool brim = AgentBrimPresent();
        var found = S.AgentHarnessesFound.Select(AgentHarnesses.Find).OfType<AgentHarness>().ToList();
        var states = found.ToDictionary(h => h.Id, AgentHookState);
        // "重新查找" once there is a list to look again for; until then the empty table holds the button that looks.
        StackPanel? actions = null;
        if (found.Count > 0 || _agentsLooked)
        {
            actions = new StackPanel { Orientation = Orientation.Horizontal };
            if (found.Count > 0)
            {
                var off = found.Where(h => !IsOn(states[h.Id])).ToList();
                var on = found.Where(h => IsOn(states[h.Id])).ToList();
                var allOn = Outline(ActionButton(Loc.T("全部开启", "Turn all on"), () => TurnAgents(off, on: true))); allOn.IsEnabled = brim && off.Count > 0;
                var allOff = Outline(ActionButton(Loc.T("全部关闭", "Turn all off"), () => TurnAgents(on, on: false))); allOff.IsEnabled = on.Count > 0;
                foreach (var button in new[] { allOn, allOff }) { button.Margin = new Thickness(0, 0, 8, 0); actions.Children.Add(button); }
            }
            actions.Children.Add(ActionButton(Loc.T("重新查找", "Look again"), FindAgents, primary: true));
        }
        SectionTitle(Loc.T("本机的工具", "Tools on this PC"), actions, () => Loc.T(
            $"支持：{SupportedAgents()}。\n不支持：{UnsupportedAgents()}。\n开启时在工具的设置文件中加入 Hooks，关闭时删除。",
            $"Supported: {SupportedAgents()}.\nNot supported: {UnsupportedAgents()}.\nOn adds hooks to the tool’s settings file; off removes them."),
            description: found.Count == 0 ? Loc.T("把会话状态报告给灵动岛的 AI 编程工具。", "The coding tools that report their sessions to the island.")
                : Loc.T($"找到 {found.Count} 个工具。开启你使用的工具。", $"{Loc.Count(found.Count, "tool", "tools")} found. Turn on the ones you use."));
        WatchAgents(found);
        AgentToolsGroup(found, states, brim);

        AgentStylesSection([.. found.Where(h => states[h.Id] is HookState.Installed or HookState.Outdated)]);
        OtherToolsSection();
    }

    // Each name kept on one line where the list wraps ("TRAE CN" broke after "TRAE").
    private static string SupportedAgents() => AgentNames(AgentHarnesses.All.Select(h => h.Name));

    // The tools found but not supported: they are not listed, and are named here. Why each is not is in docs/agents.md.
    private static string UnsupportedAgents() => AgentNames(Loc.IsEnglish
        ? ["DeepSeek Harness", "QwenWork CN", "QwenWork"]
        : ["DeepSeek Harness", "千问办公", "QwenWork"]);

    private static string AgentNames(IEnumerable<string> names) => string.Join(Loc.T("、", ", "), names.Select(name => name.Replace(' ', ' ')));

    // Looks for the tools by their settings folders and program locations, and lists those found.
    private void FindAgents()
    {
        var paths = AgentPaths.Current();
        var found = AgentHarnesses.All.Where(h => AgentHarnesses.Detected(h, paths, p => File.Exists(p) || Directory.Exists(p))).Select(h => h.Id).ToList();
        _agentsLooked = true; _agentProblems.Clear(); _agentFlyout = null;
        Change(s => s.AgentHarnessesFound = found);
        ShowPage(AgentsSettingsPage);
    }

    // Turns each tool on (installs or updates its hooks) or off, then builds the page again with what each now has. A tool turned
    // on, updated or off has a session to report again before it counts as connected. one: the tool's own switch, whose steps
    // (what is left to do in the tool) open once it is on.
    private void TurnAgents(IEnumerable<AgentHarness> harnesses, bool on, bool one = false)
    {
        var changed = new List<string>();
        _agentFlyout = null;
        foreach (var harness in harnesses.ToList())
        {
            _agentProblems.Remove(harness.Id);
            if (AgentHookChange(harness, on) is { } failed) { _agentProblems[harness.Id] = (on, failed); continue; }
            changed.Add(harness.Id);
            if (one && on && harness.Steps.Count > 0) _agentFlyout = harness.Id;
        }
        if (changed.Count > 0 && S.AgentHarnessesSeen.Intersect(changed).Any()) Change(s => s.AgentHarnessesSeen.RemoveAll(changed.Contains));
        AgentHookPresence.Refresh(S.AgentHarnessesFound, Dispatcher);
        ShowPage(AgentsSettingsPage);
    }

    // A tool's first session after it was turned on marks it seen (AgentHarnessesSeen), while this page may show: the page is built
    // again once the found tools' marks differ from those it was built with, so "已连接" shows without opening it again. Checked
    // whenever the notices change and every two seconds, while no list is open on the page.
    private void WatchAgents(IReadOnlyList<AgentHarness> found)
    {
        string Seen() => string.Join(",", found.Where(h => S.AgentHarnessesSeen.Contains(h.Id)).Select(h => h.Id));
        string built = Seen();
        void Check()
        {
            if (_page == AgentsSettingsPage && _shownPopups.Count == 0 && Seen() != built) ShowPage(AgentsSettingsPage);
        }
        var watcher = new Border();
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += (_, _) => Check();
        Action changed = Check;
        watcher.Loaded += (_, _) => { timer.Start(); if (_app.Notices is { } center) center.Changed += changed; };
        watcher.Unloaded += (_, _) => { timer.Stop(); if (_app.Notices is { } center) center.Changed -= changed; };
        Target.Children.Add(watcher);
    }
    private FrameworkElement NoticeAppIcon(string name, string? iconRef, double size, NoticeCenter? center)
    {
        Image Picture(System.Windows.Media.Imaging.BitmapSource image)
        {
            var picture = new Image { Source = image, Width = size, Height = size, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
            return picture;
        }
        if (center?.Icons.Get(iconRef, out _) is { } image) return Picture(image);
        var plate = NoticeLetter.Plate(name, size, (Color)ColorConverter.ConvertFromString(_palette.Accent), iconRef: iconRef);
        if (center is null || !center.Icons.IsLoading(iconRef)) return plate;
        var holder = new Border { Child = plate };
        void Arrived(string loaded)
        {
            if (loaded != iconRef) return;
            center.Icons.Loaded -= Arrived;
            if (center.Icons.Get(iconRef, out _) is { } icon) holder.Child = Picture(icon);
        }
        center.Icons.Loaded += Arrived;
        return holder;
    }
}
