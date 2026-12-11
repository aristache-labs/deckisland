using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using DeckIsland.Core;
using DeckIsland.Core.AgentSpeed;
using DockSide = System.Windows.Controls.Dock;

namespace DeckIsland;

// The Agent Speed page, after agent-speed's dashboard (DESIGN 4) laid out across instead of down, in three columns and two rows:
//   orb (value, unit and title inside) | Today        | Sources
//   live chart, over both columns       |              | Agents
// Built once per look and size; a timer refreshes the figures in place each second while the page shows. It counts every source
// and draws in the first orb's style and unit.
public partial class MainWindow
{
    private readonly DispatcherTimer _speedPageTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly SpeedTierTracker _speedPageTiers = new();
    private (int Generation, string Language, int Width, int Height, SpeedStyle Style, SpeedUnit Unit, int Span) _speedPageLook;
    private SpeedOrb? _speedPageOrb;
    private TextBlock? _speedPageCounts, _speedPageAxis, _speedPageEstimating;
    private readonly List<FrameworkElement> _speedPagePreviews = [];
    private TextBlock? _speedPageUnit;
    private StackPanel? _speedPagePills;
    private int _speedPageDemoStep;
    private readonly Dictionary<string, (long At, double Usd)> _speedWindowCost = [];
    private SpeedChart? _speedPageChart;
    private StackPanel? _speedPageSources, _speedPageAgents;
    private Grid? _speedPageToday;
    private bool _speedPageHooked;

    private static (string Id, string Name, string Colour)[] SpeedSourceRows => SpeedSources.Catalog;

