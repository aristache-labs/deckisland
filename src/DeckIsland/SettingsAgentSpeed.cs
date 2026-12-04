using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using DeckIsland.Core;
using DeckIsland.Core.AgentSpeed;

namespace DeckIsland;

// "智能体速度" (AgentSpeedSettingsPage), in the AI usage group: the live token speed shown as orbs on the collapsed row. Each orb
// counts its own sources (none chosen = all of them) and has its own style and unit. Laid out as agent-speed's Floating Orb page:
// one card each for the orbs, their sources, style and unit.
public sealed partial class SettingsWindow
{
    internal const int AgentSpeedSettingsPage = 39;

    private static readonly (string Id, string Zh, string En)[] SpeedSourceChoices =
        [(SpeedSources.ClaudeCode, "Claude Code", "Claude Code"), (SpeedSources.ClaudeDesktop, "Claude 桌面版", "Claude Desktop"), (SpeedSources.Codex, "Codex", "Codex")];
    private static readonly int[] SpeedRedlines = [100, 200, 400, 500, 1000, 2000];
    private int _speedOrbIndex;

    private static string SpeedSourceName(string id) => SpeedSourceChoices.FirstOrDefault(c => c.Id == id) is { Id: not null } c ? Loc.T(c.Zh, c.En) : id;

    private static string SpeedOrbName(SpeedOrbDef orb) => orb.Sources.Count == 0 ? Loc.T("所有来源", "All sources") : string.Join(" + ", orb.Sources.Select(SpeedSourceName));

    private string SpeedMoneyUnit() => S.ConverterBaseCurrency + "/s";

    private static string SpeedStyleName(SpeedStyle style) => style switch
    {
        SpeedStyle.Needle => Loc.T("指针转速表", "Needle Tachometer"), SpeedStyle.Liquid => Loc.T("液态能量", "Liquid Energy"),
        SpeedStyle.Reactor => Loc.T("反应堆", "Reactor"), SpeedStyle.Minimal => Loc.T("极简圆环", "Minimal Ring"), _ => Loc.T("LED 仪表", "Led Gauge")
    };

    private static string SpeedStyleNote(SpeedStyle style) => style switch
    {
        SpeedStyle.Needle => Loc.T("赛车转速表：指针冲进红区，在满速时顶住挡针。", "A racing tach: the needle sweeps into the red zone and pins at full speed."),
        SpeedStyle.Liquid => Loc.T("发光的液体随速度升起、翻腾，在红线处沸腾。", "Glowing liquid rises and churns with speed, and boils at the redline."),
        SpeedStyle.Reactor => Loc.T("反向旋转的能量环随速度加快，在红线处放出电弧。", "Counter-rotating energy rings spin up and throw arcs at the redline."),
        SpeedStyle.Minimal => Loc.T("只有数字、一圈细环和标题。最安静，小尺寸下也清晰。", "Just the number, a thin ring and the title. The calmest, and clear even when small."),
        _ => Loc.T("36 颗 LED 随速度逐个点亮。默认样式。", "36 LEDs light up as the speed climbs. The default.")
    };

