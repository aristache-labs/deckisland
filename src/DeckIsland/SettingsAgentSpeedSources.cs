using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using DeckIsland.Core;
using AgentSpeed.Core.Monitoring;
using DeckIsland.Core.AgentSpeed;

namespace DeckIsland;

// The two pages under "智能体速度": Effects (moved from the main page) and Data sources, where each source can be turned off and
// each transcript format read from other folders, as in agent-speed's Data Sources page.
public sealed partial class SettingsWindow
{
    internal const int AgentSpeedEffectsPage = 40, AgentSpeedSourcesPage = 41;

    private void AgentSpeedEffectsSettings()
    {
        var preview = AgentSpeedButton(Loc.T("预览效果", "Preview effects"), () => _app.PreviewSpeed());
        async Task UpdatePreview()
        {
            if (_app.SpeedPreviewRemainingMs <= 0) return;
            preview.IsEnabled = false;
            preview.Content = Loc.T("正在预览…", "Previewing…");
            while (_app.SpeedPreviewRemainingMs is > 0 and var remaining)
                await Task.Delay(TimeSpan.FromMilliseconds(remaining)).ConfigureAwait(false);

            await Dispatcher.InvokeAsync(() =>
            {
                preview.Content = Loc.T("预览效果", "Preview effects");
                preview.IsEnabled = true;
            });
        }
        preview.Click += (_, _) => _ = UpdatePreview();
        _ = UpdatePreview();
        Target.Children.Add(AgentSpeedCard(AgentSpeedRow("M 2,12 L 6,8 L 9,10 L 14,3 M 10,3 H 14 V 7",
            Loc.T("强度", "Intensity"), Loc.T("光晕和动画的强度。系统关闭动画时不显示效果。", "Controls the glow and motion. Effects follow your animation settings."),
            ProfileCombo(Loc.T("强度", "Intensity"), [Loc.T("关闭", "Off"), Loc.T("柔和", "Soft"), Loc.T("标准", "Standard"), Loc.T("最大", "Max")], (int)S.SpeedIntensity, index => Change(s => s.SpeedIntensity = (SpeedIntensity)index), width: 150))));
        Target.Children.Add(AgentSpeedCard(AgentSpeedRow("M 8,1 L 10,6 L 15,8 L 10,10 L 8,15 L 6,10 L 1,8 L 6,6 Z",
            Loc.T("庆祝新纪录", "Celebrate new peaks"), Loc.T("今天的速度创新高时，圆环迸出金色光芒。", "A burst of gold rays when today's speed sets a new peak."),
            Toggle(S.SpeedCelebratePeaks, Loc.T("庆祝新纪录", "Celebrate new peaks"), value => Change(s => s.SpeedCelebratePeaks = value)))));
        Target.Children.Add(AgentSpeedCard(AgentSpeedRow("M 1,8 H 4 L 6,4 L 9,12 L 11,8 H 15",
            Loc.T("回复脉冲", "Response pulses"), Loc.T("每完成一次回复，圆环泛起一圈波纹。", "A ring ripples out each time a response completes."),
            Toggle(S.SpeedPulses, Loc.T("回复脉冲", "Response pulses"), value => Change(s => s.SpeedPulses = value)))));
        Target.Children.Add(AgentSpeedCard(AgentSpeedRow("M 5,2 L 13,8 L 5,14 Z", Loc.T("演示", "Demo"),
            Loc.T("20 秒演示，依次经过每个档位。需要先在折叠栏上显示圆环。", "A 20-second sweep through every tier. Show the orbs on the collapsed bar first."), preview)));
    }