    // The AI usage page provider that holds a source's quota windows; null for a source with none.
    private static ProviderId? SpeedQuotaProvider(string id) => id switch
    {
        SpeedSources.Codex => ProviderId.Codex, SpeedSources.ClaudeCode or SpeedSources.ClaudeDesktop => ProviderId.Claude,
        // The vendors whose usage the AI usage page already reads; Gemini CLI and OpenCode show no quota.
        SpeedSources.Antigravity => ProviderId.Antigravity, SpeedSources.Kimi => ProviderId.Kimi, SpeedSources.GrokBuild => ProviderId.GrokBot, _ => null
    };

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
        var look = (Look.Generation, Loc.Language, (int)ContentCanvas.Width, (int)ContentCanvas.Height, def.Style, Shared.SpeedUnit, Settings.AgentSpeedSpan);
        if (_speedPageLook != look || AgentSpeedContent.Children.Count == 0)
        {
            _speedPageLook = look;
            AgentSpeedContent.Children.Clear();
            BuildSpeedPage(def);
        }
        RefreshSpeedPage();
        _speedPageTimer.Start();
    }

    private TextBlock SpeedText(string text, double size, string colour, FontWeight? weight = null) => new()
    {
        Text = text, FontSize = size, Foreground = UI.Brush(colour), FontWeight = weight ?? FontWeights.Normal,
        FontFamily = Fonts.Face(UiFontRole.Panel).FontFamily, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center
    };

    private static T At<T>(T element, int row, int column, int columnSpan = 1) where T : UIElement
    {
        Grid.SetRow(element, row); Grid.SetColumn(element, column); Grid.SetColumnSpan(element, columnSpan);
        return element;
    }

    private Border Rule(bool across) => across
        ? new Border { Height = 1, Background = UI.Brush(Look.Fill), Margin = new Thickness(0, 8, 0, 8) }
        : new Border { Width = 1, Background = UI.Brush(Look.Fill), Margin = new Thickness(14, 0, 14, 0) };

    // "Previewing…" after a section's title, shown only while the demo runs.
    private FrameworkElement PreviewTag()
    {
        var tag = SpeedText(Loc.T("预览中…", "Previewing…"), 10, Look.Secondary);
        tag.Margin = new Thickness(8, 2, 0, 0); tag.Visibility = Visibility.Collapsed;
        _speedPagePreviews.Add(tag);
        return tag;
    }

    private FrameworkElement TitleWithTag(string title)
        => new StackPanel { Orientation = Orientation.Horizontal, Children = { SpeedText(title, 14, Look.Primary, FontWeights.SemiBold), PreviewTag() } };

    private void BuildSpeedPage(SpeedOrbDef def)
    {
        // The rows kept between readings belong to the page being replaced; the new page builds its own.
        _speedHosts.Clear();
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MinWidth = 270 });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var height = Math.Max(240, ContentCanvas.Height);

        // Row 1, column 1: the orb with its value in the middle (the idle label while nothing runs) and its unit at the bottom, a
        // click on which swaps tokens for money; under it the agents at work, and the day's peak and cost.
        var side = Math.Clamp(Math.Round(height * 0.37), 96, 124);
        _speedPageOrb = new SpeedOrb { Side = side, AuraReach = 0.66, OrbStyle = def.Style, Intensity = Settings.SpeedIntensity, Animate = Settings.Animations, HorizontalAlignment = HorizontalAlignment.Center };
        _speedPageUnit = SpeedText("tok/s", 12.5, Look.Secondary, FontWeights.SemiBold);
        _speedPageUnit.HorizontalAlignment = HorizontalAlignment.Center; _speedPageUnit.VerticalAlignment = VerticalAlignment.Bottom;
        _speedPageUnit.Margin = new Thickness(0, 0, 0, side * 0.07); _speedPageUnit.Cursor = System.Windows.Input.Cursors.Hand; _speedPageUnit.Background = Brushes.Transparent;
        _speedPageUnit.ToolTip = Loc.T("点击切换 token/秒 与 费用/秒", "Click to switch between tokens and cost per second");
        _speedPageUnit.MouseLeftButtonUp += (_, _) =>
        {
            Shared.SpeedUnit = Shared.SpeedUnit == SpeedUnit.Tokens ? SpeedUnit.Cost : SpeedUnit.Tokens;
            _app.QueueSave();
            RenderAgentSpeed();
        };
        var orbHost = new Grid { Width = side, Height = side, HorizontalAlignment = HorizontalAlignment.Center, Children = { _speedPageOrb, _speedPageUnit } };
        _speedPageCounts = SpeedText("", 11, Look.Secondary);
        _speedPageCounts.HorizontalAlignment = HorizontalAlignment.Center; _speedPageCounts.VerticalAlignment = VerticalAlignment.Bottom; _speedPageCounts.Margin = new Thickness(0, 0, 36, 2);
        _speedPagePreviews.Clear();
        grid.Children.Add(At(new StackPanel { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 8, 0), Children = { orbHost, new Border { Height = 22 } } }, 0, 0));
        grid.Children.Add(At(_speedPageCounts, 0, 1));
        // Row 2, under the orb and today: the peak and the cost side by side.
        _speedPagePills = new StackPanel();
        grid.Children.Add(At(_speedPagePills, 1, 0, 2));

        // Row 1, column 2: today's totals, level with the Sources title.
        _speedPageToday = new Grid();
        var todayHead = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
        var history = SpeedText("⟲ " + Loc.T("历史", "History"), 11, Look.Secondary);
        history.ToolTip = Loc.T("打开使用历史", "Open Usage History"); history.Cursor = System.Windows.Input.Cursors.Hand; history.Background = Brushes.Transparent;
        history.MouseLeftButtonUp += (_, _) => UsageHistoryWindow.Open(_app, null);
        DockPanel.SetDock(history, DockSide.Right);
        todayHead.Children.Add(history);
        todayHead.Children.Add(TitleWithTag(Loc.T("今天", "Today")));
        grid.Children.Add(At(new StackPanel { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(16, 0, 0, 0), Children = { todayHead, _speedPageToday } }, 0, 1));

        // Row 3, columns 1 and 2: the live chart, with its legend and 1m / 2m / 5m switch.
        var spans = Segmented(new[] { 60, 120, 300 }.Select(sec => new SegmentItem(sec / 60 + "m", sec / 60 + " min", Settings.AgentSpeedSpan == sec, () =>
        {
            Settings.AgentSpeedSpan = sec; _app.QueueSave();
            RenderAgentSpeed();
        })).ToList(), 11, 20, 8, centerText: true, glide: "speedSpan");
        _speedPageEstimating = SpeedText("┄ " + Loc.T("估算中", "Estimating"), 11, Look.Secondary);
        _speedPageEstimating.Margin = new Thickness(10, 0, 0, 0);
        var liveHead = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        DockPanel.SetDock(spans, DockSide.Right);
        liveHead.Children.Add(spans);
        liveHead.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Children = { SpeedText(Loc.T("实时", "Live"), 14, Look.Primary, FontWeights.SemiBold), PreviewTag(), _speedPageEstimating } });
        _speedPageAxis = SpeedText("", 10, Look.Secondary);
        _speedPageAxis.VerticalAlignment = VerticalAlignment.Top;
        _speedPageChart = new SpeedChart { Span = Settings.AgentSpeedSpan, Track = UI.Brush(Look.Outline), Label = UI.Brush(Look.Secondary), Bubble = UI.Brush(PanelTheme.Hex("popup")) };
        var live = new DockPanel();
        DockPanel.SetDock(liveHead, DockSide.Top);
        live.Children.Add(liveHead);
        live.Children.Add(new Grid { Children = { _speedPageChart, _speedPageAxis } });
        grid.Children.Add(At(Rule(true), 2, 0, 2));
        grid.Children.Add(At(live, 3, 0, 2));

        // Column 3 divider; column 4: sources over agents, each scrolling on its own.
        var divider = Rule(false);
        Grid.SetRowSpan(divider, 4);
        grid.Children.Add(At(divider, 0, 2));
        _speedPageSources = new StackPanel();
        _speedPageAgents = new StackPanel();
        ScrollViewer Scroll(FrameworkElement content) => new() { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var sources = new DockPanel();
        var sourcesHead = TitleWithTag(Loc.T("来源", "Sources"));
        DockPanel.SetDock(sourcesHead, DockSide.Top);
        sources.Children.Add(sourcesHead); sources.Children.Add(Scroll(_speedPageSources));
        // The list takes the height the two top rows get from the left side, and starts at none so it never makes them taller; it scrolls inside.
        var sourcesHost = new Border { Child = sources, Height = 0, VerticalAlignment = VerticalAlignment.Top };
        grid.LayoutUpdated += (_, _) =>
        {
            var height = grid.RowDefinitions[0].ActualHeight + grid.RowDefinitions[1].ActualHeight;
            if (Math.Abs(sourcesHost.Height - height) > 0.5) sourcesHost.Height = height;
        };
        Grid.SetRowSpan(sourcesHost, 2);
        grid.Children.Add(At(sourcesHost, 0, 3));
        grid.Children.Add(At(Rule(true), 2, 3));
        var agentsHead = AgentsHeader();
        var agents = new DockPanel();
        Grid.SetIsSharedSizeScope(agents, true);
        // The header scrolls with the rows, so a scroll bar narrows both alike and Perf and tok/s stay over their values.
        agents.Children.Add(Scroll(new StackPanel { Children = { agentsHead, _speedPageAgents } }));
        grid.Children.Add(At(agents, 3, 3));
        AgentSpeedContent.Children.Add(grid);
    }

    // Preview Effects on the page: while the demo runs the page shows a made-up session, so the orb, the chart, the sources and the
    // agents can be seen moving.
    private SpeedSnapshot? SpeedPageDemo(out double seconds)
    {
        seconds = 0;
        if (_speedDemoStart == 0) return null;
        seconds = (Environment.TickCount64 - _speedDemoStart) / 1000.0;
        if (seconds <= SpeedDemo.Seconds) return SpeedSnapshot.DemoFull(seconds, Settings.SpeedRedline);
        _speedDemoStart = 0;
        return null;
    }

    private void RefreshSpeedPage()
    {
        // The timer runs while this is the page the panel is on, even with the panel closed, so it is still counting when the panel
        // opens; a closed panel only skips the drawing.
        if (CurrentPage != DeckPage.AgentSpeed) { _speedPageTimer.Stop(); return; }
        if (!_expanded || _speedPageOrb is null) return;
        var demo = SpeedPageDemo(out var demoSeconds);
        var s = demo ?? _app.Speed.Snapshot(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), new DateTimeOffset(DateTime.Today).ToUnixTimeMilliseconds(), null, "page");
        _speedPageTimer.Interval = demo is null ? TimeSpan.FromSeconds(1) : TimeSpan.FromMilliseconds(250);
        foreach (var tag in _speedPagePreviews) tag.Visibility = demo is null ? Visibility.Collapsed : Visibility.Visible;
        var redline = Settings.SpeedRedline;
        var tier = _speedPageTiers.Update(s.Live, redline, Environment.TickCount64);
        if (demo is not null)
        {
            var step = (int)(demoSeconds / 1.5);
            if (step != _speedPageDemoStep && Settings.SpeedPulses && demoSeconds > 1) _speedPageOrb.Pulse(0.7);
            if (_speedPageDemoStep < 8 && step >= 8 && Settings.SpeedCelebratePeaks) _speedPageOrb.Peak();
            _speedPageDemoStep = step;
        }
        var cost = Shared.SpeedUnit == SpeedUnit.Cost;
        var (rate, symbol) = _app.SpeedMoney(s.CostPerSecondUsd, Shared.ConverterBaseCurrency);
        // Idle, the label stands where the value will be; the unit under it is the one to click.
        _speedPageOrb.Number = tier == SpeedTier.Idle ? Loc.T("休息\n中", "OFF\nDUTY")
            : cost ? (s.CostKnownShare < 0.995 && rate > 0 ? "≥" : "") + SpeedFormat.Money(rate) : SpeedFormat.Tokens(s.Live);
        _speedPageOrb.Unit = ""; _speedPageOrb.Title = "";
        _speedPageUnit!.Text = cost ? symbol + "/s" : "tok/s";
        // From boost the unit glows in the heat colour, as the value does; from overdrive it is brighter.
        var heat = SpeedHeat.Heat(s.Live, redline);
        if (Settings.SpeedIntensity != SpeedIntensity.Off && Settings.Animations && tier >= SpeedTier.Boost)
        {
            _speedPageUnit.Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = SpeedOrb.HeatColor(heat), BlurRadius = 6 + 6 * SpeedHeat.Overdrive(s.Live, redline), ShadowDepth = 0, Opacity = 0.55 + 0.4 * heat };
            _speedPageUnit.Foreground = UI.Brush(SpeedHeat.Overdrive(s.Live, redline) > 0 ? "#FFFFFF" : Look.Primary);
        }
        else { _speedPageUnit.Effect = null; _speedPageUnit.Foreground = UI.Brush(Look.Secondary); }
        _speedPageOrb.Set(s.Live, redline, tier);
        _speedPageOrb.InvalidateVisual();
        _speedPageCounts!.Text = Loc.T($"{s.Generating} 个生成中 · {s.InTools} 个在用工具", $"{s.Generating} generating · {s.InTools} in tools");
        var span = Settings.AgentSpeedSpan;
        // One series per source that the Sources list shows, in catalog order and that source's colour.
        var series = SpeedSourceRows
            .Where(r => s.TodayBySource.ContainsKey(r.Id) || s.LiveBySource.GetValueOrDefault(r.Id) > 0)
            .Select(r =>
            {
                var buckets = s.BucketsBySource.TryGetValue(r.Id, out var own) ? own : s.Buckets;
                return (r.Colour, Buckets: (IReadOnlyList<SpeedBucket>)buckets.Skip(Math.Max(0, buckets.Count - span)).ToList());
            }).ToList();
        if (series.Count == 0)
            series.Add((SpeedSources.Catalog[0].Colour, s.Buckets.Skip(Math.Max(0, s.Buckets.Count - span)).ToList()));
        _speedPageChart!.Set(series, s.TodayPeak, redline, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        _speedPageAxis!.Text = SpeedFormat.Tokens(_speedPageChart.Top);
        _speedPageEstimating!.Visibility = series.Any(x => x.Buckets.Any(b => b.Estimated > 0)) ? Visibility.Visible : Visibility.Hidden;

        FillSpeedSources(s, demo is not null);
        FillSpeedAgents(s);
        FillSpeedToday(s);
    }

    private string SpeedMoneyText(double usd)
    {
        var (money, symbol) = _app.SpeedMoney(usd, Shared.ConverterBaseCurrency);
        return App.SpeedAmount(money.ToString("0.00", CultureInfo.InvariantCulture), symbol);
    }

    private Ellipse SpeedDot(string colour, double size = 7) => new() { Width = size, Height = size, Fill = UI.Brush(colour), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };

    private void FillSpeedSources(SpeedSnapshot s, bool demo)
    {
        var rows = new List<UIElement>();
        foreach (var (id, name, colour) in SpeedSourceRows)
        {
            var hasToday = s.TodayBySource.TryGetValue(id, out var totals);
            var live = s.LiveBySource.GetValueOrDefault(id);
            if (!hasToday && live <= 0) continue;
            var rate = SpeedText(live >= 0.5 ? SpeedFormat.Tokens(live) + " tok/s" : "–", 11.5, live >= 0.5 ? Look.Primary : Look.Secondary, live >= 0.5 ? FontWeights.SemiBold : FontWeights.Normal);
            rate.TextAlignment = TextAlignment.Right; rate.HorizontalAlignment = HorizontalAlignment.Right;
            var output = SpeedText(SpeedFormat.Usage(totals?.Output ?? 0), 11, Look.Secondary);
            var title = new StackPanel { Orientation = Orientation.Horizontal, Children = { SpeedDot(colour), SpeedText(name, 12.5, Look.Primary) } };
            var block = SpeedSourceGrid();
            block.Margin = new Thickness(0, 15, 0, 0);
            block.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            block.Children.Add(At(title, 0, 0, 2)); block.Children.Add(At(output, 0, 2, 2)); block.Children.Add(At(rate, 0, 4));
            output.Margin = new Thickness(6, 0, 0, 0);
            // The source's quota windows, read where the AI usage page reads them (Codex's rate limits, Claude's plan usage).
            var provider = SpeedQuotaProvider(id) ?? ProviderId.Claude;
            var snapshot = SpeedQuotaProvider(id) is null ? null : Snapshots.FirstOrDefault(p => p.Id == provider);
            var quotas = !demo && Settings.SpeedQuotaHidden.Contains(id) ? [] : demo ? SpeedDemoQuotas(id) : SpeedPortQuotas(id) is { Count: > 0 } fromFiles ? fromFiles : snapshot?.Quotas ?? [];
            var tips = new List<FrameworkElement>();
            for (var i = 0; i < Math.Min(2, quotas.Count); i++)
            {
                block.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                foreach (var cell in QuotaCells(quotas[i], i, colour, provider, snapshot, demo, tips, id)) { Grid.SetRow(cell, i + 1); block.Children.Add(cell); }
            }
            // The source's live network rate, in the chosen unit and with or without its tools; per-agent rates are in the agent's card.
            if (_app.SpeedKind(id) is { } kind)
            {
                var readout = demo ? new TrafficReadout(TrafficReadoutState.Measured, "↓ 1.2 MB/s  ↑ 84 KB/s")
                    : SpeedTrafficReadout.For(_app.SpeedTrafficSnapshot, kind, Shared.SpeedTrafficIncludeTools, Shared.SpeedTrafficBits);
                var net = SpeedText(readout.Text, 10.5, readout.State == TrafficReadoutState.Measured ? Look.Secondary : Look.Tertiary);
                net.Margin = new Thickness(15, 2, 0, 0);
                block.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                block.Children.Add(At(net, block.RowDefinitions.Count - 1, 0, 5));
            }
            // The whole card, from its first line to its last, is the tooltip's area: it stays open as the pointer moves over it. The window
            // under the pointer: the first for its lines and the title, the second for the lower line.
            var host = SpeedHost("src:" + id, block, tips.Count == 0 ? null
                : h => tips[tips.Count > 1 && System.Windows.Input.Mouse.GetPosition(h).Y > h.ActualHeight * 0.66 ? 1 : 0]);
            // A click, Enter or Space opens Usage History filtered to the source; hosts live across readings, so this is wired once.
            if (!host.Focusable)
            {
                var sourceId = id;
                host.Focusable = true; host.Cursor = System.Windows.Input.Cursors.Hand;
                AutomationProperties.SetName(host, name);
                AutomationProperties.SetHelpText(host, Loc.T("显示用量历史", "Show usage history"));
                // A subtle highlight on hover or keyboard focus, as agent-speed's dashboard rows have.
                void Mark() => host.Background = host.IsMouseOver || host.IsKeyboardFocused ? UI.Brush(Look.Fill) : Brushes.Transparent;
                host.CornerRadius = new CornerRadius(Look.Corner(6));
                host.MouseEnter += (_, _) => Mark(); host.MouseLeave += (_, _) => Mark();
                host.GotKeyboardFocus += (_, _) => Mark(); host.LostKeyboardFocus += (_, _) => Mark();
                host.MouseLeftButtonUp += (_, e) => { UsageHistoryWindow.Open(_app, [sourceId]); e.Handled = true; };
                host.KeyDown += (_, e) =>
                {
                    if (e.Key is not (System.Windows.Input.Key.Enter or System.Windows.Input.Key.Space)) return;
                    UsageHistoryWindow.Open(_app, [sourceId]);
                    e.Handled = true;
                };
            }
            rows.Add(host);
        }
        if (rows.Count == 0) rows.Add(SpeedEmpty(Loc.T("今天还没有记录", "Nothing recorded today")));
        SetSpeedRows(_speedPageSources!, rows, "src:");
    }

    // The windows agent-speed's readers found in this computer's files (the 5-hour and the weekly one), in the page's own terms.
    // Claude Code and Claude Desktop share one plan: if one side has no windows yet, the other's stand in.
    private List<Quota> SpeedPortQuotas(string id)
    {
        var snapshot = _app.SpeedQuotaOf(id);
        if (snapshot is null || !snapshot.Windows.Any(w => w.Kind is global::AgentSpeed.Core.Quota.QuotaWindowKind.FiveHour or global::AgentSpeed.Core.Quota.QuotaWindowKind.SevenDay))
        {
            if (id == SpeedSources.ClaudeCode) snapshot = _app.SpeedQuotaOf(SpeedSources.ClaudeDesktop);
            else if (id == SpeedSources.ClaudeDesktop) snapshot = _app.SpeedQuotaOf(SpeedSources.ClaudeCode);
        }
        if (snapshot is null) return [];
        return [.. snapshot.Windows.Where(w => w.Kind is global::AgentSpeed.Core.Quota.QuotaWindowKind.FiveHour or global::AgentSpeed.Core.Quota.QuotaWindowKind.SevenDay)
            .OrderBy(w => w.Minutes ?? int.MaxValue)
            .Select(w => new Quota(w.Kind == global::AgentSpeed.Core.Quota.QuotaWindowKind.FiveHour ? "5h" : "7d", w.UsedPercent,
                w.ResetsAtMs is { } at ? DateTimeOffset.FromUnixTimeMilliseconds(at) : null, w.Minutes))];
    }

    private static List<Quota> SpeedDemoQuotas(string id) => id switch
    {
        SpeedSources.Codex => [new("5h", 12, DateTimeOffset.Now.AddHours(2), 300), new("7d", 20, DateTimeOffset.Now.AddDays(3), 10080)],
        SpeedSources.ClaudeCode or SpeedSources.ClaudeDesktop => [new("5h", 31, DateTimeOffset.Now.AddHours(4), 300), new("7d", 64, DateTimeOffset.Now.AddDays(2), 10080)],
        _ => []
    };

    // The API-equivalent cost of a provider's records in a quota window, in USD; worked out at most every 30 s.
    private double SpeedWindowCost(ProviderId provider, ProviderSnapshot? snapshot, DateTimeOffset from)
    {
        var key = provider + "|" + from.ToUnixTimeSeconds() / 60;
        if (_speedWindowCost.TryGetValue(key, out var cached) && Environment.TickCount64 - cached.At < 30_000) return cached.Usd;
        var usd = 0.0;
        foreach (var entry in snapshot?.Entries ?? [])
            if (entry.Time >= from && _app.Prices.Estimate(entry) is { } price) usd += (double)price;
        _speedWindowCost[key] = (Environment.TickCount64, usd);
        return usd;
    }

    private TextBlock SpeedEmpty(string text) { var t = SpeedText(text, 11, Look.Secondary); t.Margin = new Thickness(0, 8, 0, 0); return t; }

    // A quota window as agent-speed's dashboard shows it, in one tight line: 5h / 7d, a short bar, the used share, what the window
    // cost so far at API prices with what it would come to in full (≈), and when it resets.
    private IEnumerable<FrameworkElement> QuotaCells(Quota quota, int index, string colour, ProviderId provider, ProviderSnapshot? snapshot, bool demo, List<FrameworkElement> tips, string sourceId)
    {
        var used = Math.Clamp(quota.UsedPercent, 0, 100);
        var minutes = quota.Minutes ?? (index == 0 ? 300 : 10080);
        var label = minutes <= 360 ? "5h" : minutes >= 9000 ? "7d" : minutes >= 1440 ? minutes / 1440 + "d" : minutes / 60 + "h";
        var bar = new Grid { Height = 4, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Stretch };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, used), GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, 100 - used), GridUnitType.Star) });
        var track = new Border { Background = UI.Brush(Look.Fill), CornerRadius = new CornerRadius(2) };
        Grid.SetColumnSpan(track, 2);
        bar.Children.Add(track); bar.Children.Add(new Border { Background = UI.Brush(colour), CornerRadius = new CornerRadius(2) });
        var name = SpeedText(label, 10.5, Look.Secondary, FontWeights.SemiBold);
        name.Margin = new Thickness(15, 0, 0, 0); // under the source's name, past its dot
        var share = SpeedText(Math.Round(used) + "%", 10.5, Look.Primary, FontWeights.SemiBold); share.MinWidth = 28; share.TextAlignment = TextAlignment.Right;
        // The price beside the share: this window's cost so far, and ≈ what it comes to when the share is used up.
        var price = SpeedText("", 10.5, Look.Secondary); price.Margin = new Thickness(6, 0, 0, 0); price.TextWrapping = TextWrapping.NoWrap; price.TextTrimming = TextTrimming.None;
        var from = quota.ResetAt is { } resetAt ? resetAt - TimeSpan.FromMinutes(minutes) : DateTimeOffset.Now - TimeSpan.FromMinutes(minutes);
        var estimate = demo ? null : SpeedWindowEstimate(sourceId, minutes);
        var usd = demo ? used * (index == 0 ? 0.025 : 0.7) : estimate is { UsedMicroUsd: > 0 } ? estimate.UsedMicroUsd / 1e6 : SpeedWindowCost(provider, snapshot, from);
        if (estimate is { CapMicroUsd: { } cap })
        {
            var (spent, symbol) = _app.SpeedMoney(usd, Shared.ConverterBaseCurrency);
            price.Text = App.SpeedAmount(spent.ToString("0.00", CultureInfo.InvariantCulture), symbol) + " / ≈" + _app.SpeedMoney(cap / 1e6, Shared.ConverterBaseCurrency).Amount.ToString("0.00", CultureInfo.InvariantCulture);
        }
        else if (usd > 0)
        {
            var (spent, symbol) = _app.SpeedMoney(usd, Shared.ConverterBaseCurrency);
            price.Text = App.SpeedAmount(spent.ToString("0.00", CultureInfo.InvariantCulture), symbol);
            if (used >= 1) price.Text += " / ≈" + _app.SpeedMoney(usd * 100 / used, Shared.ConverterBaseCurrency).Amount.ToString("0.00", CultureInfo.InvariantCulture);
        }
        var reset = SpeedText(quota.ResetAt is { } at ? ResetText(at) : "", 10.5, Look.Secondary); reset.TextAlignment = TextAlignment.Right; reset.Margin = new Thickness(6, 0, 0, 0);
        foreach (var cell in new FrameworkElement[] { name, bar, share, price, reset }) cell.Margin = new Thickness(cell.Margin.Left, 3, cell.Margin.Right, 0);
        tips.Add(QuotaTip(quota, minutes, used, usd, snapshot, demo, estimate));
        return [At(name, 0, 0), At(bar, 0, 1), At(share, 0, 2), At(price, 0, 3), At(reset, 0, 4)];
    }

    // A money figure as agent-speed's quota tooltip writes it: in the display currency, with the dollars after it when they differ.
    private string QuotaMoney(double usd)
    {
        var shown = SpeedMoneyText(usd);
        return Shared.ConverterBaseCurrency == "USD" ? shown : shown + " ($" + usd.ToString("0.00", CultureInfo.InvariantCulture) + ")";
    }

    // A quota window's tooltip: when it resets and how far through it is, then what its used share cost at API prices here and what the
    // whole window would come to. The range is the cap the vendor's whole percent allows.
    // The estimate of the window of the source whose length is this, when its windows are read from this computer's files.
    private global::AgentSpeed.Core.Quota.Estimate.QuotaWindowEstimate? SpeedWindowEstimate(string sourceId, int minutes) =>
        _app.SpeedQuotaOf(sourceId) is { } snapshot && snapshot.Windows.FirstOrDefault(w => w.Minutes == minutes) is { } window ? _app.SpeedEstimateOf(sourceId, window) : null;

    private FrameworkElement QuotaTip(Quota quota, int minutes, double used, double usd, ProviderSnapshot? snapshot, bool demo, global::AgentSpeed.Core.Quota.Estimate.QuotaWindowEstimate? estimate = null)
    {
        var stack = new StackPanel { MaxWidth = 340 };
        TextBlock Line(string text, bool small = false)
        {
            var block = SpeedText(text, small ? 11.5 : 13, small ? Look.Secondary : Look.Primary);
            block.TextWrapping = TextWrapping.Wrap; block.TextTrimming = TextTrimming.None; block.Margin = new Thickness(0, small ? 0 : 1, 0, 1);
            return block;
        }
        if (quota.ResetAt is { } at && at > DateTimeOffset.Now)
        {
            var left = at - DateTimeOffset.Now;
            var minutesLeft = (int)Math.Ceiling(left.TotalMinutes);
            stack.Children.Add(Line(Loc.T("重置于 ", "resets in ") + (minutesLeft >= 60 ? $"{minutesLeft / 60} h " : "") + $"{minutesLeft % 60} min"));
            if (!demo && snapshot?.QuotaTime is { } updated) stack.Children.Add(Line(Loc.T("更新于 ", "Updated ") + updated.LocalDateTime.ToString("t", CultureInfo.CurrentUICulture)));
            stack.Children.Add(Line(Loc.T($"窗口已过去 {Math.Clamp(Math.Round(100 * (1 - left.TotalMinutes / minutes)), 0, 100)}%", $"{Math.Clamp(Math.Round(100 * (1 - left.TotalMinutes / minutes)), 0, 100)}% of the window has passed")));
        }
        // The estimate of agent-speed (QUOTAS 10) when it has one; otherwise what this computer's records come to and the cap the vendor's whole percent allows.
        if (estimate is { UsedMicroUsd: > 0 } || usd > 0)
        {
            if (stack.Children.Count > 0) stack.Children.Add(new Border { Height = 1, Background = UI.Brush(Look.Hairline), Margin = new Thickness(0, 8, 0, 8) });
            var spent = estimate is { UsedMicroUsd: > 0 } ? estimate.UsedMicroUsd / 1_000_000.0 : usd;
            stack.Children.Add(Line(Loc.T($"在这台电脑上已用 {QuotaMoney(spent)}", $"{QuotaMoney(spent)} used on this computer")));
            if (estimate is { CapMicroUsd: { } capMicro, LowMicroUsd: { } low, HighMicroUsd: { } high })
                stack.Children.Add(Line(Loc.T($"上限约 {QuotaMoney(capMicro / 1e6)}（范围 {SpeedMoneyText(low / 1e6)}–{SpeedMoneyText(high / 1e6)}）",
                    $"Cap about {QuotaMoney(capMicro / 1e6)} (range {SpeedMoneyText(low / 1e6)}–{SpeedMoneyText(high / 1e6)})")));
            else if (estimate is { HasAtLeast: true, LowMicroUsd: { } atLeast })
                stack.Children.Add(Line(Loc.T($"上限至少 {QuotaMoney(atLeast / 1e6)}", $"Cap at least {QuotaMoney(atLeast / 1e6)}")));
            else if (used >= 1)
            {
                var cap = usd * 100 / used;
                stack.Children.Add(Line(Loc.T($"上限约 {QuotaMoney(cap)}（范围 {SpeedMoneyText(usd * 100 / (used + 0.5))}–{SpeedMoneyText(usd * 100 / Math.Max(0.5, used - 0.5))}）",
                    $"Cap about {QuotaMoney(cap)} (range {SpeedMoneyText(usd * 100 / (used + 0.5))}–{SpeedMoneyText(usd * 100 / Math.Max(0.5, used - 0.5))})")));
            }
            if (estimate is { AccountUsedMicroUsd: { } account })
                stack.Children.Add(Line(Loc.T($"整个账号约已用 {QuotaMoney(account / 1e6)}", $"About {QuotaMoney(account / 1e6)} used by the whole account")));
            if (estimate is { Coverage: { } coverage, Confidence: not global::AgentSpeed.Core.Quota.Estimate.EstimateConfidence.None })
                stack.Children.Add(Line(Loc.T($"这台电脑看到了该窗口 {Math.Round(coverage * 100)}% 的用量", $"This computer saw {Math.Round(coverage * 100)}% of this window's usage")));
            if (estimate is { Confidence: not global::AgentSpeed.Core.Quota.Estimate.EstimateConfidence.None, Windows: > 0 } confident)
            {
                var level = confident.Confidence switch
                {
                    global::AgentSpeed.Core.Quota.Estimate.EstimateConfidence.High => Loc.T("高", "High"),
                    global::AgentSpeed.Core.Quota.Estimate.EstimateConfidence.Medium => Loc.T("中", "Medium"),
                    _ => Loc.T("低", "Low")
                };
                stack.Children.Add(Line(Loc.T($"{level}可信度 · 基于 {confident.Windows} 个窗口", $"{level} confidence · Based on {confident.Windows} window{(confident.Windows == 1 ? "" : "s")}")));
            }
            var note = Line(Loc.T("按 API 等价美元，由厂商给出的百分比和这里测得的用量估算；不是厂商公布的数字。", "Estimated in API-equivalent US dollars from the vendor's percent and the usage measured here; not a number the vendor publishes."), true);
            note.Margin = new Thickness(0, 8, 0, 0); note.Foreground = UI.Brush(Look.Tertiary);
            stack.Children.Add(note);
        }
        return new Border
        {
            Child = stack, Padding = new Thickness(14, 10, 14, 10), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1),
            Background = new SolidColorBrush(OpaquePopup()), BorderBrush = UI.Brush(PanelTheme.Hex("popupBorder"))
        };
    }

    // The columns every source shares: the window's name, its bar, the share, the price, a gap, and the resets and rates at the right.
    private static Grid SpeedSourceGrid()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(37) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(112) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        return grid;
    }

    // Within a day: the hours or minutes left; later: the weekday.
    private static string ResetText(DateTimeOffset at)
    {
        var left = at - DateTimeOffset.Now;
        if (left <= TimeSpan.Zero) return "";
        if (left < TimeSpan.FromHours(1)) return Math.Ceiling(left.TotalMinutes) + "m";
        if (left < TimeSpan.FromDays(1)) return Math.Round(left.TotalHours) + "h";
        return at.LocalDateTime.ToString("ddd", CultureInfo.CurrentUICulture);
    }

    private void FillSpeedToday(SpeedSnapshot s)
    {
        var today = _speedPageToday!;
        today.Children.Clear(); today.RowDefinitions.Clear(); today.ColumnDefinitions.Clear();
        today.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); today.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        (string Label, string Value)[] cells =
        [
            (Loc.T("输出", "Output"), SpeedFormat.Usage(s.Today.Output)),
            (Loc.T("输入（含缓存）", "Input (incl. cache)"), SpeedFormat.Usage(s.Today.Input)),
            (Loc.T("请求", "Requests"), s.Today.Requests.ToString("N0", CultureInfo.CurrentUICulture)),
            (Loc.T("平均速度", "Average speed"), Math.Round(s.AverageSpeed) + " tok/s")
        ];
        for (var i = 0; i < cells.Length; i++)
        {
            if (i % 2 == 0) today.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var cell = new StackPanel { Margin = new Thickness(0, 2, 38, 6), Children = { SpeedText(cells[i].Label, 11, Look.Secondary), SpeedText(cells[i].Value, 17, Look.Primary, FontWeights.SemiBold) } };
            if (i < 2) cell.ToolTip = (i == 0 ? s.Today.Output : s.Today.Input).ToString("N0", CultureInfo.CurrentCulture);
            today.Children.Add(At(cell, i / 2, i % 2));
        }
        // The day's peak with its time, and its cost at API prices with an info button that says what the cost is, under the orb.
        var peakAt = s.TodayPeakAtMs > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(s.TodayPeakAtMs).LocalDateTime.ToString("t", CultureInfo.CurrentUICulture) : "";
        // The boxes stand still while the pointer is on the cost's icon: rebuilt, its tooltip would start over or close.
        if (_speedCostIcon?.IsMouseOver == true) return;
        _speedPagePills!.Children.Clear();
        var pills = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(0, 6, 0, 0) };
        var peak = SpeedPill(Loc.T("峰值", "Peak"), Math.Round(s.TodayPeak) + " tok/s", peakAt, null);
        var cost = s.TodayCostBySource.Where(p => CountsSpeedCost(p.Key)).Sum(p => p.Value);
        var spend = SpeedPill(Loc.T("费用", "Cost"), SpeedMoneyText(cost), "", SpeedCostInfo(s));
        peak.Margin = new Thickness(0, 0, 4, 0); spend.Margin = new Thickness(4, 0, 0, 0);
        pills.Children.Add(peak); pills.Children.Add(spend);
        _speedPagePills.Children.Add(pills);
    }

    // The note the cost's info button opens: what the figure is, which sources are subscriptions, and the rate it was converted at.
    private FrameworkElement? _speedCostIcon;

    private bool CountsSpeedCost(string source) => Shared.SpeedCountSubscriptions || !Shared.SpeedSubscriptions.Contains(source);

    private FrameworkElement SpeedCostInfo(SpeedSnapshot snapshot)
    {
        var button = new Border
        {
            Width = 14, Height = 14, CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1), BorderBrush = UI.Brush(Look.Secondary), Cursor = System.Windows.Input.Cursors.Hand,
            Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent,
            Child = new TextBlock { Text = "i", FontSize = 9, FontWeight = FontWeights.SemiBold, Foreground = UI.Brush(Look.Secondary), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        };
        AutomationProperties.SetName(button, Loc.T("今天的费用，API 等价", "Today's cost, API-equivalent"));
        var subscriptions = string.Join(", ", SpeedSourceRows.Where(row =>
            snapshot.TodayBySource.ContainsKey(row.Id) && !CountsSpeedCost(row.Id)).Select(row => row.Name));
        var rate = Shared.ConverterBaseCurrency == "USD" ? "" : _app.Rates.Convert(1m, "USD", Shared.ConverterBaseCurrency) is { } one
            ? "\n$1 = " + SpeedSymbol(one, Shared.ConverterBaseCurrency) + (_app.Rates.UpdatedAt is { } at ? " · " + at.LocalDateTime.ToString("d", CultureInfo.CurrentUICulture) : "") : "";
        var body = new StackPanel { MaxWidth = 300, Margin = new Thickness(12, 10, 12, 10) };
        body.Children.Add(SpeedText(Loc.T("今天的费用 · API 等价", "Today's cost · API-equivalent"), 12.5, Look.Primary, FontWeights.SemiBold));
        foreach (var text in new[]
        {
            Loc.T("按每个模型官方 API 标价 × token 数估算。这不是你的实际账单：订阅、免费额度和折扣都不计入。", "Estimated from each model's official API list prices × tokens. It is not your actual bill: subscriptions, free tiers and discounts are not included."),
            subscriptions.Length > 0 ? Loc.T("未计入的订阅：", "Subscriptions not included: ") + subscriptions : "",
            rate.Trim()
        })
        {
            if (text.Length == 0) continue;
            var line = SpeedText(text, 11, Look.Secondary); line.TextWrapping = TextWrapping.Wrap; line.Margin = new Thickness(0, 6, 0, 0);
            body.Children.Add(line);
        }
        _speedCostIcon = button;
        // Opens on hover and closes when the pointer leaves the icon.
        button.ToolTip = SpeedTip(button, () => new Border { Background = new SolidColorBrush(OpaquePopup()), BorderBrush = UI.Brush(Look.Hex("popupBorder")), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(Look.Corner(8)), Child = body });
        return button;
    }

    private static string SpeedSymbol(decimal amount, string code) => App.SpeedAmount(amount.ToString("0.0000", CultureInfo.InvariantCulture), App.SpeedSymbol(code));

    private Border SpeedPill(string label, string value, string note, FrameworkElement? info)
    {
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { SpeedText(value, 12, Look.Primary, FontWeights.SemiBold) } };
        if (note.Length > 0) { var n = SpeedText(note, 10, Look.Secondary); n.Margin = new Thickness(5, 1, 0, 0); right.Children.Add(n); }
        if (info is not null) right.Children.Add(info);
        var line = new DockPanel();
        DockPanel.SetDock(right, DockSide.Right);
        line.Children.Add(right); line.Children.Add(SpeedText(label, 10.5, Look.Secondary));
        return new Border { Background = UI.Brush(Look.Fill), CornerRadius = new CornerRadius(Look.Corner(8)), Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 4, 0, 0), Child = line };
    }
}

