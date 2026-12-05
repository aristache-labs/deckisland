using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using DockSide = System.Windows.Controls.Dock;
using DeckIsland.Core;
using AgentSpeed.Core;
using DeckIsland.Core.AgentSpeed;

namespace DeckIsland;

// The Agents list of the Agent speed page as agent-speed's dashboard draws it: name and source, what the agent is doing, its reasoning
// effort, its performance score and its speed, with the score card (METRICS 6.9, DESIGN 12) as the hover card.
public partial class MainWindow
{
    private const string SharedState = "speedState", SharedEffort = "speedEffort", SharedPerf = "speedPerf", SharedRate = "speedRate";
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    // Below 10,000 in full with grouping; from there three significant digits with k or M.
    private static string PerfText(int v)
    {
        if (v < 10_000) return v.ToString("N0", Invariant);
        var (scaled, suffix) = v >= 999_500 ? (v / 1_000_000.0, "M") : (v / 1000.0, "k");
        if (suffix == "k" && Math.Round(scaled) >= 1000) (scaled, suffix) = (1.0, "M");
        return scaled.ToString(scaled < 100 ? (scaled < 10 ? "0.00" : "0.0") : "0", Invariant) + suffix;
    }

    // Names on the left, state, effort and Perf in the middle, tok/s on the right.
    private static Grid AgentColumns()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star), MinWidth = 0 });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 44 });
        return grid;
    }

    // The middle group: its columns are shared by every row, so the effort pills and scores line up.
    private static Grid MiddleColumns()
    {
        var grid = new Grid { HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var group in new[] { SharedState, SharedEffort, SharedPerf })
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, SharedSizeGroup = group });
        return grid;
    }

    private FrameworkElement AgentsHeader()
    {
        var grid = AgentColumns();
        var title = TitleWithTag(Loc.T("智能体", "Agents"));
        var perf = SpeedText(Loc.T("性能", "Perf"), 10, Look.Secondary); perf.TextAlignment = TextAlignment.Right; perf.Margin = new Thickness(8, 0, 0, 0);
        var rate = SpeedText("tok/s", 10, Look.Secondary); rate.TextAlignment = TextAlignment.Right; rate.HorizontalAlignment = HorizontalAlignment.Right;
        var middle = MiddleColumns();
        foreach (var col in new[] { 0, 1 }) middle.Children.Add(At(new Border { Width = 0 }, 0, col));
        middle.Children.Add(At(perf, 0, 2));
        grid.Children.Add(At(title, 0, 0)); grid.Children.Add(At(middle, 0, 1)); grid.Children.Add(At(rate, 0, 2));
        return grid;
    }

    private void FillSpeedAgents(SpeedSnapshot s)
    {
        var rows = new List<UIElement>();
        var keys = s.Rows.Select(r => r.Key).ToHashSet();
        var tops = s.Rows.Where(r => r.ParentKey is null || !keys.Contains(r.ParentKey))
            .OrderBy(a => a.Phase == SpeedPhase.Idle).ThenByDescending(a => s.LiveByAgent.GetValueOrDefault(a.Key));
        // A sub-agent sits under its parent, indented, with a connector.
        var ordered = tops.SelectMany(t => new[] { (Agent: t, Child: false) }.Concat(s.Rows.Where(r => r.ParentKey == t.Key).Select(r => (Agent: r, Child: true)))).Take(8);
        foreach (var (agent, child) in ordered)
        {
            var row = AgentRow(s, agent, child, out var card);
            rows.Add(SpeedHost("agent:" + agent.Key, row, _ => card()));
        }
        if (rows.Count == 0) rows.Add(SpeedEmpty(Loc.T("现在没有智能体在工作", "No agents are working right now")));
        SetSpeedRows(_speedPageAgents!, rows, "agent:");
    }

    private FrameworkElement AgentRow(SpeedSnapshot s, SpeedAgent agent, bool child, out Func<FrameworkElement> card)
    {
        var source = SpeedSourceRows.FirstOrDefault(r => r.Id == agent.Source);
        var sourceName = source.Name ?? agent.Source;
        var colour = source.Colour ?? "#94A3B8";
        var perf = s.Perf.GetValueOrDefault(agent.Key);
        var live = s.LiveByAgent.GetValueOrDefault(agent.Key);
        var name = agent.Project.Length > 0 ? agent.Project : sourceName;

        var signals = s.Signals.GetValueOrDefault(agent.Key);
        var title = SpeedText(name, 12.5, Look.Primary, FontWeights.SemiBold);
        // An amber loop mark before the name while the agent goes in circles (METRICS 6.10).
        if (signals?.IsLooping == true)
            title.Inlines.InsertBefore(title.Inlines.FirstInline, new System.Windows.Documents.Run(" ") { FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 11, Foreground = UI.Brush("#F59E0B") });
        var sub = SpeedText((child ? Loc.T("子智能体 · ", "Sub-agent · ") : "") + sourceName + (agent.Model.Length > 0 ? " · " + agent.Model : ""), 10.5, Look.Secondary);
        // One line, cut with an ellipsis: the column takes what the page's width leaves it.
        sub.TextWrapping = TextWrapping.NoWrap; sub.TextTrimming = TextTrimming.CharacterEllipsis; title.TextTrimming = TextTrimming.CharacterEllipsis;
        var rate = SpeedText(live >= 0.5 ? SpeedFormat.Tokens(live) : "–", 12, live >= 0.5 ? Look.Primary : Look.Secondary, FontWeights.SemiBold);
        rate.TextAlignment = TextAlignment.Right; rate.HorizontalAlignment = HorizontalAlignment.Right; rate.VerticalAlignment = VerticalAlignment.Center;

        var row = AgentColumns();
        row.Margin = new Thickness(0, 6, 0, 0); row.Background = Brushes.Transparent;
        var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title, sub } };
        if (child)
        {
            // An elbow joins the sub-agent to the parent above it.
            var elbow = new Border { Width = 9, Height = 14, BorderThickness = new Thickness(1, 0, 0, 1), BorderBrush = UI.Brush(Look.Outline), CornerRadius = new CornerRadius(0, 0, 0, 4), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(4, -6, 8, 0) };
            var tree = new DockPanel { LastChildFill = true, Margin = new Thickness(2, 0, 0, 0) };
            DockPanel.SetDock(elbow, DockSide.Left);
            tree.Children.Add(elbow); tree.Children.Add(names);
            row.Margin = new Thickness(0, 3, 0, 0);
            row.Children.Add(At(tree, 0, 0));
        }
        else row.Children.Add(At(names, 0, 0));
        var middle = MiddleColumns();
        middle.Children.Add(At(SpeedPhaseIcon(agent, colour), 0, 0));
        middle.Children.Add(At(EffortCapsule(agent), 0, 1));
        middle.Children.Add(At(PerfNumber(perf), 0, 2));
        row.Children.Add(At(middle, 0, 1));
        // A working agent that is not writing tokens right now (waiting on a tool or the model) shows an hourglass; one that has finished or stopped, a dash.
        FrameworkElement rateCell = rate;
        if (live < 0.5 && agent.Phase != SpeedPhase.Idle)
            rateCell = new Path
            {
                Data = Geometry.Parse("M 3,1.5 H 11 M 3,14.5 H 11 M 4,1.5 C 4,6 7,6.5 7,8 C 7,9.5 4,10 4,14.5 M 10,1.5 C 10,6 7,6.5 7,8 C 7,9.5 10,10 10,14.5"),
                Stroke = UI.Brush(Look.Secondary), StrokeThickness = 1.2, StrokeLineJoin = PenLineJoin.Round, Width = 14, Height = 14, Stretch = Stretch.Uniform,
                Margin = new Thickness(10, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center
            };
        row.Children.Add(At(rateCell, 0, 2));
        card = () => BuildCard(agent, perf, colour, sourceName, signals);
        return row;
    }

    // Generating: three dots in the source's colour; waiting on tools: a wrench; idle: a quiet dot.
    private FrameworkElement SpeedPhaseIcon(SpeedAgent agent, string colour)
    {
        FrameworkElement icon;
        if (agent.Phase == SpeedPhase.Generating)
        {
            var dots = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            for (var i = 0; i < 3; i++)
            {
                var dot = SpeedDot(colour, 4); dot.Margin = new Thickness(0, 0, i < 2 ? 3 : 0, 0);
                if (Settings.Animations) dot.BeginAnimation(UIElement.OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0.25, 1, TimeSpan.FromMilliseconds(450))
                { AutoReverse = true, RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever, BeginTime = TimeSpan.FromMilliseconds(i * 150) });
                dots.Children.Add(dot);
            }
            icon = dots;
        }
        else if (agent.Phase == SpeedPhase.Tools)
            icon = new Path { Data = Geometry.Parse("M 11,2.5 A 3.2,3.2 0 0 0 7.1,6.9 L 2.4,11.6 A 1.2,1.2 0 0 0 4.4,13.6 L 9.1,8.9 A 3.2,3.2 0 0 0 13.5,5 L 11.5,7 L 9.5,6.5 L 9,4.5 Z"),
                Stroke = UI.Brush(Look.Secondary), StrokeThickness = 1.2, StrokeLineJoin = PenLineJoin.Round, Width = 16, Height = 16, Stretch = Stretch.Uniform };
        else icon = new Ellipse { Width = 6, Height = 6, Fill = UI.Brush(Look.Tertiary) };
        icon.Margin = new Thickness(8, 0, 6, 0); icon.HorizontalAlignment = HorizontalAlignment.Center; icon.VerticalAlignment = VerticalAlignment.Center;
        return icon;
    }

    // The effort's meter (five rising bars, lit up to its level) and its word, in a pill; nothing when the agent logs no effort.
    // The effort's meter (five rising bars, lit up to its level) and its word, in a pill; ultra and ultracode light the top rung in a gradient,
    // a value only a config file holds is drawn paler and dotted, and a fast speed adds its bolts. Nothing when the agent has no effort.
    private FrameworkElement EffortCapsule(SpeedAgent agent)
    {
        if (agent.Effort is not { } effort) return new Border { Width = 0 };
        var level = AgentSpeed.Core.EffortAndSpeed.Level(effort);
        var top = AgentSpeed.Core.EffortAndSpeed.IsTopRung(effort);
        var bars = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        for (var i = 0; i < 5; i++)
        {
            var lit = level is { } l && i < l;
            Brush fill = lit && top && i == 4 ? new LinearGradientBrush(Color.FromRgb(0xFB, 0xBF, 0x24), Color.FromRgb(0xEC, 0x48, 0x99), 90) : UI.Brush(lit ? Look.Primary : Look.Outline);
            bars.Children.Add(new Border { Width = 2.5, Height = 4 + i * 1.8, Margin = new Thickness(0, 0, 1.5, 0), VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(1), Background = fill });
        }
        var word = SpeedText(effort, 11, agent.EffortConfigured ? Look.Secondary : Look.Primary, FontWeights.SemiBold);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Children = { bars, word } };
        // A fast service tier or accelerator: one bolt, two for the fastest.
        for (var i = 0; i < (agent.Speed is { } speed ? AgentSpeed.Core.EffortAndSpeed.Bolts(speed) : 0); i++)
            row.Children.Add(new Path { Data = Geometry.Parse("M 6,0.5 L 1.5,7 H 5 L 4,11.5 L 8.5,5 H 5 Z"), Fill = UI.Brush("#FBBF24"), Width = 7, Height = 11, Stretch = Stretch.Uniform, Margin = new Thickness(i == 0 ? 6 : 2, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        var pill = new Border
        {
            Background = UI.Brush(Look.Fill), CornerRadius = new CornerRadius(10), Padding = new Thickness(7, 2, 9, 2), Margin = new Thickness(4, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center,
            Child = row, ToolTip = Loc.T("推理强度：", "Reasoning effort: ") + effort + (agent.EffortConfigured ? Loc.T("（来自配置文件）", " (from a config file)") : "")
        };
        return pill;
    }

    private FrameworkElement PerfNumber(SpeedPerf? perf)
    {
        var text = SpeedText(perf?.Shown is { } v ? PerfText(v) : "–", 12.5, perf?.Form == PerfForm.Live ? Look.Primary : Look.Tertiary, FontWeights.SemiBold);
        text.TextAlignment = TextAlignment.Right; text.Margin = new Thickness(8, 0, 0, 0); text.VerticalAlignment = VerticalAlignment.Center;
        if (perf is { Provisional: true })
            text.TextDecorations = [new TextDecoration { Location = TextDecorationLocation.Underline, Pen = new Pen(UI.Brush(Look.Tertiary), 1) { DashStyle = DashStyles.Dot } }];
        return text;
    }

    // ---- the score card ----

    // One host per row, kept from reading to reading: its content is rebuilt every time, but the host – the tooltip's owner – stays under
    // the pointer, so a tooltip neither restarts its delay nor closes while the figures change, and an open one shows the newest.
    private readonly Dictionary<string, Border> _speedHosts = [];

    private Border SpeedHost(string key, FrameworkElement content, Func<Border, FrameworkElement>? tip)
    {
        if (!_speedHosts.TryGetValue(key, out var host)) _speedHosts[key] = host = new Border { Background = Brushes.Transparent };
        host.Child = content;
        host.Tag = tip;
        if (tip is null) host.ToolTip = null;
        else if (host.ToolTip is null) host.ToolTip = SpeedTip(host, () => ((Func<Border, FrameworkElement>)host.Tag!)(host));
        else if (host.ToolTip is ToolTip { IsOpen: true } open) open.Content = tip(host);
        return host;
    }

    // Puts the rows in the list, touching it only when they or their order changed, and forgets hosts of rows that are gone.
    private void SetSpeedRows(Panel list, List<UIElement> rows, string prefix)
    {
        if (!list.Children.Cast<UIElement>().SequenceEqual(rows))
        {
            list.Children.Clear();
            foreach (var row in rows) list.Children.Add(row);
        }
        foreach (var gone in _speedHosts.Where(h => h.Key.StartsWith(prefix, StringComparison.Ordinal) && !rows.Contains(h.Value)).Select(h => h.Key).ToList()) _speedHosts.Remove(gone);
    }

    // A tooltip beside the expanded page, never over it, on the side facing the middle of the monitor. Its place is worked out in screen
    // coordinates each time it opens and then stays: nothing moves it while the pointer moves over the owner. It is its own window, so
    // the pointer passes through it, and it closes when the pointer leaves the owner.
    private ToolTip SpeedTip(FrameworkElement owner, Func<FrameworkElement> content)
    {
        var tip = new ToolTip
        {
            PlacementTarget = owner, Placement = PlacementMode.Absolute, HasDropShadow = false, Background = Brushes.Transparent,
            BorderThickness = new Thickness(0), Padding = new Thickness(0), IsHitTestVisible = false
        };
        // Opened and closed here, not by WPF's tooltip service, which closes a tooltip on every click: this one shows 250 ms after the
        // pointer comes onto the owner and stays, clicks or not, until the pointer leaves.
        ToolTipService.SetIsEnabled(owner, false);
        var delay = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        owner.MouseEnter += (_, _) => { if (!tip.IsOpen) delay.Start(); };
        // WPF keeps a tooltip open while the pointer is on it; this one closes as soon as the pointer leaves its owner, and when the owner
        // goes away (the page collapses or is rebuilt), so it can never be left behind on the desktop.
        owner.MouseLeave += (_, _) => { delay.Stop(); tip.IsOpen = false; };

        owner.IsVisibleChanged += (_, e) => { if (e.NewValue is false) { delay.Stop(); tip.IsOpen = false; } };
        owner.Unloaded += (_, _) => { delay.Stop(); tip.IsOpen = false; };
        // The pointer passes through the tooltip's window, so moving onto it counts as leaving the owner.
        tip.Opened += (_, _) =>
        {
            if (System.Windows.PresentationSource.FromVisual(tip) is System.Windows.Interop.HwndSource popup)
                SetWindowLong(popup.Handle, GwlExStyle, GetWindowLong(popup.Handle, GwlExStyle) | WsExTransparent | WsExNoActivate);
        };
        delay.Tick += (_, _) =>
        {
            delay.Stop();
            if (!owner.IsMouseOver || !owner.IsVisible) return;
            var card = content();
            tip.Content = card;
            card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var size = card.DesiredSize;
            if (System.Windows.PresentationSource.FromVisual(owner) is not { } source) return;
            var fromDevice = source.CompositionTarget.TransformFromDevice;
            Rect Bounds(FrameworkElement element) => new(fromDevice.Transform(element.PointToScreen(new Point())), new Size(element.ActualWidth, element.ActualHeight));
            Rect page = Bounds(AgentSpeedContent), card0 = Bounds(owner);
            const double gap = 8;
            var screen = MonitorOf(this, fromDevice);
            double Clamp(double v, double lo, double hi) => Math.Clamp(v, lo, Math.Max(lo, hi));
            // On the side of the page that faces the middle of the monitor: right of it when the page is in the left half, left of it when
            // in the right half, whichever edge the bar is on; the other side only when this one has no room. Level with the hovered card.
            var rightFirst = page.Left + page.Width / 2 < screen.Left + screen.Width / 2;
            var rightRoom = screen.Right - (page.Right + gap) >= size.Width;
            var leftRoom = page.Left - gap - screen.Left >= size.Width;
            var onRight = rightFirst ? rightRoom || !leftRoom : !leftRoom && rightRoom;
            tip.HorizontalOffset = Clamp(onRight ? page.Right + gap : page.Left - size.Width - gap, screen.Left, screen.Right - size.Width);
            tip.VerticalOffset = Clamp(card0.Top, screen.Top, screen.Bottom - size.Height);
            tip.IsOpen = true;
        };
        return tip;
    }

    // The work area of the monitor the window is on, in DIPs.
    private static Rect MonitorOf(Window window, System.Windows.Media.Matrix fromDevice)
    {
        var info = new MonitorInfo { Size = System.Runtime.InteropServices.Marshal.SizeOf<MonitorInfo>() };
        var monitor = MonitorFromWindow(new System.Windows.Interop.WindowInteropHelper(window).Handle, 2);
        if (!GetMonitorInfo(monitor, ref info)) return new Rect(SystemParameters.WorkArea.Left, SystemParameters.WorkArea.Top, SystemParameters.WorkArea.Width, SystemParameters.WorkArea.Height);
        var topLeft = fromDevice.Transform(new Point(info.Work.Left, info.Work.Top));
        var bottomRight = fromDevice.Transform(new Point(info.Work.Right, info.Work.Bottom));
        return new Rect(topLeft, bottomRight);
    }

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] private struct NativeRect { public int Left, Top, Right, Bottom; }
    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] private struct MonitorInfo { public int Size; public NativeRect Monitor, Work; public int Flags; }
    private const int GwlExStyle = -20, WsExTransparent = 0x20, WsExNoActivate = 0x08000000;
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr window, int index);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr window, int index, int value);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, int flags);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

    // The popup colour with its transparency taken out: a tooltip is its own window and must not show the desktop through it.
    private static Color OpaquePopup() { var c = PanelTheme.ColorOf("popup"); c.A = 255; return c; }

    private FrameworkElement BuildCard(SpeedAgent agent, SpeedPerf? perf, string colour, string sourceName, AgentSpeed.Core.Work.WorkSignals? signals = null)
    {
        var stack = new StackPanel { Width = 360 };
        stack.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { SpeedDot(colour, 8), SpeedText(agent.Project.Length > 0 ? agent.Project : sourceName, 14, Look.Primary, FontWeights.SemiBold) } });
        stack.Children.Add(SpeedText((agent.Model.Length > 0 ? agent.Model + " · " : "") + sourceName, 11.5, Look.Secondary));
        stack.Children.Add(CardRule());
        var phase = agent.Phase switch { SpeedPhase.Generating => Loc.T("生成中", "Generating"), SpeedPhase.Tools => Loc.T("使用工具", "In tools"), _ => Loc.T("空闲", "Idle") };
        stack.Children.Add(SpeedText(phase, 11, Look.Secondary));
        var shown = perf?.Shown;
        var number = SpeedText(shown is { } v ? v.ToString("N0", Invariant) : "–", 34, perf?.Form == PerfForm.Live ? Look.Primary : Look.Secondary, FontWeights.SemiBold);
        number.Margin = new Thickness(0, 2, 0, 4);
        stack.Children.Add(VsUsual(agent, perf) is { } vs ? new DockPanel { LastChildFill = false, Children = { number, vs } } : number);
        if (perf is null || perf.Score is null)
        {
            var n = perf?.N ?? 0;
            stack.Children.Add(Wrap(Loc.T($"最近 30 分钟只有 {n} 次计时请求；需要至少 3 次才有分数。", $"Only {n} timed requests in the last 30 minutes; a score needs at least 3."), 12, Look.Secondary, 6));
        }
        else
        {
            stack.Children.Add(ScoreScale(perf.Score.Value));
            stack.Children.Add(Wrap(CardSummary(perf), 12.5, Look.Primary, 8));
            if (perf.Provisional) stack.Children.Add(Wrap(Loc.T($"目前只有 {perf.N} 次计时请求，分数还会波动；到 10 次后虚线消失。", $"Only {perf.N} timed requests so far, so the score can still swing; the dotted line goes away at 10."), 11, Look.Tertiary, 4));
            stack.Children.Add(CardGroup(Loc.T("速度", "SPEED"), perf, PerfPart.T, PerfPart.L, PerfPart.R));
            stack.Children.Add(CardGroup(Loc.T("效率", "EFFICIENCY"), perf, PerfPart.N, PerfPart.U, PerfPart.S, PerfPart.H));
        }
        if (signals is { } work && (work.Looping is not null || work.Repeating is not null || work.Novelty is not null))
        {
            stack.Children.Add(CardRule());
            var head = SpeedText(Loc.T("行为", "BEHAVIOUR"), 10.5, Look.Secondary, FontWeights.SemiBold); head.Margin = new Thickness(0, 0, 0, 4);
            stack.Children.Add(head);
            TextBlock Mark(string glyph, string colour2, string text)
            {
                var line = Wrap(text, 12, Look.Primary, 3);
                line.Inlines.InsertBefore(line.Inlines.FirstInline, new System.Windows.Documents.Run(glyph + " ") { FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 11, Foreground = UI.Brush(colour2) });
                return line;
            }
            if (work.Looping is { } loops) stack.Children.Add(Mark("", "#F59E0B", Loc.T($"在原地打转：相同的操作重复了 {loops} 次，其中有失败", $"Going in circles: the same actions repeated {loops} times, some failing")));
            else if (work.Repeating is { } repeats) stack.Children.Add(Mark("", Look.Secondary, Loc.T($"重复相同的操作 {repeats} 次（没有失败，可能在等待）", $"Repeating the same actions {repeats} times (no failures, possibly waiting)")));
            if (work.Novelty is { } novelty)
                stack.Children.Add(Wrap(Loc.T($"新操作 {Math.Round(novelty * 100)}% · 失败 {work.Failed} · 已恢复 {work.Recovered}", $"New actions {Math.Round(novelty * 100)}% · failed {work.Failed} · recovered {work.Recovered}"), 12, Look.Secondary, 3));
        }
        // The network bytes of this agent and its tools today, and now (METRICS 10.6), when the helper measures them.
        if (Shared.SpeedTraffic && _app.SpeedTrafficSnapshot.Agents.TryGetValue(agent.Key, out var traffic))
        {
            var today = traffic.Today.Total(Shared.SpeedTrafficIncludeTools);
            var net = Loc.T("网络 今天 ↓ ", "Network today ↓ ") + AgentSpeed.Core.Traffic.TrafficFormat.Total(today.Rx) + "  ↑ " + AgentSpeed.Core.Traffic.TrafficFormat.Total(today.Tx);
            if (traffic.Live(Shared.SpeedTrafficIncludeTools) is { } now) net += Loc.T("   现在 ↓ ", "   now ↓ ") + AgentSpeed.Core.Traffic.TrafficFormat.Rate(now.Rx, Shared.SpeedTrafficBits) + "  ↑ " + AgentSpeed.Core.Traffic.TrafficFormat.Rate(now.Tx, Shared.SpeedTrafficBits);
            stack.Children.Add(CardRule());
            stack.Children.Add(Wrap(net, 12, Look.Secondary, 0));
        }
        stack.Children.Add(CardRule());
        if (perf is { N: > 0 }) stack.Children.Add(SpeedText(Loc.T($"{perf.N} 次计时请求 · 最近 30 分钟", $"{perf.N} timed requests · last 30 minutes"), 11.5, Look.Primary));
        if (agent.Effort is not null) stack.Children.Add(SpeedText(Loc.T("推理强度：", "Reasoning effort: ") + agent.Effort, 11.5, Look.Primary));
        stack.Children.Add(Wrap(Loc.T("1000 是参考水平，没有上限；参考值按开发者自己的日志校准，并非行业标准。", "1000 is the reference level, with no upper limit; the reference values were calibrated on the developer's own logs, not an industry standard."), 10.5, Look.Tertiary, 8));
        return new Border
        {
            Child = stack, Padding = new Thickness(16, 14, 16, 14), CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1),
            Background = new SolidColorBrush(OpaquePopup()), BorderBrush = UI.Brush(PanelTheme.Hex("popupBorder"))
        };
    }

    // The score against the same source and model on this computer over the 14 days before today (METRICS 6.11); none until 20 responses.
    private FrameworkElement? VsUsual(SpeedAgent agent, SpeedPerf? perf)
    {
        if (perf?.Score is not { } score || perf.Model is null || _app.SpeedKind(agent.Source) is not { } kind) return null;
        var today = DateTime.Now.ToString("yyyy-MM-dd", Invariant);
        if (AgentSpeed.Core.Perf.PerfHistory.BaselineOf(_app.SpeedHistoryHub.PerfRecords, kind, perf.Model, today) is not { } baseline) return null;
        var percent = SpeedPerf.Round(100 * (score / baseline - 1));
        var text = (percent > 0 ? "+" : percent < 0 ? "−" : "±") + Math.Abs(percent).ToString(Invariant) + "% " + Loc.T("较平常", "vs usual");
        var pill = new Border
        {
            Background = UI.Brush(Look.Fill), CornerRadius = new CornerRadius(10), Padding = new Thickness(9, 3, 9, 3), VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 0, 0), Child = SpeedText(text, 11.5, Look.Secondary, FontWeights.SemiBold),
            ToolTip = Loc.T("与这台电脑上同一来源和模型前 14 天的汇总分数相比", "Compared with the pooled score of the same source and model on this computer over the 14 days before today")
        };
        DockPanel.SetDock(pill, DockSide.Right);
        return pill;
    }

    private TextBlock Wrap(string text, double size, string colour, double top)
    {
        var block = SpeedText(text, size, colour); block.TextWrapping = TextWrapping.Wrap; block.TextTrimming = TextTrimming.None; block.Margin = new Thickness(0, top, 0, 0); return block;
    }

    private Border CardRule() => new() { Height = 1, Background = UI.Brush(Look.Hairline), Margin = new Thickness(0, 10, 0, 10) };

    // Slower below 700, Standard from 700, Fast from 1300, Very fast from 2000; the slowest part when two are present and one is below 1000.
    private static string CardSummary(SpeedPerf perf)
    {
        var score = perf.Score!.Value;
        var tier = perf.Shown < 700 ? Loc.T("较慢", "Slower") : perf.Shown < 1300 ? Loc.T("标准", "Standard") : perf.Shown < 2000 ? Loc.T("较快", "Fast") : Loc.T("很快", "Very fast");
        var text = tier + " · " + (score / 1000).ToString("0.00", Invariant) + Loc.T("× 参考水平", "× the reference");
        var present = perf.Components.Where(c => c.Present).ToList();
        if (present.Count < 2) return text;
        var slowest = present.MinBy(c => c.SubScore)!;
        return slowest.SubScore < 1000 ? text + " · " + Loc.T("最慢的部分：", "slowest part: ") + PartName(slowest.Part) : text + " · " + Loc.T("每一项都高于参考", "every part above it");
    }

    private static string PartName(PerfPart part) => part switch
    {
        PerfPart.T => Loc.T("吞吐", "Throughput"), PerfPart.L => Loc.T("延迟 P50", "Latency P50"), PerfPart.R => Loc.T("思考速度", "Thinking speed"),
        PerfPart.N => Loc.T("工具节奏", "Tool pace"), PerfPart.U => Loc.T("工具耗时", "Tool time"), PerfPart.S => Loc.T("工具成功率", "Tool success"), _ => Loc.T("缓存命中", "Cache hits")
    };

    private static string PartDescription(PerfPart part) => part switch
    {
        PerfPart.T => Loc.T("响应时每秒写出的 token", "Tokens written per second while responding"),
        PerfPart.L => Loc.T("请求后多久开始出内容（中位数）", "How soon content starts after a request (median)"),
        PerfPart.R => Loc.T("响应时每秒的推理 token", "Reasoning tokens per second while responding"),
        PerfPart.N => Loc.T("每活跃分钟的工具调用数", "Tool calls per active minute"),
        PerfPart.U => Loc.T("从工具调用到结果的典型时间", "Typical time from a tool call to its result"),
        PerfPart.S => Loc.T("没有报错的工具调用占比", "Share of tool calls that returned without an error"),
        _ => Loc.T("从缓存读取的输入 token 占比", "Share of input tokens read from the cache")
    };

    private static string PartValue(PerfComponent c) => c.Part switch
    {
        PerfPart.T or PerfPart.R => Math.Round(c.Measure!.Value).ToString("0", Invariant) + " tok/s",
        PerfPart.L or PerfPart.U => c.Measure >= 1000 ? (c.Measure!.Value / 1000).ToString("0.0", Invariant) + " s" : Math.Round(c.Measure!.Value).ToString("0", Invariant) + " ms",
        PerfPart.N => c.Measure!.Value.ToString("0.0", Invariant) + "/min",
        _ => Math.Round(c.Measure!.Value * 100).ToString("0", Invariant) + "%"
    };

    // 250 to 4000 on a log scale, with 500, 1000, 2000 and 4000 marked and the score as a dot.
    private FrameworkElement ScoreScale(double score)
    {
        var grid = new Grid { Height = 30, Margin = new Thickness(0, 0, 0, 2) };
        var canvas = new Canvas { Height = 30 };
        double At(double v, double width) => Math.Clamp(Math.Log2(Math.Max(v, 1) / 250) / 4, 0, 1) * width;
        grid.SizeChanged += (_, e) =>
        {
            canvas.Children.Clear();
            var w = e.NewSize.Width;
            canvas.Children.Add(new Border { Width = w, Height = 6, Background = UI.Brush(Look.Fill), CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 4, 0, 0) });
            canvas.Children.Add(new Border { Width = Math.Max(2, At(score, w)), Height = 6, Background = UI.Brush(Look.Secondary), CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 4, 0, 0) });
            foreach (var tick in new[] { 500, 1000, 2000, 4000 })
            {
                var x = At(tick, w);
                var mark = new Border { Width = 1, Height = tick == 1000 ? 12 : 8, Background = UI.Brush(Look.Outline) };
                Canvas.SetLeft(mark, Math.Min(x, w - 1)); Canvas.SetTop(mark, tick == 1000 ? 1 : 3);
                var label = SpeedText(tick.ToString(Invariant), 10, tick == 1000 ? Look.Primary : Look.Secondary, tick == 1000 ? FontWeights.SemiBold : null);
                label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Canvas.SetLeft(label, Math.Clamp(x - label.DesiredSize.Width / 2, 0, w - label.DesiredSize.Width)); Canvas.SetTop(label, 14);
                canvas.Children.Add(mark); canvas.Children.Add(label);
            }
        };
        grid.Children.Add(canvas);
        return grid;
    }

    private FrameworkElement CardGroup(string title, SpeedPerf perf, params PerfPart[] parts)
    {
        var stack = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
        var head = SpeedText(title, 10.5, Look.Secondary, FontWeights.SemiBold); head.Margin = new Thickness(0, 0, 0, 4);
        stack.Children.Add(head);
        foreach (var part in parts)
        {
            var c = perf.Part(part);
            if (!c.Present && c.Reason == PerfAbsence.NotRecorded) continue;
            var line = new Grid { Margin = new Thickness(0, 5, 0, 0) };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(78) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(54) });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(46) });
            line.RowDefinitions.Add(new RowDefinition()); line.RowDefinitions.Add(new RowDefinition());
            line.Children.Add(At(SpeedText(PartName(part), 12.5, Look.Primary, FontWeights.SemiBold), 0, 0));
            var desc = SpeedText(c.Present ? PartDescription(part) : Loc.T($"样本不足（{c.Samples}/3）", $"Too few samples ({c.Samples}/3)"), 10.5, Look.Secondary);
            Grid.SetRow(desc, 1); Grid.SetColumnSpan(desc, 1); line.Children.Add(desc);
            if (c.Present)
            {
                var value = SpeedText(PartValue(c), 12.5, Look.Primary, FontWeights.SemiBold); value.TextAlignment = TextAlignment.Right; value.Margin = new Thickness(0, 0, 8, 0);
                line.Children.Add(At(value, 0, 1));
                line.Children.Add(At(PartMeter(c.Ratio!.Value), 0, 2));
                var sub = SpeedText(Math.Round(c.SubScore!.Value).ToString("N0", Invariant), 12.5, Look.Primary); sub.TextAlignment = TextAlignment.Right;
                line.Children.Add(At(sub, 0, 3));
            }
            stack.Children.Add(line);
        }
        return stack;
    }

    // The component's ratio to its reference on a log scale (0.05x to 20x), with a tick at 1x.
    private FrameworkElement PartMeter(double ratio)
    {
        var grid = new Grid { Height = 6, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
        var fraction = Math.Clamp((Math.Log(ratio) - Math.Log(0.05)) / (Math.Log(20) - Math.Log(0.05)), 0, 1);
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, fraction), GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, 1 - fraction), GridUnitType.Star) });
        var track = new Border { Background = UI.Brush(Look.Fill), CornerRadius = new CornerRadius(3) };
        Grid.SetColumnSpan(track, 2);
        grid.Children.Add(track);
        grid.Children.Add(new Border { Background = UI.Brush("#8B9CE0"), CornerRadius = new CornerRadius(3) });
        var tick = new Border { Width = 1, Background = UI.Brush(Look.Secondary), HorizontalAlignment = HorizontalAlignment.Center, Height = 8 };
        Grid.SetColumnSpan(tick, 2);
        grid.Children.Add(tick);
        return grid;
    }
}
