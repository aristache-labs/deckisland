using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DeckIsland.Core;
using DeckIsland.Core.AgentSpeed;

namespace DeckIsland;

// The Agent Speed page, after agent-speed's dashboard (DESIGN 4): the live speed on a big orb, the last minutes as a chart, the
// sources with their quotas, the agents at work, and today's totals. Built once per look and size; a timer refreshes the figures
// in place each second while the page shows. It counts every source and draws in the first orb's style and unit.
public partial class MainWindow
{
    private readonly DispatcherTimer _speedPageTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly SpeedTierTracker _speedPageTiers = new();
    private (int Generation, string Language, int Width, int Height, SpeedStyle Style, SpeedUnit Unit, int Span) _speedPageLook;
    private SpeedOrb? _speedPageOrb;
    private TextBlock? _speedPageValue, _speedPageUnit, _speedPageTitle, _speedPageCounts, _speedPageAxis;
    private SpeedChart? _speedPageChart;
    private StackPanel? _speedPageSources, _speedPageAgents;
    private Grid? _speedPageToday;
    private bool _speedPageHooked;

    private void AgentSpeedPage_Click(object sender, RoutedEventArgs e) => SelectPage(DeckPage.AgentSpeed);

    private void StopSpeedPage() => _speedPageTimer.Stop();

    private SpeedOrbDef SpeedPageDef => Settings.SpeedOrbs.FirstOrDefault() ?? new SpeedOrbDef();

    private void RenderAgentSpeed()
    {
        RefreshStatus();
        UsageContent.Visibility = MusicContent.Visibility = MonitorContent.Visibility = ShelfContent.Visibility = DevicesContent.Visibility = WeatherContent.Visibility =
            NotificationsContent.Visibility = CallsContent.Visibility = ScratchpadContent.Visibility = TerminalContent.Visibility = ConverterContent.Visibility =
            ColourContent.Visibility = CaptureContent.Visibility = VaultContent.Visibility = ScreenTimeContent.Visibility = CalendarContent.Visibility =
            ModulesContent.Visibility = WidgetsContent.Visibility = Visibility.Collapsed;
        ModelToolbar.Visibility = ApplicationPages.Visibility = Visibility.Collapsed;
        if (!double.IsFinite(ContentCanvas.Height)) return;
        var header = PanelHeader.For(32, 18);
        if (Settings.UsagePage) header = header.WithControlsOf(CachedUsageHeader());
        ApplyHeader(header with { Row = Math.Max(header.Row, header.Height) });
        AgentSpeedContent.Margin = new Thickness(header.Side, 0, header.Side, Math.Max(12, header.Side - 4));
        _app.EnsureSpeedWatcher();
        if (!_speedPageHooked) { _speedPageTimer.Tick += (_, _) => RefreshSpeedPage(); _speedPageHooked = true; }
        var def = SpeedPageDef;
        var look = (Look.Generation, Loc.Language, (int)ContentCanvas.Width, (int)ContentCanvas.Height, def.Style, def.Unit, Settings.AgentSpeedSpan);
        if (_speedPageLook != look || AgentSpeedContent.Children.Count == 0)
        {
            _speedPageLook = look;
            AgentSpeedContent.Children.Clear();
            BuildSpeedPage(def);
        }
        RefreshSpeedPage();
        if (_expanded) _speedPageTimer.Start();
    }

    private TextBlock SpeedText(string text, double size, string colour, FontWeight? weight = null) => new()
    {
        Text = text, FontSize = size, Foreground = UI.Brush(colour), FontWeight = weight ?? FontWeights.Normal,
        FontFamily = Fonts.Face(UiFontRole.Panel).FontFamily, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center
    };