    private void AgentSpeedSourcesSettings()
    {
        _app.EnsureSpeedWatcher();
        var intro = TextLine(Loc.T("每个来源可以读取多个文件夹，例如同一工具的两个版本把会话分开存放时。所有位置一起读取，每条记录只算一次。", "Each source can read several folders, for example when two builds of the same tool keep their sessions apart. All locations are read together, and each record counts once."), 12.5, TextSecondary);
        intro.TextWrapping = TextWrapping.Wrap; intro.Margin = new Thickness(0, 0, 0, 16);
        Target.Children.Add(intro);

        // One card per transcript family, as in agent-speed: a row per source with its switch, the quota switches, the folders, and
        // Add Folder and Reset; a line of help under the card.
        SourceCard(PortFamily.Codex, [(SpeedSources.Codex, "Codex")], [(SpeedSources.Codex, Loc.T("显示 Codex 配额", "Show Codex quota"), Loc.T("从 Codex 的会话日志读取，每次响应后更新。", "Read from Codex's session logs and updated with every response."))], "");
        SourceCard(PortFamily.Claude, [(SpeedSources.ClaudeCode, "Claude Code"), (SpeedSources.ClaudeDesktop, Loc.T("Claude 桌面版", "Claude Desktop"))],
            [(SpeedSources.ClaudeDesktop, Loc.T("显示 Claude 桌面版配额", "Show Claude Desktop quota"), Loc.T("读取 Claude 桌面版在本机缓存里保存的用量响应：只读，不联网，不读取登录数据。桌面版运行时约每 15 分钟更新一次。与 Claude Code 显示同一套 5 小时 / 7 天计划用量。这不是公开接口，桌面版更新后可能失效。", "Reads the usage response Claude Desktop keeps in its own cache on this computer: read-only, no network, no sign-in data. It updates about every 15 minutes while Desktop runs. With Claude Code it shows the same 5-hour / 7-day plan usage. This is not a public interface, so a Desktop update may stop it.")),
             (SpeedSources.ClaudeCode, Loc.T("显示 Claude Code 配额", "Show Claude Code quota"), Loc.T("读取 Claude Code 自己保存在 ~/.claude.json 里的用量缓存，并与桌面版的计划用量合并：只读，不联网。与 Claude 桌面版显示同一套 5 小时 / 7 天计划。", "Reads the usage cache Claude Code keeps in ~/.claude.json and merges it with Desktop's plan usage: read-only, no network. With Claude Desktop it shows the same 5-hour / 7-day plan."))],
            Loc.T("Claude Code 和 Claude 桌面版共用这个文件夹，并会自动区分。配额是同一 Anthropic 计划，两边数字一致。", "Claude Code and Claude Desktop share this folder and are told apart automatically. Quota is the same Anthropic plan, so both sides show the same figures."), StatusLineRow);
        SourceCard(PortFamily.OpenCode, [(SpeedSources.OpenCode, "OpenCode")], [], Loc.T("OpenCode 命令行和桌面版共用这个数据库；只会读取。", "The OpenCode CLI and desktop app share this database; it is only ever read."));
        SourceCard(PortFamily.Gemini, [(SpeedSources.Gemini, "Gemini CLI")], [], Loc.T("Gemini CLI 的对话文件夹。", "The Gemini CLI conversation folder."));
        SourceCard(PortFamily.Antigravity, [(SpeedSources.Antigravity, "Antigravity")], [(SpeedSources.Antigravity, Loc.T("显示 Antigravity 配额", "Show Antigravity quota"), Loc.T("使用「AI 用量」页已经读取到的 Antigravity 用量。", "Uses the usage the AI usage page already reads for Antigravity."))],
            Loc.T("包含对话的 Antigravity 文件夹，例如 ~/.gemini/antigravity-cli。命令行、桌面版和 IDE 的文件夹会自动读取；对话只读，不会被修改。", "The Antigravity folder that contains conversations, e.g. ~/.gemini/antigravity-cli. The CLI, desktop app and IDE folders are read automatically; conversations are only read, never changed."));
        SourceCard(PortFamily.Kimi, [(SpeedSources.Kimi, "Kimi Code CLI")], [(SpeedSources.Kimi, Loc.T("显示 Kimi 配额", "Show Kimi quota"), Loc.T("使用「AI 用量」页已经读取到的 Kimi 用量。", "Uses the usage the AI usage page already reads for Kimi."))],
            Loc.T("读取 Kimi Code CLI 的会话文件夹，包括主智能体和子智能体。", "Reads Kimi Code CLI's sessions folder, including main agents and subagents."));
        SourceCard(PortFamily.GrokBuild, [(SpeedSources.GrokBuild, "Grok Build")], [(SpeedSources.GrokBuild, Loc.T("显示 Grok Build 配额", "Show Grok Build quota"), Loc.T("使用「AI 用量」页已经读取到的 Grok 用量。", "Uses the usage the AI usage page already reads for Grok."))],
            Loc.T("读取 Grok Build 的会话文件夹及其会话更新记录。", "Reads Grok Build's sessions folder and its session update records."));
        Target.Children.Add(HistoryCard());
    }

