using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using DeckIsland.Core;
using DeckIsland.Core.AgentSpeed;

namespace DeckIsland;

// "智能体速度" (AgentSpeedSettingsPage), in the AI usage group: the live token speed shown as an orb on the collapsed row.
public sealed partial class SettingsWindow
{
    internal const int AgentSpeedSettingsPage = 39;

    private static readonly (string Id, string Zh, string En)[] SpeedSourceChoices =
        [("all", "所有来源", "All sources"), (SpeedSources.ClaudeCode, "Claude Code", "Claude Code"), (SpeedSources.ClaudeDesktop, "Claude 桌面版", "Claude Desktop"), (SpeedSources.Codex, "Codex", "Codex")];
    private static readonly int[] SpeedRedlines = [100, 200, 400, 500, 1000, 2000];

    private void AgentSpeedSettings()
    {
        SectionTitle(Loc.T("智能体速度", "Agent speed"), description: Loc.T("读取智能体写在本机的记录，实时显示 token 速度。不联网、不改动记录。", "Reads the transcripts your agents already write on this PC and shows the live token speed. Nothing goes online and nothing is changed."));
        Target.Children.Add(OptionsCard(Loc.T("折叠栏上的圆环", "Orb on the collapsed bar"),
            Loc.T("速度越快，圆环越亮。", "The faster the agents write, the more the orb lights up."),
            SwitchRow(Loc.T("刘海样式中显示", "Show on the notch style"), "", S.NotchAgentSpeed, value => Change(s => s.NotchAgentSpeed = value)),
            SwitchRow(Loc.T("胶囊样式中显示", "Show on the capsule style"), "", S.CapsuleAgentSpeed, value => Change(s => s.CapsuleAgentSpeed = value)),
            Rule(),
            ChoiceRow(Loc.T("来源", "Source"), Loc.T("所有来源合计，或只看某一个智能体。", "All sources together, or one agent."),
                ProfileCombo(Loc.T("来源", "Source"), [.. SpeedSourceChoices.Select(c => Loc.T(c.Zh, c.En))], Math.Max(0, Array.FindIndex(SpeedSourceChoices, c => c.Id == S.SpeedSource)),
                    index => Change(s => s.SpeedSource = SpeedSourceChoices[index].Id), width: 190)),
            StyleCards(),
            ChoiceRow(Loc.T("单位", "Unit"), Loc.T("token/秒，或按基准货币计的费用/秒（API 等价价格，换算沿用“换算”页的基准货币）。", "Tokens per second, or cost per second in the Converter's base currency at API-equivalent prices."),
                ProfileCombo(Loc.T("单位", "Unit"), ["tok/s", S.ConverterBaseCurrency + "/s"], (int)S.SpeedUnit, index => Change(s => s.SpeedUnit = (SpeedUnit)index), width: 130)),
            ChoiceRow(Loc.T("空闲时", "When idle"), Loc.T("60 秒没有动静后：保持不变，淡出，或隐藏；智能体一开始工作就恢复。", "After 60 seconds without activity: stay as it is, fade, or hide. It returns as soon as an agent works."),
                ProfileCombo(Loc.T("空闲时", "When idle"), [Loc.T("保持不变", "Stay visible"), Loc.T("淡出", "Fade"), Loc.T("隐藏", "Hide")], (int)S.SpeedIdle, index => Change(s => s.SpeedIdle = (SpeedIdle)index), width: 150)),
            ChoiceRow(Loc.T("满格速度", "Full-scale speed"), Loc.T("圆环亮满时的 token/秒。", "The tokens per second at which the orb is full."),
                ProfileCombo(Loc.T("满格速度", "Full-scale speed"), [.. SpeedRedlines.Select(v => v + " tok/s")], Math.Max(0, Array.IndexOf(SpeedRedlines, S.SpeedRedline)), index => Change(s => s.SpeedRedline = SpeedRedlines[index]), width: 150))));
        Target.Children.Add(OptionsCard(Loc.T("效果", "Effects"), "",
            ChoiceRow(Loc.T("强度", "Intensity"), Loc.T("光晕和动画的强度。系统关闭动画时不显示效果。", "How strong the glow and motion are. With animations off, no effects show."),
                ProfileCombo(Loc.T("强度", "Intensity"), [Loc.T("关闭", "Off"), Loc.T("柔和", "Soft"), Loc.T("标准", "Standard"), Loc.T("最大", "Max")], (int)S.SpeedIntensity, index => Change(s => s.SpeedIntensity = (SpeedIntensity)index), width: 150)),
            SwitchRow(Loc.T("庆祝新纪录", "Celebrate new peaks"), Loc.T("今天的速度创新高时，圆环迸出金色光芒。", "A burst of gold rays when today's speed sets a new peak."), S.SpeedCelebratePeaks, value => Change(s => s.SpeedCelebratePeaks = value)),
            SwitchRow(Loc.T("回复脉冲", "Response pulses"), Loc.T("每完成一次回复，圆环泛起一圈波纹。", "A ring ripples out each time a response completes."), S.SpeedPulses, value => Change(s => s.SpeedPulses = value)),
            ChoiceRow(Loc.T("预览效果", "Preview effects"), Loc.T("20 秒演示，依次经过每个档位。需要先在折叠栏上显示圆环。", "A 20-second demo that sweeps through every tier. Show the orb on the collapsed bar first."),
                ActionButton(Loc.T("预览效果", "Preview effects"), () => _app.PreviewSpeed()))));
    }