// The live chart: one series per source in that source's colour (Catalog), as one-second buckets with a soft fill, a solid
// measured line and a dashed estimate; a dashed peak line; and a crosshair with the second's time and each source's speed
// (after agent-speed's LiveChart: MIT, © 2026 zoefix; see THIRD-PARTY-NOTICES).
internal sealed class SpeedChart : FrameworkElement
{
    private IReadOnlyList<(string Colour, IReadOnlyList<SpeedBucket> Buckets)> _series = [];
    private double _peak, _redline = 400, _scaleMax = 10;
    private long _nowMs;
    private Point? _hover;
    public int Span { get; set; } = 120;
    public Brush Track { get; set; } = Brushes.Gray;
    public Brush Label { get; set; } = Brushes.Gray;
    public Brush Bubble { get; set; } = Brushes.Black;
    // The value at the top of the chart.
    public double Top => _scaleMax;

    public SpeedChart() { Cursor = System.Windows.Input.Cursors.Cross; }

    // nowMs is the time of the newest bucket.
    public void Set(IReadOnlyList<(string Colour, IReadOnlyList<SpeedBucket> Buckets)> series, double peak, double redline, long nowMs)
    {
        _series = series; _peak = double.IsFinite(peak) ? peak : 0; _redline = redline; _nowMs = nowMs;
        InvalidateVisual();
    }