    private void AgentSpeedSettings()
    {
        var orbs = S.SpeedOrbs;
        _speedOrbIndex = Math.Clamp(_speedOrbIndex, 0, orbs.Count - 1);
        var orb = orbs[_speedOrbIndex];
        Target.Children.Add(OptionsCard(Loc.T("折叠栏", "Collapsed bar"), Loc.T("圆环在折叠栏上的显示方式。", "How the orbs show on the collapsed bar."),
            SwitchRow(Loc.T("刘海样式中显示", "Show on the notch style"), "", S.NotchAgentSpeed, value => Change(s => s.NotchAgentSpeed = value)),
            SwitchRow(Loc.T("胶囊样式中显示", "Show on the capsule style"), "", S.CapsuleAgentSpeed, value => Change(s => s.CapsuleAgentSpeed = value)),
            SwitchRow(Loc.T("不时显示来源名称", "Show the source name now and then"), Loc.T("每 20 秒，数字换成来源缩写 3 秒（CC Claude Code，CD Claude 桌面版，CX Codex），便于区分多个圆环。圆环隐藏时看不到。", "Every 20 seconds the figure gives way to the source's letters for 3 seconds (CC Claude Code, CD Claude Desktop, CX Codex), to tell orbs apart. It can't be seen while the orbs are hidden."), S.SpeedNames, value => Change(s => s.SpeedNames = value)),
            ChoiceRow(Loc.T("空闲时", "When idle"), Loc.T("60 秒没有动静后：保持不变，淡出，或隐藏；智能体一开始工作就恢复。", "After 60 seconds without activity: stay as it is, fade, or hide. It returns as soon as an agent works."),
                ProfileCombo(Loc.T("空闲时", "When idle"), [Loc.T("保持不变", "Stay visible"), Loc.T("淡出", "Fade"), Loc.T("隐藏", "Hide")], (int)S.SpeedIdle, index => Change(s => s.SpeedIdle = (SpeedIdle)index), width: 150)),
            ChoiceRow(Loc.T("满格速度", "Full-scale speed"), Loc.T("圆环亮满时的 token/秒。", "The tokens per second at which an orb is full."),
                ProfileCombo(Loc.T("满格速度", "Full-scale speed"), [.. SpeedRedlines.Select(v => v + " tok/s")], Math.Max(0, Array.IndexOf(SpeedRedlines, S.SpeedRedline)), index => Change(s => s.SpeedRedline = SpeedRedlines[index]), width: 150))));
        Target.Children.Add(OptionsCard(Loc.T("圆环", "Orbs") + "   " + orbs.Count + " / " + DeckSettings.SpeedOrbMax, Loc.T("每个圆环统计自己的来源，并有自己的样式和单位。", "Each orb counts its own sources and has its own style and unit."), OrbList(orbs)));
        Target.Children.Add(OptionsCard(Loc.T("来源：", "Sources: ") + SpeedOrbName(orb), "", SourceChecks(orb)));
        Target.Children.Add(OptionsCard(Loc.T("样式", "Style"), "", StyleCards(orb)));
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

    // The orbs as cards in two or three columns, with add, remove, duplicate, and the one-orb-per-source shortcuts.
    private FrameworkElement OrbList(List<SpeedOrbDef> orbs)
    {
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = orbs.Count > 4 ? 3 : 2, Margin = new Thickness(-4, 0, -4, 0) };
        for (var i = 0; i < orbs.Count; i++)
        {
            var index = i;
            var o = orbs[i];
            // The orb in its style, its name with the style under it, and its unit.
            // The orb drawn as the Style cards draw it (still), its name and style, and its unit switch.
            var preview = StylePreview(o.Style, 52, false);
            var unitSwitch = SegmentBorder(DockChoices("SpeedUnit" + o.Id, [("tok/s", SpeedUnit.Tokens), (SpeedMoneyUnit(), SpeedUnit.Cost)], o.Unit, unit =>
            {
                if (o.Unit == unit) return;
                var id = o.Id;
                Change(s => { if (s.SpeedOrbs.FirstOrDefault(x => x.Id == id) is { } def) def.Unit = unit; });
                ShowPage(AgentSpeedSettingsPage);
            }));
            // A small switch in the card's bottom right corner.
            if ((unitSwitch.Child as Grid)?.Children.OfType<System.Windows.Controls.Primitives.UniformGrid>().FirstOrDefault() is { } units)
            {
                units.Width = double.NaN;
                foreach (var choice in units.Children.OfType<RadioButton>()) { choice.FontSize = 10.5; choice.Padding = new Thickness(7, 2, 7, 2); }
            }
            unitSwitch.HorizontalAlignment = HorizontalAlignment.Right; unitSwitch.VerticalAlignment = VerticalAlignment.Bottom;
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), Children = { TextLine(SpeedOrbName(o), 14, TextPrimary, FontWeights.SemiBold), TextLine(SpeedStyleName(o.Style), 12, TextTertiary) } };
            foreach (var line in text.Children.OfType<TextBlock>()) line.TextTrimming = TextTrimming.CharacterEllipsis;
            var content = new Grid { Children = { new StackPanel { Orientation = Orientation.Horizontal, Children = { preview, text } }, unitSwitch } };
            var card = new RadioButton { Style = (Style)FindResource("SettingsTile"), Margin = new Thickness(4, 0, 4, 8), GroupName = "SpeedOrb", IsChecked = index == _speedOrbIndex, Content = content, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(card, SpeedOrbName(o));
            card.Checked += (_, _) => { if (_speedOrbIndex != index) { _speedOrbIndex = index; ShowPage(AgentSpeedSettingsPage); } };
            grid.Children.Add(card);
        }
        Button Link(string label, Action act, bool enabled)
        {
            var b = ActionButton(label, act); b.Style = (Style)FindResource("SettingsLink"); b.IsEnabled = enabled; b.VerticalAlignment = VerticalAlignment.Center; b.Margin = new Thickness(12, 0, 0, 0);
            // Accent while it can be used, grey while it cannot.
            b.Foreground = UI.Brush(enabled ? _palette.Accent : TextTertiary);
            return b;
        }
        var chosen = orbs[_speedOrbIndex];
        var splitCount = chosen.Sources.Count == 0 ? SpeedSourceChoices.Length : chosen.Sources.Count;
        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var add = GlyphButton("M 3,8 H 13 M 8,3 V 13", 16, 16, Loc.T("添加圆环", "Add orb"), () => { Change(s => s.SpeedOrbs.Add(new SpeedOrbDef())); _speedOrbIndex = S.SpeedOrbs.Count - 1; ShowPage(AgentSpeedSettingsPage); });
        var remove = GlyphButton("M 3,8 H 13", 16, 16, Loc.T("删除", "Remove"), () => { var id = chosen.Id; Change(s => s.SpeedOrbs.RemoveAll(o => o.Id == id)); _speedOrbIndex = 0; ShowPage(AgentSpeedSettingsPage); });
        add.IsEnabled = orbs.Count < DeckSettings.SpeedOrbMax; remove.IsEnabled = orbs.Count > 1;
        var duplicate = Link(Loc.T("复制", "Duplicate"), () => { var copy = chosen.Copy(); copy.Id = Guid.NewGuid().ToString("N")[..8]; Change(s => s.SpeedOrbs.Add(copy)); _speedOrbIndex = S.SpeedOrbs.Count - 1; ShowPage(AgentSpeedSettingsPage); }, orbs.Count < DeckSettings.SpeedOrbMax);
        duplicate.Margin = new Thickness(0);
        duplicate.Foreground = UI.Brush(orbs.Count < DeckSettings.SpeedOrbMax ? TextPrimary : TextTertiary);
        var copyIcon = Stroke("M 5.5,5.5 H 13.5 V 13.5 H 5.5 Z M 3,10.5 V 2.5 H 10.5", 14, 14, TextSecondary);
        copyIcon.StrokeThickness = 1.2; copyIcon.Margin = new Thickness(0, 0, 6, 0); copyIcon.VerticalAlignment = VerticalAlignment.Center;