    // One card per style, each a small live orb, with the chosen style described under them.
    private FrameworkElement StyleCards()
    {
        (SpeedStyle Style, string Name, string Note)[] styles =
        [
            (SpeedStyle.Led, Loc.T("LED 仪表", "LED gauge"), Loc.T("36 颗 LED 随速度逐个点亮。", "36 LEDs light up as the speed climbs.")),
            (SpeedStyle.Needle, Loc.T("指针转速表", "Needle tachometer"), Loc.T("刻度盘上的指针。", "A needle sweeping a dial.")),
            (SpeedStyle.Liquid, Loc.T("液态能量", "Liquid energy"), Loc.T("液面随速度升高并晃动。", "A liquid that rises and sloshes with the speed.")),
            (SpeedStyle.Reactor, Loc.T("反应堆", "Reactor"), Loc.T("旋转的环围着发亮的核心。", "Turning rings around a glowing core.")),
            (SpeedStyle.Minimal, Loc.T("极简圆环", "Minimal ring"), Loc.T("一圈简洁的进度环。", "A plain progress ring."))
        ];
        var note = TextLine(styles.First(x => x.Style == S.SpeedStyle).Note, 12, TextTertiary);
        note.Margin = new Thickness(0, 8, 0, 0);
        var grid = new UniformGrid { Columns = styles.Length, Margin = new Thickness(-6, 6, -6, 0) };
        foreach (var (style, name, text) in styles)
        {
            var orb = new SpeedOrb { Side = 56, OrbStyle = style, Intensity = S.SpeedIntensity, Animate = false, Number = "436", Unit = "tok/s", HorizontalAlignment = HorizontalAlignment.Center };
            orb.Set(436, 2000, SpeedTier.Boost);
            var card = new RadioButton
            {
                Style = (Style)FindResource("SettingsChoice"), Margin = new Thickness(6, 3, 6, 0), GroupName = "SpeedStyle", IsChecked = style == S.SpeedStyle,
                Content = new StackPanel { Children = { orb, new TextBlock { Text = name, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0), FontSize = 12, Foreground = UI.Brush(TextPrimary), TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center } } }
            };
            AutomationProperties.SetName(card, name);
            card.Checked += (_, _) => { note.Text = text; if (S.SpeedStyle != style) Change(s => s.SpeedStyle = style); };
            grid.Children.Add(card);
        }
        return new StackPanel { Margin = new Thickness(0, 0, 0, 16), Children = { SettingLabel(Loc.T("样式", "Style")), grid, note } };
    }
}