    protected override void OnMouseMove(System.Windows.Input.MouseEventArgs e) { _hover = e.GetPosition(this); InvalidateVisual(); }
    protected override void OnMouseLeave(System.Windows.Input.MouseEventArgs e) { _hover = null; InvalidateVisual(); }

    private static double NiceCeiling(double value)
    {
        if (!double.IsFinite(value) || value <= 0) return 1;
        var magnitude = Math.Pow(10, Math.Floor(Math.Log10(value)));
        var fraction = value / magnitude;
        return (fraction <= 1 ? 1 : fraction <= 2 ? 2 : fraction <= 2.5 ? 2.5 : fraction <= 5 ? 5 : 10) * magnitude;
    }

    // Catmull-Rom as Béziers, each control point held between its segment's ends so a curve never overshoots.
    private static (Point C1, Point C2, Point End)[] Smooth(Point[] p)
    {
        var segments = new (Point, Point, Point)[Math.Max(0, p.Length - 1)];
        for (var i = 0; i < segments.Length; i++)
        {
            var (p0, p1, p2, p3) = (p[Math.Max(i - 1, 0)], p[i], p[i + 1], p[Math.Min(i + 2, p.Length - 1)]);
            double lo = Math.Min(p1.Y, p2.Y), hi = Math.Max(p1.Y, p2.Y);
            segments[i] = (new Point(p1.X + (p2.X - p0.X) / 6, Math.Clamp(p1.Y + (p2.Y - p0.Y) / 6, lo, hi)),
                new Point(p2.X - (p3.X - p1.X) / 6, Math.Clamp(p2.Y - (p3.Y - p1.Y) / 6, lo, hi)), p2);
        }
        return segments;
    }