    private void BuildSpeedPage(SpeedOrbDef def)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(250) });

        // The big orb with the value, its unit and the speed title, and how many agents generate or wait on tools.
        _speedPageOrb = new SpeedOrb { Side = 118, OrbStyle = def.Style, Intensity = Settings.SpeedIntensity, Animate = Settings.Animations, HorizontalAlignment = HorizontalAlignment.Center };
        _speedPageValue = SpeedText("0", 30, Look.Primary, FontWeights.SemiBold);
        _speedPageUnit = SpeedText("tok/s", 12, Look.Secondary);
        _speedPageTitle = SpeedText(SpeedHeat.Titles[0], 11, Look.Secondary, FontWeights.SemiBold);
        _speedPageCounts = SpeedText("", 11, Look.Secondary);
        foreach (var t in new[] { _speedPageValue, _speedPageUnit, _speedPageTitle, _speedPageCounts }) t.HorizontalAlignment = HorizontalAlignment.Center;
        var valueLine = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 8, 0, 0), Children = { _speedPageValue, _speedPageUnit } };
        _speedPageUnit.Margin = new Thickness(4, 10, 0, 0);
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { _speedPageOrb, valueLine, _speedPageTitle, _speedPageCounts } };
        Grid.SetColumn(left, 0);
        grid.Children.Add(left);

        // The live chart with its 1m / 2m / 5m switch.
        var spans = Segmented(new[] { 60, 120, 300 }.Select(sec => new SegmentItem(sec / 60 + "m", sec / 60 + " min", Settings.AgentSpeedSpan == sec, () =>
        {
            Settings.AgentSpeedSpan = sec; _app.QueueSave();
            RenderAgentSpeed();
        })).ToList(), 11, 20, 8, centerText: true, glide: "speedSpan");
        spans.HorizontalAlignment = HorizontalAlignment.Right;
        var liveHead = new Grid { Margin = new Thickness(0, 0, 0, 6), Children = { SpeedText(Loc.T("实时", "Live"), 14, Look.Primary, FontWeights.SemiBold), spans } };
        _speedPageAxis = SpeedText("", 10, Look.Secondary);
        _speedPageChart = new SpeedChart { Span = Settings.AgentSpeedSpan, Track = UI.Brush(Look.Secondary) };
        var chart = new Grid { Children = { _speedPageChart, _speedPageAxis } };
        _speedPageAxis.VerticalAlignment = VerticalAlignment.Top; _speedPageAxis.Margin = new Thickness(2, 0, 0, 0);
        var middle = new DockPanel { Margin = new Thickness(18, 4, 18, 0) };
        DockPanel.SetDock(liveHead, System.Windows.Controls.Dock.Top);
        middle.Children.Add(liveHead); middle.Children.Add(chart);
        Grid.SetColumn(middle, 1);
        grid.Children.Add(middle);

        // Sources, agents and today, scrolling when the page is short.
        _speedPageSources = new StackPanel();
        _speedPageAgents = new StackPanel();
        _speedPageToday = new Grid();
        for (var i = 0; i < 2; i++) _speedPageToday.ColumnDefinitions.Add(new ColumnDefinition());
        var right = new StackPanel
        {
            Children =
            {
                SpeedText(Loc.T("来源", "Sources"), 14, Look.Primary, FontWeights.SemiBold), _speedPageSources,
                Spaced(SpeedText(Loc.T("智能体", "Agents"), 14, Look.Primary, FontWeights.SemiBold)), _speedPageAgents,
                Spaced(SpeedText(Loc.T("今天", "Today"), 14, Look.Primary, FontWeights.SemiBold)), _speedPageToday
            }
        };
        var scroll = new ScrollViewer { Content = right, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetColumn(scroll, 2);
        grid.Children.Add(scroll);
        AgentSpeedContent.Children.Add(grid);
    }

    private static FrameworkElement Spaced(FrameworkElement element) { element.Margin = new Thickness(0, 12, 0, 0); return element; }

    private void RefreshSpeedPage()
    {
        if (CurrentPage != DeckPage.AgentSpeed || !_expanded) { _speedPageTimer.Stop(); return; }
        if (_speedPageOrb is null) return;
        var def = SpeedPageDef;
        var s = _app.Speed.Snapshot(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), new DateTimeOffset(DateTime.Today).ToUnixTimeMilliseconds(), null, "page");
        var redline = Settings.SpeedRedline;
        var tier = _speedPageTiers.Update(s.Live, redline, Environment.TickCount64);
        _speedPageOrb.Set(s.Live, redline, tier);
        var cost = def.Unit == SpeedUnit.Cost;
        var (rate, symbol) = _app.SpeedMoney(s.CostPerSecondUsd, Shared.ConverterBaseCurrency);
        _speedPageValue!.Text = cost ? (s.CostKnownShare < 0.995 && rate > 0 ? "≥" : "") + SpeedFormat.Money(rate) : SpeedFormat.Tokens(s.Live);
        _speedPageUnit!.Text = cost ? symbol + "/s" : "tok/s";
        _speedPageTitle!.Text = SpeedHeat.Title(s.Live, redline);
        _speedPageTitle.Foreground = new SolidColorBrush(SpeedOrb.HeatColor(SpeedHeat.Heat(s.Live, redline)));
        _speedPageCounts!.Text = Loc.T($"{s.Generating} 个生成中 · {s.InTools} 个在用工具", $"{s.Generating} generating · {s.InTools} in tools");

        var span = Settings.AgentSpeedSpan;
        var shown = s.Buckets.Skip(Math.Max(0, s.Buckets.Count - span)).ToList();
        _speedPageChart!.Set(shown, s.TodayPeak, SpeedOrb.HeatColor(SpeedHeat.Heat(s.Live, redline)));
        _speedPageAxis!.Text = SpeedFormat.Tokens(_speedPageChart.Top);

        FillSpeedSources(s);
        FillSpeedAgents(s);
        FillSpeedToday(s);
    }

    private static readonly (string Id, string Name, string Colour)[] SpeedSourceRows =
        [(SpeedSources.Codex, "Codex", "#34D399"), (SpeedSources.ClaudeCode, "Claude Code", "#FB923C"), (SpeedSources.ClaudeDesktop, "Claude Desktop", "#A78BFA")];

    private void FillSpeedSources(SpeedSnapshot s)
    {
        _speedPageSources!.Children.Clear();
        foreach (var (id, name, colour) in SpeedSourceRows)
        {
            if (!s.TodayBySource.TryGetValue(id, out var totals) && s.LiveBySource.GetValueOrDefault(id) <= 0) continue;
            var dot = new System.Windows.Shapes.Ellipse { Width = 7, Height = 7, Fill = UI.Brush(colour), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            var (money, symbol) = _app.SpeedMoney(s.TodayCostBySource.GetValueOrDefault(id), Shared.ConverterBaseCurrency);
            var detail = SpeedText(SpeedFormat.Tokens(totals?.Output ?? 0) + " · " + symbol + money.ToString("0.00", CultureInfo.InvariantCulture), 11, Look.Secondary);
            var live = SpeedText(SpeedFormat.Tokens(s.LiveBySource.GetValueOrDefault(id)) + " tok/s", 11, Look.Secondary);
            live.HorizontalAlignment = HorizontalAlignment.Right;
            var line = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            DockPanel.SetDock(dot, System.Windows.Controls.Dock.Left); DockPanel.SetDock(live, System.Windows.Controls.Dock.Right);
            line.Children.Add(dot); line.Children.Add(live);
            line.Children.Add(new StackPanel { Children = { SpeedText(name, 12, Look.Primary), detail } });
            _speedPageSources.Children.Add(line);
            // The source's quota windows, read where the AI usage page reads them (Codex's rate limits, Claude's plan usage).
            var provider = id == SpeedSources.Codex ? ProviderId.Codex : ProviderId.Claude;
            foreach (var quota in Snapshots.FirstOrDefault(p => p.Id == provider)?.Quotas.Take(2) ?? [])
                _speedPageSources.Children.Add(QuotaBar(quota, colour));
        }
        if (_speedPageSources.Children.Count == 0) _speedPageSources.Children.Add(Spaced(SpeedText(Loc.T("今天还没有记录", "Nothing recorded today"), 11, Look.Secondary)));
    }

    private FrameworkElement QuotaBar(Quota quota, string colour)
    {
        var used = Math.Clamp(quota.UsedPercent, 0, 100);
        var bar = new Grid { Height = 4, Margin = new Thickness(8, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, used), GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, 100 - used), GridUnitType.Star) });
        var fill = new Border { Background = UI.Brush(colour), CornerRadius = new CornerRadius(2) };
        var track = new Border { Background = UI.Brush(Look.Fill), CornerRadius = new CornerRadius(2) };
        Grid.SetColumnSpan(track, 2);
        bar.Children.Add(track); bar.Children.Add(fill);
        var label = SpeedText(quota.Label, 10, Look.Secondary); label.Width = 22;
        var value = SpeedText(Math.Round(used) + "%", 10, Look.Secondary); value.Width = 30; value.TextAlignment = TextAlignment.Right;
        var line = new DockPanel { Margin = new Thickness(15, 3, 0, 0) };
        DockPanel.SetDock(label, System.Windows.Controls.Dock.Left); DockPanel.SetDock(value, System.Windows.Controls.Dock.Right);
        line.Children.Add(label); line.Children.Add(value); line.Children.Add(bar);
        return line;
    }

    private void FillSpeedAgents(SpeedSnapshot s)
    {
        _speedPageAgents!.Children.Clear();
        foreach (var agent in s.Agents.OrderBy(a => a.Phase).Take(6))
        {
            var name = SpeedSourceRows.FirstOrDefault(r => r.Id == agent.Source);
            var phase = agent.Phase == SpeedPhase.Generating ? Loc.T("生成中", "generating") : Loc.T("工具", "tools");
            var line = SpeedText((agent.Project.Length > 0 ? agent.Project : name.Name ?? agent.Source) + " · " + phase, 11, Look.Secondary);
            line.Margin = new Thickness(0, 5, 0, 0);
            _speedPageAgents.Children.Add(line);
        }
        if (_speedPageAgents.Children.Count == 0)
            _speedPageAgents.Children.Add(Spaced(SpeedText(Loc.T("现在没有智能体在工作", "No agents are working right now"), 11, Look.Secondary)));
    }

    private void FillSpeedToday(SpeedSnapshot s)
    {
        var today = _speedPageToday!;
        today.Children.Clear(); today.RowDefinitions.Clear();
        var (money, symbol) = _app.SpeedMoney(s.TodayCostUsd, Shared.ConverterBaseCurrency);
        var peakAt = s.TodayPeakAtMs > 0 ? " · " + DateTimeOffset.FromUnixTimeMilliseconds(s.TodayPeakAtMs).LocalDateTime.ToString("t", CultureInfo.CurrentUICulture) : "";
        (string Label, string Value)[] cells =
        [
            (Loc.T("输出", "Output"), SpeedFormat.Tokens(s.Today.Output)),
            (Loc.T("输入（含缓存）", "Input (incl. cache)"), SpeedFormat.Tokens(s.Today.Input)),
            (Loc.T("请求", "Requests"), s.Today.Requests.ToString(CultureInfo.InvariantCulture)),
            (Loc.T("平均速度", "Average speed"), Math.Round(s.AverageSpeed) + " tok/s"),
            (Loc.T("今天的峰值", "Today's peak"), Math.Round(s.TodayPeak) + " tok/s" + peakAt),
            (Loc.T("今天的费用（API 等价）", "Today's cost (API-equivalent)"), symbol + money.ToString("0.00", CultureInfo.InvariantCulture))
        ];
        for (var i = 0; i < cells.Length; i++)
        {
            if (i % 2 == 0) today.RowDefinitions.Add(new RowDefinition());
            var cell = new StackPanel { Margin = new Thickness(0, 6, 8, 0), Children = { SpeedText(cells[i].Label, 10, Look.Secondary), SpeedText(cells[i].Value, 14, Look.Primary, FontWeights.SemiBold) } };
            Grid.SetRow(cell, i / 2); Grid.SetColumn(cell, i % 2);
            today.Children.Add(cell);
        }
    }
}

