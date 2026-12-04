using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DeckIsland.Core;
using DeckIsland.Core.AgentSpeed;

namespace DeckIsland;

// "智能体速度" (AgentSpeedSettingsPage), in the AI usage group: the live token speed shown as orbs on the collapsed row. Each orb
// counts its own sources (none chosen = all of them) and has its own style and unit.
public sealed partial class SettingsWindow
{
    internal const int AgentSpeedSettingsPage = 39;

    private static readonly (string Id, string Zh, string En)[] SpeedSourceChoices =
        [(SpeedSources.ClaudeCode, "Claude Code", "Claude Code"), (SpeedSources.ClaudeDesktop, "Claude 桌面版", "Claude Desktop"), (SpeedSources.Codex, "Codex", "Codex")];
    private static readonly int[] SpeedRedlines = [100, 200, 400, 500, 1000, 2000];
    private int _speedOrbIndex;

    private static string SpeedSourceName(string id) => SpeedSourceChoices.FirstOrDefault(c => c.Id == id) is { Id: not null } c ? Loc.T(c.Zh, c.En) : id;

    private string SpeedMoneyUnit() => S.ConverterBaseCurrency + "/s";

    private static string SpeedOrbName(SpeedOrbDef orb) => orb.Sources.Count == 0 ? Loc.T("所有来源", "All sources") : string.Join(" + ", orb.Sources.Select(SpeedSourceName));

    private static string SpeedStyleName(SpeedStyle style) => style switch
    {
        SpeedStyle.Needle => Loc.T("指针转速表", "Needle tachometer"), SpeedStyle.Liquid => Loc.T("液态能量", "Liquid energy"),
        SpeedStyle.Reactor => Loc.T("反应堆", "Reactor"), SpeedStyle.Minimal => Loc.T("极简圆环", "Minimal ring"), _ => Loc.T("LED 仪表", "LED gauge")
    };