        var bar = new Border { Width = 1, Height = 16, Background = UI.Brush(Divider), Margin = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        left.Children.Add(add); left.Children.Add(remove); left.Children.Add(bar); left.Children.Add(copyIcon); left.Children.Add(duplicate);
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
        var toolbar = new Grid { Margin = new Thickness(0, 10, 0, 14), Children = { left, right } };
        return new StackPanel { Children = { grid, new Border { Height = 1, Background = UI.Brush(Divider), Margin = new Thickness(0, 4, 0, 0) }, toolbar } };
    }

    // Which sources the chosen orb counts: none ticked is all of them, also the ones added later.
    private FrameworkElement SourceChecks(SpeedOrbDef orb)
    {
        var panel = new StackPanel();
        panel.Children.Add(SwitchRow(Loc.T("所有来源", "All sources"), Loc.T("包括之后添加或检测到的来源。", "Includes sources that are added or detected later."), orb.Sources.Count == 0, on =>
        {
            if (on && orb.Sources.Count > 0) { ChangeOrb(o => o.Sources = []); ShowPage(AgentSpeedSettingsPage); }
            else if (!on && orb.Sources.Count == 0) ShowPage(AgentSpeedSettingsPage);
        }));
        foreach (var (id, zh, en) in SpeedSourceChoices)
            panel.Children.Add(SwitchRow(Loc.T(zh, en), "", orb.Sources.Contains(id), on =>
            {
                if (on == orb.Sources.Contains(id)) return;
                ChangeOrb(o => { if (on) o.Sources.Add(id); else o.Sources.Remove(id); });
                ShowPage(AgentSpeedSettingsPage);
            }));
        return panel;
    }

