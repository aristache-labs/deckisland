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
        Target.Children.Add(OptionsCard(Loc.T("效果", "Effects"), "",
            ChoiceRow(Loc.T("强度", "Intensity"), Loc.T("光晕和动画的强度。系统关闭动画时不显示效果。", "How strong the glow and motion are. With animations off, no effects show."),
                ProfileCombo(Loc.T("强度", "Intensity"), [Loc.T("关闭", "Off"), Loc.T("柔和", "Soft"), Loc.T("标准", "Standard"), Loc.T("最大", "Max")], (int)S.SpeedIntensity, index => Change(s => s.SpeedIntensity = (SpeedIntensity)index), width: 150)),
            SwitchRow(Loc.T("庆祝新纪录", "Celebrate new peaks"), Loc.T("今天的速度创新高时，圆环迸出金色光芒。", "A burst of gold rays when today's speed sets a new peak."), S.SpeedCelebratePeaks, value => Change(s => s.SpeedCelebratePeaks = value)),
            SwitchRow(Loc.T("回复脉冲", "Response pulses"), Loc.T("每完成一次回复，圆环泛起一圈波纹。", "A ring ripples out each time a response completes."), S.SpeedPulses, value => Change(s => s.SpeedPulses = value)),
            ChoiceRow(Loc.T("预览效果", "Preview effects"), Loc.T("20 秒演示，依次经过每个档位。需要先在折叠栏上显示圆环。", "A 20-second demo that sweeps through every tier. Show the orbs on the collapsed bar first."),
                ActionButton(Loc.T("预览效果", "Preview effects"), () => _app.PreviewSpeed()))));
    }

    private void AgentSpeedSourcesSettings()
    {
        var intro = TextLine(Loc.T("每个来源可以读取多个文件夹，例如同一工具的两个版本把会话分开存放时。所有位置一起读取，每条记录只算一次。", "Each source can read several folders, for example when two builds of the same tool keep their sessions apart. All locations are read together, and each record counts once."), 12.5, TextSecondary);
        intro.TextWrapping = TextWrapping.Wrap; intro.Margin = new Thickness(0, 0, 0, 14);
        Target.Children.Add(intro);
        // One card per transcript family: a switch per source it holds, then the folders it is read from.
        (PortFamily Family, string Title, (string Id, string Name)[] Sources)[] cards =
        [
            (PortFamily.Codex, "Codex", [(SpeedSources.Codex, "Codex")]),
            (PortFamily.Claude, "Claude", [(SpeedSources.ClaudeCode, "Claude Code"), (SpeedSources.ClaudeDesktop, Loc.T("Claude 桌面版", "Claude Desktop"))]),
            (PortFamily.OpenCode, "OpenCode", [(SpeedSources.OpenCode, "OpenCode")]),
            (PortFamily.Gemini, "Gemini CLI", [("gemini", "Gemini CLI")]),
            (PortFamily.Antigravity, "Antigravity", [("antigravity", "Antigravity")]),
            (PortFamily.Kimi, "Kimi Code CLI", [("kimi", "Kimi Code CLI")]),
            (PortFamily.GrokBuild, "Grok Build", [("grok-build", "Grok Build")]),
        ];
        foreach (var (family, title, sources) in cards)
            Target.Children.Add(OptionsCard(title, "", [.. sources.Select(x => SourceSwitch(x.Id, x.Name, family)), .. FolderRows(family)]));
    }

    private FrameworkElement SourceSwitch(string id, string name, PortFamily family)
    {
        var on = !S.SpeedDisabled.Contains(id);
        var found = _app.SpeedFound(family);
        var note = !on ? Loc.T("已关闭", "Off") : found == 0 ? Loc.T("没有找到会话", "No sessions found") : Loc.T($"找到 {found} 个会话", found == 1 ? "1 session found" : $"{found} sessions found");
        return SwitchRow(name, note, on, value =>
        {
            Change(s => { s.SpeedDisabled.Remove(id); if (!value) s.SpeedDisabled.Add(id); });
            ShowPage(AgentSpeedSourcesPage);
        });
    }

    // One row per folder, then Add Folder and Reset.
    private FrameworkElement[] FolderRows(PortFamily family)
    {
        var format = SpeedFeed.Key(family);
        var defaults = PortMonitor.DefaultRoots(family);
        var folders = S.SpeedFolders.TryGetValue(format, out var chosen) ? chosen : [.. defaults];
        void Save(List<string> list) { Change(s => s.SpeedFolders[format] = list); ShowPage(AgentSpeedSourcesPage); }
        var rows = new List<FrameworkElement>();
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        foreach (var folder in folders)
        {
            var shown = folder.StartsWith(home, StringComparison.OrdinalIgnoreCase) ? "~" + folder[home.Length..] : folder;
            var line = new DockPanel { Margin = new Thickness(0, 8, 0, 8) };
            var remove = GlyphButton("M 3,8 H 13", 16, 16, Loc.T("移除", "Remove"), () => Save([.. folders.Where(f => f != folder)]));
            var open = GlyphButton("M 2,4 H 6 L 8,6 H 14 V 13 H 2 Z", 16, 16, Loc.T("在资源管理器中打开", "Show in Explorer"), () => { if (Directory.Exists(folder)) Process.Start("explorer.exe", folder); });
            DockPanel.SetDock(remove, Dock.Right); DockPanel.SetDock(open, Dock.Right);
            line.Children.Add(remove); line.Children.Add(open);
            var text = new StackPanel { Orientation = Orientation.Horizontal, Children = { TextLine(shown, 13, Directory.Exists(folder) ? TextPrimary : TextTertiary) } };
            if (defaults.Contains(folder, StringComparer.OrdinalIgnoreCase)) text.Children.Add(TextLine("  " + Loc.T("默认", "Default"), 11, TextSecondary));
            line.Children.Add(text);
            rows.Add(line);
        }
        var add = ActionButton(Loc.T("添加文件夹…", "Add Folder…"), () =>
        {
            var dialog = new Microsoft.Win32.OpenFolderDialog { Title = Loc.T("选择要读取的文件夹", "Choose a folder to read") };
            if (dialog.ShowDialog(this) == true && !folders.Contains(dialog.FolderName, StringComparer.OrdinalIgnoreCase)) Save([.. folders, dialog.FolderName]);
        });
        var reset = ActionButton(Loc.T("重置", "Reset"), () => { Change(s => s.SpeedFolders.Remove(format)); ShowPage(AgentSpeedSourcesPage); });
        reset.IsEnabled = S.SpeedFolders.ContainsKey(format); reset.Margin = new Thickness(8, 0, 0, 0);
        rows.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 10), Children = { add, reset } });
        return [.. rows];
    }
}