    private void AgentSpeedSettings()
    {
        SectionTitle(Loc.T("智能体速度", "Agent speed"), description: Loc.T("读取智能体写在本机的记录，实时显示 token 速度。不联网、不改动记录。", "Reads the transcripts your agents already write on this PC and shows the live token speed. Nothing goes online and nothing is changed."));
        var orbs = S.SpeedOrbs;
        _speedOrbIndex = Math.Clamp(_speedOrbIndex, 0, orbs.Count - 1);
        var orb = orbs[_speedOrbIndex];
        Target.Children.Add(OptionsCard(Loc.T("圆环", "Orbs") + "   " + orbs.Count + " / " + DeckSettings.SpeedOrbMax,
            Loc.T("每个圆环统计自己的来源，并有自己的样式和单位。", "Each orb counts its own sources and has its own style and unit."),
            SwitchRow(Loc.T("刘海样式中显示", "Show on the notch style"), "", S.NotchAgentSpeed, value => Change(s => s.NotchAgentSpeed = value)),
            SwitchRow(Loc.T("胶囊样式中显示", "Show on the capsule style"), "", S.CapsuleAgentSpeed, value => Change(s => s.CapsuleAgentSpeed = value)),
            Rule(),
            OrbList(orbs),
            SwitchRow(Loc.T("不时显示来源名称", "Show the source name now and then"), Loc.T("每 20 秒，数字换成来源名称 3 秒，便于区分多个圆环。圆环隐藏时看不到。", "Every 20 seconds the figure gives way to the orb's source name for 3 seconds, to tell orbs apart. It can't be seen while the orbs are hidden."), S.SpeedNames, value => Change(s => s.SpeedNames = value)),
            Rule(),
            ChoiceRow(Loc.T("空闲时", "When idle"), Loc.T("60 秒没有动静后：保持不变，淡出，或隐藏；智能体一开始工作就恢复。", "After 60 seconds without activity: stay as it is, fade, or hide. It returns as soon as an agent works."),
                ProfileCombo(Loc.T("空闲时", "When idle"), [Loc.T("保持不变", "Stay visible"), Loc.T("淡出", "Fade"), Loc.T("隐藏", "Hide")], (int)S.SpeedIdle, index => Change(s => s.SpeedIdle = (SpeedIdle)index), width: 150)),
            ChoiceRow(Loc.T("满格速度", "Full-scale speed"), Loc.T("圆环亮满时的 token/秒。", "The tokens per second at which an orb is full."),
                ProfileCombo(Loc.T("满格速度", "Full-scale speed"), [.. SpeedRedlines.Select(v => v + " tok/s")], Math.Max(0, Array.IndexOf(SpeedRedlines, S.SpeedRedline)), index => Change(s => s.SpeedRedline = SpeedRedlines[index]), width: 150))));
        Target.Children.Add(OptionsCard(SpeedOrbName(orb), Loc.T("所选圆环的来源、样式和单位。", "The sources, style and unit of the chosen orb."),
            SourceChecks(orb),
            StyleCards(orb),
            ChoiceRow(Loc.T("单位", "Unit"), Loc.T("token/秒，或按基准货币计的费用/秒（API 等价价格，换算沿用“换算”页的基准货币）。", "Tokens per second, or cost per second in the Converter's base currency at API-equivalent prices."),
                DockChoices("SpeedUnit" + orb.Id, [("tok/s", SpeedUnit.Tokens), (SpeedMoneyUnit(), SpeedUnit.Cost)], orb.Unit, unit => { if (orb.Unit != unit) { ChangeOrb(o => o.Unit = unit); ShowPage(AgentSpeedSettingsPage); } }))));
        Target.Children.Add(OptionsCard(Loc.T("效果", "Effects"), "",
            ChoiceRow(Loc.T("强度", "Intensity"), Loc.T("光晕和动画的强度。系统关闭动画时不显示效果。", "How strong the glow and motion are. With animations off, no effects show."),
                ProfileCombo(Loc.T("强度", "Intensity"), [Loc.T("关闭", "Off"), Loc.T("柔和", "Soft"), Loc.T("标准", "Standard"), Loc.T("最大", "Max")], (int)S.SpeedIntensity, index => Change(s => s.SpeedIntensity = (SpeedIntensity)index), width: 150)),
            SwitchRow(Loc.T("庆祝新纪录", "Celebrate new peaks"), Loc.T("今天的速度创新高时，圆环迸出金色光芒。", "A burst of gold rays when today's speed sets a new peak."), S.SpeedCelebratePeaks, value => Change(s => s.SpeedCelebratePeaks = value)),
            SwitchRow(Loc.T("回复脉冲", "Response pulses"), Loc.T("每完成一次回复，圆环泛起一圈波纹。", "A ring ripples out each time a response completes."), S.SpeedPulses, value => Change(s => s.SpeedPulses = value)),
            ChoiceRow(Loc.T("预览效果", "Preview effects"), Loc.T("20 秒演示，依次经过每个档位。需要先在折叠栏上显示圆环。", "A 20-second demo that sweeps through every tier. Show the orbs on the collapsed bar first."),
                ActionButton(Loc.T("预览效果", "Preview effects"), () => _app.PreviewSpeed()))));
    }

    // Changes the chosen orb, found again by its id.
    private void ChangeOrb(Action<SpeedOrbDef> change)
    {
        var id = S.SpeedOrbs[Math.Clamp(_speedOrbIndex, 0, S.SpeedOrbs.Count - 1)].Id;
        Change(s => { if (s.SpeedOrbs.FirstOrDefault(o => o.Id == id) is { } orb) change(orb); });
    }