    // An orb at rest showing 436 tok/s in a style, as the Style cards and the orb list draw it.
    private SpeedOrb StylePreview(SpeedStyle style, double side, bool centred)
    {
        var orb = new SpeedOrb { Side = side, OrbStyle = style, Intensity = S.SpeedIntensity, Animate = false, Number = "436", Unit = "tok/s", VerticalAlignment = VerticalAlignment.Center };
        if (centred) orb.HorizontalAlignment = HorizontalAlignment.Center;
        orb.Set(436, 2000, SpeedTier.Boost);
        return orb;
    }

    private readonly Dictionary<SpeedOrb, (long Start, SpeedTierTracker Tiers, int Step)> _playing = [];
    private System.Windows.Threading.DispatcherTimer? _playTimer;

    // Plays a style card's orb through SpeedDemo's 20 s sweep, looping, with pulses and a new peak; stopping puts it back at rest.
    private void PlayStyle(SpeedOrb orb, bool play)
    {
        if (!play || !S.Animations)
        {
            if (!_playing.Remove(orb)) return;
            orb.Animate = false; orb.Number = "436"; orb.Set(436, 2000, SpeedTier.Boost);
            if (_playing.Count == 0) _playTimer?.Stop();
            return;
        }
        if (_playing.ContainsKey(orb)) return;
        orb.Animate = true;
        _playing[orb] = (Environment.TickCount64, new SpeedTierTracker(), 0);
        if (_playTimer is null)
        {
            _playTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
            _playTimer.Tick += (_, _) =>
            {
                foreach (var (o, state) in _playing.ToList())
                {
                    var seconds = (Environment.TickCount64 - state.Start) / 1000.0 % SpeedDemo.Seconds;
                    var value = SpeedDemo.Value(seconds, 2000);
                    var step = (int)(seconds / 1.5);
                    if (step != state.Step && seconds > 1) o.Pulse(0.7);
                    if (state.Step < 8 && step >= 8) o.Peak();
                    _playing[o] = state with { Step = step };
                    o.Number = SpeedFormat.Tokens(value);
                    o.Set(value, 2000, state.Tiers.Update(value, 2000, Environment.TickCount64));
                }
            };
        }
        _playTimer.Start();
    }

    // One card per style, each a small live orb; the chosen style is described under them, its name in bold.
    private FrameworkElement StyleCards(SpeedOrbDef def)
    {
        SpeedStyle[] styles = [SpeedStyle.Led, SpeedStyle.Needle, SpeedStyle.Liquid, SpeedStyle.Reactor, SpeedStyle.Minimal];
        var note = new TextBlock { Margin = new Thickness(0, 10, 0, 12), FontSize = 12, Foreground = UI.Brush(TextSecondary), TextWrapping = TextWrapping.Wrap, FontFamily = SettingsFont(UiFontRole.Text) };
        void Describe(SpeedStyle style)
        {
            note.Inlines.Clear();
            note.Inlines.Add(new System.Windows.Documents.Run(SpeedStyleName(style) + ": ") { FontWeight = FontWeights.SemiBold, Foreground = UI.Brush(TextPrimary) });
            note.Inlines.Add(new System.Windows.Documents.Run(SpeedStyleNote(style)));
        }
        Describe(def.Style);
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = styles.Length, Margin = new Thickness(-4, 0, -4, 0) };
        foreach (var style in styles)
        {
            var name = SpeedStyleName(style);
            var orb = StylePreview(style, 56, true);
            var label = new TextBlock { Text = name, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0), FontSize = 12, Foreground = UI.Brush(TextPrimary), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
            var card = new RadioButton { Style = (Style)FindResource("SettingsTile"), Margin = new Thickness(4, 0, 4, 0), GroupName = "SpeedStyle" + def.Id, IsChecked = style == def.Style, Content = new StackPanel { Children = { orb, label } } };
            AutomationProperties.SetName(card, name);
            // The chosen card and the one under the pointer play the style: a looping sweep through the tiers.
            card.MouseEnter += (_, _) => PlayStyle(orb, true);
            card.MouseLeave += (_, _) => PlayStyle(orb, card.IsChecked == true);
            if (style == def.Style) card.Loaded += (_, _) => PlayStyle(orb, true);
            card.Unloaded += (_, _) => PlayStyle(orb, false);
            card.Checked += (_, _) => { Describe(style); if (def.Style != style) { ChangeOrb(o => o.Style = style); ShowPage(AgentSpeedSettingsPage); } };
            grid.Children.Add(card);
        }
        return new StackPanel { Children = { grid, note } };
    }
}
