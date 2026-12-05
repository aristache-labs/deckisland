using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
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
        [.. SpeedSources.Catalog.Select(c => (c.Id, c.Id == SpeedSources.ClaudeDesktop ? "Claude 桌面版" : c.Name, c.Name))];
    private static readonly int[] SpeedRedlines = [100, 200, 400, 500, 1000, 2000];
    private int _speedOrbIndex;

    private static string SpeedSourceName(string id) => SpeedSourceChoices.FirstOrDefault(c => c.Id == id) is { Id: not null } c ? Loc.T(c.Zh, c.En) : id;

    private static string SpeedOrbName(SpeedOrbDef orb, HashSet<string> available)
    {
        if (orb.Sources.Count == 0) return Loc.T("所有来源", "All sources");
        var names = string.Join(" + ", orb.Sources.Where(available.Contains).Select(SpeedSourceName));
        return names.Length > 0 ? names : Loc.T("没有可用来源", "No available sources");
    }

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

    private Image AgentSpeedSettingsIcon(string glyph, double size)
    {
        var pen = new Pen(UI.Brush(TextPrimary), 1.35)
        {
            StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round
        };
        var image = new DrawingImage(new GeometryDrawing(null, pen, Geometry.Parse(glyph)));
        image.Freeze();
        return new Image
        {
            Source = image, Width = size, Height = size, Stretch = Stretch.Uniform,
            VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false
        };
    }

    private Grid MainSpeedRow(string glyph, string title, string help, FrameworkElement control)
    {
        var row = AgentSpeedRow(null, title, help, control);
        row.Children.Add(AgentSpeedSettingsIcon(glyph, 24));
        return row;
    }

    private void AgentSpeedSettings()
    {
        _app.EnsureSpeedWatcher();
        var available = _app.AvailableSpeedSources();
        var orbs = S.SpeedOrbs;
        _speedOrbIndex = Math.Clamp(_speedOrbIndex, 0, orbs.Count - 1);
        var orb = orbs[_speedOrbIndex];
        CostHeading(Loc.T("折叠栏", "Collapsed bar"), Loc.T("圆环在折叠栏上的显示方式。", "How the orbs appear on the collapsed bar."));
        Target.Children.Add(AgentSpeedCard(MainSpeedRow("M 1,3 H 15 M 5,3 V 7 H 11 V 3", Loc.T("刘海样式中显示", "Show on the notch style"), "",
            Toggle(S.NotchAgentSpeed, Loc.T("刘海样式中显示", "Show on the notch style"), value => Change(s => s.NotchAgentSpeed = value)))));
        Target.Children.Add(AgentSpeedCard(MainSpeedRow("M 5,4 H 11 A 4,4 0 0 1 11,12 H 5 A 4,4 0 0 1 5,4 Z", Loc.T("胶囊样式中显示", "Show on the capsule style"), "",
            Toggle(S.CapsuleAgentSpeed, Loc.T("胶囊样式中显示", "Show on the capsule style"), value => Change(s => s.CapsuleAgentSpeed = value)))));
        Target.Children.Add(AgentSpeedCard(MainSpeedRow("M 2,3 H 14 V 13 H 2 Z M 5,7 H 11 M 5,10 H 9",
            Loc.T("不时显示来源名称", "Show the source name now and then"),
            Loc.T("每 20 秒显示 3 秒的来源缩写。", "Show the source abbreviation for 3 seconds every 20 seconds."),
            Toggle(S.SpeedNames, Loc.T("显示来源名称", "Show source names"), value => Change(s => s.SpeedNames = value)))));
        Target.Children.Add(AgentSpeedCard(MainSpeedRow("M 8,1 A 7,7 0 1 1 7.99,1 M 8,4 V 8 L 11,10",
            Loc.T("空闲时", "When idle"), Loc.T("60 秒没有动静后应用。智能体开始工作时恢复。", "Applies after 60 seconds of inactivity. The orb returns when an agent starts working."),
            ProfileCombo(Loc.T("空闲时", "When idle"), [Loc.T("保持不变", "Stay visible"), Loc.T("淡出", "Fade"), Loc.T("隐藏", "Hide")], (int)S.SpeedIdle, index => Change(s => s.SpeedIdle = (SpeedIdle)index), width: 150))));
        Target.Children.Add(AgentSpeedCard(MainSpeedRow("M 2,12 A 6,6 0 1 1 14,12 M 8,12 L 12,5",
            Loc.T("满格速度", "Full-scale speed"), Loc.T("圆环亮满时的 token/秒。", "The tokens per second at which an orb is full."),
            ProfileCombo(Loc.T("满格速度", "Full-scale speed"), [.. SpeedRedlines.Select(v => v + " tok/s")], Math.Max(0, Array.IndexOf(SpeedRedlines, S.SpeedRedline)), index => Change(s => s.SpeedRedline = SpeedRedlines[index]), width: 150)), 16));
        Target.Children.Add(OptionsCard(AgentSpeedSettingsIcon("M 8,1 A 7,7 0 1 1 7.99,1 M 8,4 A 4,4 0 1 1 7.99,4", 18), Loc.T("圆环", "Orbs") + "   " + orbs.Count + " / " + DeckSettings.SpeedOrbMax, Loc.T("每个圆环统计自己的来源，并有自己的样式和单位。", "Each orb counts its own sources and has its own style and unit."), OrbList(orbs, available)));
        Target.Children.Add(OptionsCard(AgentSpeedSettingsIcon("M 8,2 L 15,6 L 8,10 L 1,6 Z M 1,10 L 8,14 L 15,10", 18), Loc.T("来源：", "Sources: ") + SpeedOrbName(orb, available), "", SourceChecks(orb, available)));
        Target.Children.Add(OptionsCard(AgentSpeedSettingsIcon("M 2,12 L 10,4 L 13,7 L 5,15 H 2 Z M 11,2 L 13,0 M 14,4 H 16 M 5,3 V 6 M 3.5,4.5 H 6.5", 18), Loc.T("样式", "Style"), "", StyleCards(orb)));
    }

    // Changes the chosen orb, found again by its id.
    private void ChangeOrb(Action<SpeedOrbDef> change)
    {
        var id = S.SpeedOrbs[Math.Clamp(_speedOrbIndex, 0, S.SpeedOrbs.Count - 1)].Id;
        Change(s => { if (s.SpeedOrbs.FirstOrDefault(o => o.Id == id) is { } orb) change(orb); });
    }

    // The orbs as cards in two or three columns, with add, remove, duplicate, and the one-orb-per-source shortcuts.
    private FrameworkElement OrbList(List<SpeedOrbDef> orbs, HashSet<string> available)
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
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 0, 0), Children = { TextLine(SpeedOrbName(o, available), 14, TextPrimary, FontWeights.SemiBold), TextLine(SpeedStyleName(o.Style), 12, TextTertiary) } };
            foreach (var line in text.Children.OfType<TextBlock>()) line.TextTrimming = TextTrimming.CharacterEllipsis;
            var content = new Grid { Children = { new StackPanel { Orientation = Orientation.Horizontal, Children = { preview, text } }, unitSwitch } };
            var card = new RadioButton { Style = (Style)FindResource("SettingsTile"), Margin = new Thickness(4, 0, 4, 8), GroupName = "SpeedOrb", IsChecked = index == _speedOrbIndex, Content = content, HorizontalContentAlignment = HorizontalAlignment.Stretch };
            AutomationProperties.SetName(card, SpeedOrbName(o, available));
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
        var splitSources = SpeedSourceChoices.Where(c => available.Contains(c.Id)
            && (chosen.Sources.Count == 0 || chosen.Sources.Contains(c.Id))).Select(c => c.Id).ToArray();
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
            var at = _speedOrbIndex;
            Change(s =>
            {
                s.SpeedOrbs.RemoveAt(at);
                s.SpeedOrbs.InsertRange(at, splitSources.Select(src => new SpeedOrbDef { Sources = [src], Style = chosen.Style, Unit = chosen.Unit }));
            });
            ShowPage(AgentSpeedSettingsPage);
        }, splitSources.Length >= 2 && orbs.Count - 1 + splitSources.Length <= DeckSettings.SpeedOrbMax);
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
    private FrameworkElement SourceChecks(SpeedOrbDef orb, HashSet<string> available)
    {
        var panel = new StackPanel();
        panel.Children.Add(SwitchRow(Loc.T("所有来源", "All sources"), Loc.T("包括之后添加或检测到的来源。", "Includes sources that are added or detected later."), orb.Sources.Count == 0, on =>
        {
            if (on && orb.Sources.Count > 0) { ChangeOrb(o => o.Sources = []); ShowPage(AgentSpeedSettingsPage); }
            else if (!on && orb.Sources.Count == 0) ShowPage(AgentSpeedSettingsPage);
        }));
        foreach (var (id, zh, en) in SpeedSourceChoices.Where(c => available.Contains(c.Id)))
            panel.Children.Add(SwitchRow(Loc.T(zh, en), "", orb.Sources.Contains(id), on =>
            {
                if (on == orb.Sources.Contains(id)) return;
                ChangeOrb(o => { if (on) o.Sources.Add(id); else o.Sources.Remove(id); });
                ShowPage(AgentSpeedSettingsPage);
            }));
        var refresh = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        refresh.Tick += (_, _) =>
        {
            if (!available.SetEquals(_app.AvailableSpeedSources())) ShowPage(AgentSpeedSettingsPage);
        };
        panel.Loaded += (_, _) => refresh.Start();
        panel.Unloaded += (_, _) => refresh.Stop();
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