    // The orbs as rows to choose from, with add, remove, duplicate, and the one-orb-per-source shortcuts.
    private FrameworkElement OrbList(List<SpeedOrbDef> orbs)
    {
        var rows = new StackPanel();
        for (var i = 0; i < orbs.Count; i++)
        {
            var index = i;
            var o = orbs[i];
            // As agent-speed's list: the orb in its style, its name with the style under it, and its unit at the right.
            var preview = new SpeedOrb { Side = 40, OrbStyle = o.Style, Intensity = SpeedIntensity.Off, Animate = false, Number = "0", VerticalAlignment = VerticalAlignment.Center };
            preview.Set(0, 2000, SpeedTier.Idle);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), Children = { TextLine(SpeedOrbName(o), 14, TextPrimary, FontWeights.SemiBold), TextLine(SpeedStyleName(o.Style), 12, TextTertiary) } };
            var unit = TextLine("0 " + (o.Unit == SpeedUnit.Cost ? SpeedMoneyUnit() : "tok/s"), 13, TextSecondary);
            unit.VerticalAlignment = VerticalAlignment.Center; unit.Margin = new Thickness(12, 0, 6, 0);
            var line = new DockPanel { LastChildFill = true, Children = { preview, unit, text } };
            DockPanel.SetDock(preview, Dock.Left); DockPanel.SetDock(unit, Dock.Right);
            var row = new RadioButton { Style = (Style)FindResource("SettingsChoice"), Margin = new Thickness(0, 0, 0, 4), GroupName = "SpeedOrb", IsChecked = index == _speedOrbIndex, Content = line, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(row, SpeedOrbName(o));
            row.Checked += (_, _) => { if (_speedOrbIndex != index) { _speedOrbIndex = index; ShowPage(AgentSpeedSettingsPage); } };
            rows.Children.Add(row);
        }
        Button Link(string label, Action act, bool enabled)
        {
            var b = ActionButton(label, act); b.Style = (Style)FindResource("SettingsLink"); b.IsEnabled = enabled; b.VerticalAlignment = VerticalAlignment.Center; b.Margin = new Thickness(12, 0, 0, 0);
            return b;
        }
        var chosen = orbs[_speedOrbIndex];
        var splitCount = chosen.Sources.Count == 0 ? SpeedSourceChoices.Length : chosen.Sources.Count;
        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var add = GlyphButton("M 3,8 H 13 M 8,3 V 13", 16, 16, Loc.T("添加圆环", "Add orb"), () => { Change(s => s.SpeedOrbs.Add(new SpeedOrbDef())); _speedOrbIndex = S.SpeedOrbs.Count - 1; ShowPage(AgentSpeedSettingsPage); });
        var remove = GlyphButton("M 3,8 H 13", 16, 16, Loc.T("删除", "Remove"), () => { var id = chosen.Id; Change(s => s.SpeedOrbs.RemoveAll(o => o.Id == id)); _speedOrbIndex = 0; ShowPage(AgentSpeedSettingsPage); });
        add.IsEnabled = orbs.Count < DeckSettings.SpeedOrbMax; remove.IsEnabled = orbs.Count > 1;
        var duplicate = Link(Loc.T("复制", "Duplicate"), () => { var copy = chosen.Copy(); copy.Id = Guid.NewGuid().ToString("N")[..8]; Change(s => s.SpeedOrbs.Add(copy)); _speedOrbIndex = S.SpeedOrbs.Count - 1; ShowPage(AgentSpeedSettingsPage); }, orbs.Count < DeckSettings.SpeedOrbMax);
        duplicate.Margin = new Thickness(8, 0, 0, 0);
        left.Children.Add(add); left.Children.Add(remove); left.Children.Add(duplicate);
        var split = Link(Loc.T("按来源拆分", "Split by source"), () =>
        {
            // Only the chosen orb: it becomes one orb per source it counts (every source, for "all"); the others stay.
            var sources = chosen.Sources.Count > 0 ? chosen.Sources.ToList() : SpeedSourceChoices.Select(c => c.Id).ToList();
            var at = _speedOrbIndex;
            Change(s =>
            {
                s.SpeedOrbs.RemoveAt(at);
                s.SpeedOrbs.InsertRange(at, sources.Select(src => new SpeedOrbDef { Sources = [src], Style = chosen.Style, Unit = chosen.Unit }));
            });
            ShowPage(AgentSpeedSettingsPage);
        }, (chosen.Sources.Count == 0 || chosen.Sources.Count >= 2) && orbs.Count - 1 + splitCount <= DeckSettings.SpeedOrbMax);
        var merge = Link(Loc.T("合并为一个", "Merge into one"), () =>
        {
            Change(s => s.SpeedOrbs = [new SpeedOrbDef { Style = chosen.Style, Unit = chosen.Unit }]);
            _speedOrbIndex = 0; ShowPage(AgentSpeedSettingsPage);
        }, orbs.Count > 1);
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { split, merge } };
        var toolbar = new Grid { Margin = new Thickness(0, 6, 0, 0), Children = { left, right } };
        return new StackPanel { Margin = new Thickness(0, 0, 0, 10), Children = { rows, new Border { Height = 1, Background = UI.Brush(Divider), Margin = new Thickness(0, 6, 0, 0) }, toolbar } };
    }

    // Which sources the chosen orb counts: none ticked is all of them, also the ones added later.
    private FrameworkElement SourceChecks(SpeedOrbDef orb)
    {
        var panel = new StackPanel { Margin = new Thickness(0, 0, 0, 12) };
        panel.Children.Add(SettingLabel(Loc.T("来源", "Sources")));
        CheckBox Box(string label, bool on, Action<bool> set)
        {
            var box = new CheckBox { Content = label, IsChecked = on, Margin = new Thickness(0, 8, 0, 0), Foreground = UI.Brush(TextPrimary) };
            box.Checked += (_, _) => set(true); box.Unchecked += (_, _) => set(false);
            return box;
        }
        panel.Children.Add(Box(Loc.T("所有来源（包括之后添加或检测到的）", "All sources (including those added or detected later)"), orb.Sources.Count == 0, on =>
        {
            if (on && orb.Sources.Count > 0) { ChangeOrb(o => o.Sources = []); ShowPage(AgentSpeedSettingsPage); }
            else if (!on && orb.Sources.Count == 0) ShowPage(AgentSpeedSettingsPage);
        }));
        foreach (var (id, zh, en) in SpeedSourceChoices)
            panel.Children.Add(Box(Loc.T(zh, en), orb.Sources.Contains(id), on =>
            {
                if (on == orb.Sources.Contains(id)) return;
                ChangeOrb(o => { if (on) o.Sources.Add(id); else o.Sources.Remove(id); });
                ShowPage(AgentSpeedSettingsPage);
            }));
        return panel;
    }

    // One card per style, each a small live orb, with the chosen style described under them.
    private FrameworkElement StyleCards(SpeedOrbDef def)
    {
        (SpeedStyle Style, string Note)[] styles =
        [
            (SpeedStyle.Led, Loc.T("36 颗 LED 随速度逐个点亮。", "36 LEDs light up as the speed climbs.")),
            (SpeedStyle.Needle, Loc.T("刻度盘上的指针。", "A needle sweeping a dial.")),
            (SpeedStyle.Liquid, Loc.T("液面随速度升高并晃动。", "A liquid that rises and sloshes with the speed.")),
            (SpeedStyle.Reactor, Loc.T("旋转的环围着发亮的核心。", "Turning rings around a glowing core.")),
            (SpeedStyle.Minimal, Loc.T("一圈简洁的进度环。", "A plain progress ring."))
        ];
        var note = TextLine(styles.First(x => x.Style == def.Style).Note, 12, TextTertiary);
        note.Margin = new Thickness(0, 8, 0, 0);
        var grid = new UniformGrid { Columns = styles.Length, Margin = new Thickness(-6, 6, -6, 0) };
        foreach (var (style, text) in styles)
        {
            var name = SpeedStyleName(style);
            var orb = new SpeedOrb { Side = 56, OrbStyle = style, Intensity = S.SpeedIntensity, Animate = false, Number = "436", Unit = "tok/s", HorizontalAlignment = HorizontalAlignment.Center };
            orb.Set(436, 2000, SpeedTier.Boost);
            var card = new RadioButton
            {
                Style = (Style)FindResource("SettingsChoice"), Margin = new Thickness(6, 3, 6, 0), GroupName = "SpeedStyle", IsChecked = style == def.Style,
                Content = new StackPanel { Children = { orb, new TextBlock { Text = name, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0), FontSize = 12, Foreground = UI.Brush(TextPrimary), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center } } }
            };
            AutomationProperties.SetName(card, name);
            card.Checked += (_, _) => { note.Text = text; if (def.Style != style) { ChangeOrb(o => o.Style = style); ShowPage(AgentSpeedSettingsPage); } };
            grid.Children.Add(card);
        }
        return new StackPanel { Margin = new Thickness(0, 0, 0, 16), Children = { SettingLabel(Loc.T("样式", "Style")), grid, note } };
    }
}