// The live chart: one-second buckets as an area, the measured part solid and the estimated part at 45 % on top of it, and a
// dashed line at today's peak when it falls within the scale (DESIGN 4, Live).
internal sealed class SpeedChart : FrameworkElement
{
    private IReadOnlyList<SpeedBucket> _buckets = [];
    private double _peak;
    private Color _colour = SpeedOrb.HeatColor(0);
    public int Span { get; set; } = 120;
    public Brush Track { get; set; } = Brushes.Gray;
    // The value at the top of the chart: the highest second shown, or today's peak when close, never under 10 tok/s.
    public double Top { get; private set; } = 10;

    public void Set(IReadOnlyList<SpeedBucket> buckets, double peak, Color colour)
    {
        _buckets = buckets; _peak = peak; _colour = colour;
        var highest = buckets.Count == 0 ? 0 : buckets.Max(b => b.Measured + b.Estimated);
        Top = Math.Max(10, Math.Max(highest, peak <= highest * 1.6 ? peak : 0) * 1.1);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 0 || h <= 0) return;
        var baseLine = new Pen(Track, 1) { DashStyle = null }; baseLine.Freeze();
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)), 1), new Point(0, h - 0.5), new Point(w, h - 0.5));
        if (_buckets.Count < 2) return;
        Geometry Area(Func<SpeedBucket, double> value)
        {
            var geometry = new StreamGeometry();
            using (var g = geometry.Open())
            {
                g.BeginFigure(new Point(0, h), true, true);
                for (var i = 0; i < _buckets.Count; i++)
                    g.LineTo(new Point(w * i / (_buckets.Count - 1), h - Math.Min(1, value(_buckets[i]) / Top) * (h - 14)), true, true);
                g.LineTo(new Point(w, h), true, false);
            }
            geometry.Freeze();
            return geometry;
        }
        var estimated = new LinearGradientBrush(Color.FromArgb(115, _colour.R, _colour.G, _colour.B), Color.FromArgb(10, _colour.R, _colour.G, _colour.B), 90); estimated.Freeze();
        var measured = new LinearGradientBrush(Color.FromArgb(200, _colour.R, _colour.G, _colour.B), Color.FromArgb(25, _colour.R, _colour.G, _colour.B), 90); measured.Freeze();
        var edge = new Pen(new SolidColorBrush(_colour), 1.4); edge.Freeze();
        dc.DrawGeometry(estimated, null, Area(b => b.Measured + b.Estimated));
        dc.DrawGeometry(measured, edge, Area(b => b.Measured));
        if (_peak > 0 && _peak <= Top)
        {
            var y = h - _peak / Top * (h - 14);
            var dash = new Pen(new SolidColorBrush(Color.FromArgb(140, 0xFA, 0xCC, 0x15)), 1) { DashStyle = new DashStyle([4, 4], 0) }; dash.Freeze();
            dc.DrawLine(dash, new Point(0, y), new Point(w, y));
        }
    }
}