    private static Geometry Area(Point[] points, double bottom)
    {
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(new Point(points[0].X, bottom), true, true);
            g.LineTo(points[0], false, false);
            foreach (var (c1, c2, end) in Smooth(points)) g.BezierTo(c1, c2, end, false, true);
            g.LineTo(new Point(points[^1].X, bottom), false, false);
        }
        geometry.Freeze();
        return geometry;
    }

    private static Geometry Line(Point[] points, int from)
    {
        var slice = points.Skip(from).ToArray();
        var geometry = new StreamGeometry();
        if (slice.Length >= 2)
            using (var g = geometry.Open())
            {
                g.BeginFigure(slice[0], false, false);
                foreach (var (c1, c2, end) in Smooth(slice)) g.BezierTo(c1, c2, end, true, true);
            }
        geometry.Freeze();
        return geometry;
    }

    private static SolidColorBrush SourceBrush(string colour, double alpha = 1)
    {
        var c = (Color)ColorConverter.ConvertFromString(colour)!;
        if (alpha < 1) c.A = (byte)Math.Round(255 * Math.Clamp(alpha, 0, 1));
        var brush = new SolidColorBrush(c); brush.Freeze();
        return brush;
    }

    // A soft vertical fill in the source colour, fading toward the baseline.
    private static LinearGradientBrush SourceFill(string colour, double top, double height, double alpha)
    {
        var c = (Color)ColorConverter.ConvertFromString(colour)!;
        var brush = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, top), EndPoint = new Point(0, height) };
        for (var i = 0; i <= 6; i++)
        {
            var offset = i / 6.0;
            var stop = c; stop.A = (byte)Math.Round(255 * alpha * (1 - offset * 0.85));
            brush.GradientStops.Add(new GradientStop(stop, offset));
        }
        brush.Freeze();
        return brush;
    }

    private static double Snap(double value, double ppd) => (Math.Round(value * ppd - 0.5) + 0.5) / ppd;

    private static string Speed(double v) => SpeedFormat.Tokens(v);

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        if (w <= 4 || h <= 4) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        var ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var count = _series.Count == 0 ? 0 : _series.Max(s => s.Buckets.Count);
        var prepared = new List<(string Colour, double[] Measured, double[] Total, int EstimatedFrom)>(_series.Count);
        double dataMax = 0;
        foreach (var (colour, buckets) in _series)
        {
            var n = Math.Max(buckets.Count, 2);
            var measured = new double[n];
            var total = new double[n];
            var estimatedFrom = -1;
            for (var i = 0; i < buckets.Count; i++)
            {
                var m = Math.Max(0, buckets[i].Measured); var e = Math.Max(0, buckets[i].Estimated);
                measured[i] = m; total[i] = m + e;
                if (e > 0.05 && estimatedFrom < 0) estimatedFrom = i;
            }
            if (buckets.Count < 2) { measured[1] = measured[0]; total[1] = total[0]; }
            dataMax = Math.Max(dataMax, total.Length == 0 ? 0 : total.Max());
            prepared.Add((colour, measured, total, estimatedFrom));
        }

        // The scale: room above the data, the peak in view when it is near, rounded up to a round number.
        var target = Math.Max(10, dataMax * 1.15);
        var peakInRange = _peak > 0 && _peak <= Math.Max(dataMax * 2.5, 20);
        if (peakInRange) target = Math.Max(target, _peak * 1.08);
        _scaleMax = NiceCeiling(target);
        peakInRange = peakInRange && _peak <= _scaleMax;

        const double top = 14;
        var plot = h - top;
        var axis = new Pen(Track, 1); axis.Freeze();
        var baseline = Snap(h - 0.5, ppd);
        dc.DrawLine(axis, new Point(0, baseline), new Point(w, baseline));

        Point[] Project(double[] values)
        {
            var step = values.Length > 1 ? w / (values.Length - 1) : 0;
            return values.Select((v, i) => new Point(i * step, top + plot - Math.Clamp(v, 0, _scaleMax) / _scaleMax * plot)).ToArray();
        }

        var projected = prepared.Select(s => (s.Colour, Measured: Project(s.Measured), Total: Project(s.Total), s.EstimatedFrom, s.Total)).ToList();
        var fillAlpha = projected.Count > 1 ? 0.22 : 0.42;
        foreach (var (colour, measuredPoints, totalPoints, estimatedFrom, _) in projected)
        {
            var fill = SourceFill(colour, top, h, fillAlpha);
            if (estimatedFrom >= 0) { dc.PushOpacity(0.45); dc.DrawGeometry(fill, null, Area(totalPoints, h)); dc.Pop(); }
            dc.DrawGeometry(fill, null, Area(measuredPoints, h));
        }
        foreach (var (colour, measuredPoints, totalPoints, estimatedFrom, _) in projected)
        {
            var stroke = SourceBrush(colour);
            var solid = new Pen(stroke, 1.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; solid.Freeze();
            dc.DrawGeometry(null, solid, Line(measuredPoints, 0));
            if (estimatedFrom < 0) continue;
            var dashed = new Pen(stroke, 1.5) { DashStyle = new DashStyle([2, 2], 0), DashCap = PenLineCap.Round }; dashed.Freeze();
            dc.PushOpacity(0.8); dc.DrawGeometry(null, dashed, Line(totalPoints, Math.Max(0, estimatedFrom - 1))); dc.Pop();
        }

        if (peakInRange)
        {
            var y = Snap(top + plot * (1 - _peak / _scaleMax), ppd);
            var colour = SpeedOrb.HeatColor(SpeedHeat.Heat(_peak, _redline)); colour.A = 204;
            var pen = new Pen(new SolidColorBrush(colour), 1) { DashStyle = new DashStyle([3, 3], 0) }; pen.Freeze();
            dc.DrawLine(pen, new Point(0, y), new Point(w, y));
            var text = Text(Loc.T("峰值 ", "Peak ") + Speed(_peak), 10, Label, ppd, false);
            dc.DrawText(text, new Point(w - text.WidthIncludingTrailingWhitespace, y - text.Height - 1 < 0 ? y + 2 : y - text.Height - 1));
        }

        if (_hover is { } hover && count > 0 && projected.Count > 0)
        {
            var index = count <= 1 ? 0 : Math.Clamp((int)Math.Round(hover.X / w * (count - 1)), 0, count - 1);
            var step = count > 1 ? w / (count - 1) : 0;
            var x = Snap(index * step, ppd);
            var guide = new Pen(Label, 1); guide.Freeze();
            dc.DrawLine(guide, new Point(x, 0), new Point(x, h));
            var parts = new List<string>();
            var sum = 0.0;
            var dotted = false;
            foreach (var (colour, _, totalPoints, _, totals) in projected)
            {
                var value = index < totals.Length ? totals[index] : 0;
                sum += value;
                if (value < 0.5) continue;
                var point = totalPoints[Math.Min(index, totalPoints.Length - 1)];
                dc.DrawEllipse(SourceBrush(colour), new Pen(Bubble, 1.5), point, 3.5, 3.5);
                parts.Add(Speed(value));
                dotted = true;
            }
            if (!dotted)
            {
                var (colour, _, totalPoints, _, totals) = projected[0];
                var point = totalPoints[Math.Min(index, totalPoints.Length - 1)];
                dc.DrawEllipse(SourceBrush(colour), new Pen(Bubble, 1.5), point, 3.5, 3.5);
                sum = index < totals.Length ? totals[index] : 0;
            }
            var time = DateTimeOffset.FromUnixTimeMilliseconds(_nowMs - (count - 1 - index) * 1000L).ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            var body = parts.Count > 1 ? string.Join(" · ", parts) + " · Σ " + Speed(sum) : Speed(sum);
            var label = Text($"{time} · {body} tok/s", 11, Label, ppd, true);
            var bw = label.WidthIncludingTrailingWhitespace + 12;
            var bx = Math.Clamp(x - bw / 2, 0, Math.Max(0, w - bw));
            dc.DrawRoundedRectangle(Bubble, new Pen(Track, 1), new Rect(bx, -2, bw, label.Height + 4), 4, 4);
            dc.DrawText(label, new Point(bx + 6, 0));
        }
    }

    private static FormattedText Text(string text, double size, Brush brush, double ppd, bool strong) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, strong ? FontWeights.SemiBold : FontWeights.Normal, FontStretches.Normal), size, brush, ppd);
}