    // The frame of the page's other cards, holding rows with a line between them.
    private Border RowsCard(IEnumerable<FrameworkElement> rows)
    {
        var stack = new StackPanel();
        var first = true;
        foreach (var row in rows)
        {
            if (!first) stack.Children.Add(new Border { Height = 1, Background = UI.Brush(_palette.RowDivider) });
            first = false;
            stack.Children.Add(row);
        }
        return new Border { Background = UI.Brush(_palette.Card), CornerRadius = new CornerRadius(12), BorderBrush = UI.Brush(_palette.Border), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 8), Child = stack };
    }

    private static FrameworkElement Padded(FrameworkElement content) { var box = new Border { Padding = new Thickness(20, 12, 20, 12), Child = content }; return box; }

    private void SourceCard(PortFamily family, (string Id, string Name)[] sources, (string Id, string Title, string Help)[] quotas, string hint, Func<FrameworkElement>? extra = null)
    {
        var rows = new List<FrameworkElement>();
        foreach (var (id, name) in sources) rows.Add(Padded(SourceRow(id, name)));
        foreach (var (id, title, help) in quotas) rows.Add(Padded(QuotaRow(id, title, help)));
        if (extra is not null) rows.Add(Padded(extra()));
        rows.AddRange(FolderRows(family).Select(Padded));
        Target.Children.Add(RowsCard(rows));
        if (hint.Length > 0)
        {
            var note = TextLine(hint, 12, TextTertiary); note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(0, 0, 0, 16);
            Target.Children.Add(note);
        }
        else Target.Children.Add(new Border { Height = 8 });
    }

    // The source's dot in its colour, its name, how many sessions were found (or that it is off), and its switch.
    private FrameworkElement SourceRow(string id, string name)
    {
        var on = !S.SpeedDisabled.Contains(id);
        var found = _app.SpeedFound(id);
        var status = !on ? Loc.T("已关闭", "Off") : found == 0 ? Loc.T("没有检测到会话", "Not detected") : Loc.T($"找到 {found} 个会话", found == 1 ? "1 session found" : $"{found} sessions found");
        var colour = SpeedSources.Catalog.FirstOrDefault(c => c.Id == id).Colour ?? TextSecondary;
        var toggle = Toggle(on, name, value => { Change(s => { s.SpeedDisabled.Remove(id); if (!value) s.SpeedDisabled.Add(id); }); ShowPage(AgentSpeedSourcesPage); });
        var dot = new System.Windows.Shapes.Ellipse { Width = 10, Height = 10, Fill = UI.Brush(colour),
            Margin = new Thickness(7, 0, 19, 0), VerticalAlignment = VerticalAlignment.Center };
        var line = TextLine(status, 12, TextTertiary); line.Margin = new Thickness(0, 3, 0, 0);
        var row = new DockPanel();
        DockPanel.SetDock(toggle, Dock.Right); row.Children.Add(toggle);
        DockPanel.SetDock(dot, Dock.Left); row.Children.Add(dot);
        row.Children.Add(new StackPanel { Children = { TextLine(name, 13, TextPrimary, FontWeights.SemiBold), line } });
        return row;
    }

    private FrameworkElement QuotaRow(string id, string title, string help)
    {
        var shown = !S.SpeedQuotaHidden.Contains(id);
        var toggle = Toggle(shown, title, value => { Change(s => { s.SpeedQuotaHidden.Remove(id); if (!value) s.SpeedQuotaHidden.Add(id); }); ShowPage(AgentSpeedSourcesPage); });
        var icon = QuotaIcon();
        var name = TextLine(title, 13, TextPrimary, FontWeights.SemiBold);
        var note = TextLine(help, 12, TextTertiary); note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(0, 3, 0, 0);
        var text = new StackPanel { Children = { name, note } };
        var row = new DockPanel();
        DockPanel.SetDock(toggle, Dock.Right); toggle.Margin = new Thickness(16, 0, 0, 0); row.Children.Add(toggle);
        DockPanel.SetDock(icon, Dock.Left); row.Children.Add(icon);
        row.Children.Add(text);
        return row;
    }

    private Image QuotaIcon()
    {
        var icon = AgentSpeedSettingsIcon("M 2,4.5 H 14 M 2,8 H 14 M 2,11.5 H 9");
        icon.Margin = new Thickness(0, 0, 12, 0);
        return icon;
    }

    // Claude Code hands its quota only to a status line command: with the user's say-so its settings.json points at DeckIsland's helper.
    private FrameworkElement StatusLineRow()
    {
        var available = Native.StatuslineHelperSetup.Available;
        var on = S.SpeedClaudeStatusLine;
        var title = Loc.T("通过状态栏显示 Claude Code 配额", "Show Claude Code quota through its status line");
        var toggle = Toggle(on, title, value => SetStatusLine(value));
        toggle.IsEnabled = available || on;
        var icon = QuotaIcon();
        var help = Loc.T("Claude Code 只会把配额交给状态栏命令。开启后，DeckIsland 会让 Claude Code 的状态栏先运行一个小助手把配额保存在本机，再照常运行你自己的状态栏；关闭会恢复原样。只有在终端里运行的 Claude Code 才有状态栏，桌面版的 Code 标签没有。",
            "Claude Code hands its quota only to a status line command. When this is on, DeckIsland points Claude Code's status line at a small helper that saves the quota on this computer and still shows your own status line; turning it off restores it. Only Claude Code in a terminal runs a status line, not Desktop's Code tab.");
        if (!available) help += Environment.NewLine + Loc.T("这个版本没有带状态栏助手，所以无法开启。", "This build does not include the status line helper, so it cannot be turned on.");
        else if (on) help += Environment.NewLine + (_app.SpeedBridge.Status() switch
        {
            AgentSpeed.Core.Quota.ClaudeCliBridgeStatus.Ok => Loc.T("正常：已收到 Claude Code 的配额。", "Working: the quota of Claude Code is arriving."),
            AgentSpeed.Core.Quota.ClaudeCliBridgeStatus.Waiting => Loc.T("等待：在终端里运行一次 Claude Code 后就会出现。", "Waiting: it appears after Claude Code runs in a terminal."),
            AgentSpeed.Core.Quota.ClaudeCliBridgeStatus.Replaced => Loc.T("状态栏被别的程序改过了，需要重新开启。", "The status line was changed by something else; turn it on again."),
            AgentSpeed.Core.Quota.ClaudeCliBridgeStatus.Unreadable => Loc.T("无法读取 Claude Code 的设置文件。", "Claude Code's settings file could not be read."),
            _ => Loc.T("没有成功。", "It did not work.")
        });
        var name = TextLine(title, 13, TextPrimary, FontWeights.SemiBold);
        var note = TextLine(help, 12, TextTertiary); note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(0, 3, 0, 0);
        var row = new DockPanel();
        DockPanel.SetDock(toggle, Dock.Right); toggle.Margin = new Thickness(16, 0, 0, 0); row.Children.Add(toggle);
        DockPanel.SetDock(icon, Dock.Left); row.Children.Add(icon);
        row.Children.Add(new StackPanel { Children = { name, note } });
        return row;
    }

    private void SetStatusLine(bool on)
    {
        if (on)
        {
            if (!Confirm(Loc.T("连接 Claude Code 的状态栏？", "Connect to Claude Code's status line?"),
                    Loc.T("DeckIsland 会在 ~/.claude/settings.json 里设置 statusLine，让它运行 DeckIsland 的助手。助手只把 5 小时和 7 天的配额保存在本机，然后照旧运行你自己的状态栏；如果没有，就显示类似“5h 6% · 7d 86%”的一行。这个文件会先备份，关闭时恢复。",
                        "DeckIsland will set statusLine in ~/.claude/settings.json to run DeckIsland's helper. The helper only saves the 5h / 7d quota on this computer, then runs your own status line as before; without one it shows a line like “5h 6% · 7d 86%”. The file is backed up first and restored when you turn this off."),
                    Loc.T("连接", "Connect"), danger: false))
            { ShowPage(AgentSpeedSourcesPage); return; }
            var status = _app.SpeedBridge.TurnOn();
            if (status is AgentSpeed.Core.Quota.ClaudeCliBridgeStatus.Failed or AgentSpeed.Core.Quota.ClaudeCliBridgeStatus.Unreadable) { ShowPage(AgentSpeedSourcesPage); return; }
        }
        else _app.SpeedBridge.TurnOff();
        Change(s => s.SpeedClaudeStatusLine = on);
        ShowPage(AgentSpeedSourcesPage);
    }

    private CheckBox Toggle(bool value, string name, Action<bool> changed)
    {
        var toggle = new CheckBox { Style = (Style)FindResource("SettingsToggle"), IsChecked = value, Padding = new Thickness(0), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0), ToolTip = name };
        System.Windows.Automation.AutomationProperties.SetName(toggle, name);
        toggle.Checked += (_, _) => changed(true);
        toggle.Unchecked += (_, _) => changed(false);
        return toggle;
    }

    // One row per folder (a folder in yellow, paler with a warning when it is missing, the default marked), then Add Folder and Reset.
    private List<FrameworkElement> FolderRows(PortFamily family)
    {
        var format = SpeedFeed.Key(family);
        var defaults = PortMonitor.DefaultRoots(family);
        var folders = S.SpeedFolders.TryGetValue(format, out var chosen) ? chosen : [.. defaults];
        void Save(List<string> list) { Change(s => s.SpeedFolders[format] = list); ShowPage(AgentSpeedSourcesPage); }
        var rows = new List<FrameworkElement>();
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (var folder in folders)
        {
            var exists = Directory.Exists(folder);
            var shown = (folder.StartsWith(home, StringComparison.OrdinalIgnoreCase) ? "~" + folder[home.Length..] : folder).Replace('/', '\\');
            var icon = AgentSpeedSettingsIcon("M 1.5,4 H 6 L 7.5,5.5 H 14.5 V 13 H 1.5 Z",
                exists ? "#F6C453" : "#9A8040", filled: true);
            icon.Margin = new Thickness(0, 0, 12, 0);
            var path = new StackPanel { Orientation = Orientation.Horizontal, Children = { TextLine(shown, 13, exists ? TextPrimary : TextSecondary, FontWeights.Normal) } };
            if (defaults.Contains(folder, StringComparer.OrdinalIgnoreCase))
                path.Children.Add(new Border { Background = UI.Brush(_palette.Inset), CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 1, 8, 2), Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Child = TextLine(Loc.T("默认", "Default"), 11, TextSecondary) });
            var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { path } };
            if (!exists) { var warning = TextLine("⚠  " + Loc.T("找不到文件夹", "Folder not found"), 12, "#E5B93C"); warning.Margin = new Thickness(0, 3, 0, 0); column.Children.Add(warning); }
            var open = GlyphButton("M 1.5,4 H 6 L 7.5,5.5 H 14.5 V 13 H 1.5 Z", 16, 16, Loc.T("在资源管理器中打开", "Show in Explorer"), () => { if (Directory.Exists(folder)) Process.Start("explorer.exe", folder); });
            var remove = GlyphButton("M 8,1.5 A 6.5,6.5 0 1 0 8.01,1.5 M 4.5,8 H 11.5", 16, 16, Loc.T("移除", "Remove"), () => Save([.. folders.Where(f => f != folder)]));
            open.Margin = new Thickness(0, 0, 16, 0);
            open.IsEnabled = exists; remove.IsEnabled = folders.Count > 1;
            var row = new DockPanel();
            DockPanel.SetDock(remove, Dock.Right); DockPanel.SetDock(open, Dock.Right);
            row.Children.Add(remove); row.Children.Add(open);
            DockPanel.SetDock(icon, Dock.Left); row.Children.Add(icon); row.Children.Add(column);
            rows.Add(row);
        }
        var add = AgentSpeedButton(Loc.T("添加文件夹…", "Add Folder…"), () =>
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = Loc.T("选择要读取的文件夹", "Choose a folder to read") };
            if (dialog.ShowDialog(this) == true && !folders.Contains(dialog.FolderName, StringComparer.OrdinalIgnoreCase)) Save([.. folders, dialog.FolderName]);
        });
        var reset = AgentSpeedButton(Loc.T("重置", "Reset"), () => { Change(s => s.SpeedFolders.Remove(format)); ShowPage(AgentSpeedSourcesPage); });
        reset.IsEnabled = S.SpeedFolders.ContainsKey(format); reset.Margin = new Thickness(8, 0, 0, 0);
        rows.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { add, reset } });
        return rows;
    }

    // The history's own card: what is kept, the window that shows it, and Clear History.
    private FrameworkElement HistoryCard()
    {
        var title = TextLine(Loc.T("使用历史", "Usage History"), 13, TextPrimary, FontWeights.SemiBold);
        var note = TextLine(Loc.T("只保存每天的合计和各模型每天的性能数据——绝不保存请求或对话内容。", "Only daily totals and each model's daily performance figures are kept — never requests or conversation content."), 12, TextTertiary);
        note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(0, 3, 0, 10);
        var open = AgentSpeedButton(Loc.T("使用历史…", "Usage History…"), () => UsageHistoryWindow.Open(_app, null));
        var clear = AgentSpeedButton(Loc.T("清除历史…", "Clear History…"), () =>
        {
            if (Confirm(Loc.T("清除历史", "Clear History"), Loc.T("清除全部历史？它会根据仍然存在的日志重新计算；日志已被删除的日期无法恢复。网络流量历史也会一并清除，且无法从日志重建。", "Clear all history? It will be recomputed from the logs that still exist; days whose logs were deleted cannot be recovered. Network traffic history is cleared too and can't be rebuilt from logs."), Loc.T("清除", "Clear")))
                _app.ClearSpeedHistory();
        });
        clear.Margin = new Thickness(8, 0, 0, 0);
        var icon = AgentSpeedSettingsIcon("M 8,1.5 A 6.5,6.5 0 1 1 1.5,8 M 1.5,3 V 8 H 6.5 M 8,4.5 V 8 L 10.5,9.5");
        icon.Margin = new Thickness(0, 0, 12, 0);
        var row = new DockPanel();
        DockPanel.SetDock(icon, Dock.Left); row.Children.Add(icon);
        row.Children.Add(new StackPanel { Children = { title, note, new StackPanel { Orientation = Orientation.Horizontal, Children = { open, clear } } } });
        var card = RowsCard([Padded(row)]);
        card.Margin = new Thickness(0, 8, 0, 20);
        return card;
    }
}
