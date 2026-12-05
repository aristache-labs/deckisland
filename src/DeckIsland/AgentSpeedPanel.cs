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

    private static readonly (string Id, string Name, string Colour)[] SpeedSourceRows =
        [(SpeedSources.Codex, "Codex", "#34D399"), (SpeedSources.ClaudeCode, "Claude Code", "#FB923C"), (SpeedSources.ClaudeDesktop, "Claude Desktop", "#A78BFA")];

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
            var first = SpeedPageDef;
            first.Unit = first.Unit == SpeedUnit.Tokens ? SpeedUnit.Cost : SpeedUnit.Tokens;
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
        _speedPageChart = new SpeedChart { Span = Settings.AgentSpeedSpan, Track = UI.Brush(Look.Secondary), Label = UI.Brush(Look.Secondary) };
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
        Grid.SetRowSpan(sources, 2);
        grid.Children.Add(At(sources, 0, 3));
        grid.Children.Add(At(Rule(true), 2, 3));
        var agentsHead = new DockPanel();
        var rate = SpeedText("tok/s", 10, Look.Secondary);
        DockPanel.SetDock(rate, DockSide.Right);
        agentsHead.Children.Add(rate);
        agentsHead.Children.Add(TitleWithTag(Loc.T("智能体", "Agents")));
        var agents = new DockPanel();
        DockPanel.SetDock(agentsHead, DockSide.Top);
        agents.Children.Add(agentsHead); agents.Children.Add(Scroll(_speedPageAgents));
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
        var def = SpeedPageDef;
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
        var cost = def.Unit == SpeedUnit.Cost;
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

        var shown = s.Buckets.Skip(Math.Max(0, s.Buckets.Count - Settings.AgentSpeedSpan)).ToList();
        _speedPageChart!.Set(shown, s.TodayPeak, SpeedOrb.HeatColor(Math.Max(0.12, SpeedHeat.Heat(s.Live, redline))));
        _speedPageAxis!.Text = SpeedFormat.Tokens(_speedPageChart.Top);
        _speedPageEstimating!.Visibility = shown.Any(b => b.Estimated > 0) ? Visibility.Visible : Visibility.Hidden;

        FillSpeedSources(s, demo is not null);
        FillSpeedAgents(s);
        FillSpeedToday(s);
    }

    private string SpeedMoneyText(double usd)
    {
        var (money, symbol) = _app.SpeedMoney(usd, Shared.ConverterBaseCurrency);
        return symbol + money.ToString("0.00", CultureInfo.InvariantCulture);
    }

    private Ellipse SpeedDot(string colour, double size = 7) => new() { Width = size, Height = size, Fill = UI.Brush(colour), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };

    private void FillSpeedSources(SpeedSnapshot s, bool demo)
    {
        _speedPageSources!.Children.Clear();
        foreach (var (id, name, colour) in SpeedSourceRows)
        {
            var hasToday = s.TodayBySource.TryGetValue(id, out var totals);
            var live = s.LiveBySource.GetValueOrDefault(id);
            if (!hasToday && live <= 0) continue;
            var rate = SpeedText(live >= 0.5 ? SpeedFormat.Tokens(live) + " tok/s" : "–", 11.5, live >= 0.5 ? Look.Primary : Look.Secondary, live >= 0.5 ? FontWeights.SemiBold : FontWeights.Normal);
            rate.TextAlignment = TextAlignment.Right; rate.HorizontalAlignment = HorizontalAlignment.Right;
            var output = SpeedText(SpeedFormat.Tokens(totals?.Output ?? 0), 11, Look.Secondary);
            var title = new StackPanel { Orientation = Orientation.Horizontal, Children = { SpeedDot(colour), SpeedText(name, 12.5, Look.Primary) } };
            var block = SpeedSourceGrid();
            block.Margin = new Thickness(0, 7, 0, 0);
            block.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            block.Children.Add(At(title, 0, 0, 2)); block.Children.Add(At(output, 0, 2, 2)); block.Children.Add(At(rate, 0, 4));
            output.Margin = new Thickness(6, 0, 0, 0);
            // The source's quota windows, read where the AI usage page reads them (Codex's rate limits, Claude's plan usage).
            var provider = id == SpeedSources.Codex ? ProviderId.Codex : ProviderId.Claude;
            var snapshot = Snapshots.FirstOrDefault(p => p.Id == provider);
            var quotas = demo ? SpeedDemoQuotas(id) : snapshot?.Quotas ?? [];
            for (var i = 0; i < Math.Min(2, quotas.Count); i++)
            {
                block.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                foreach (var cell in QuotaCells(quotas[i], i, colour, provider, snapshot, demo)) { Grid.SetRow(cell, i + 1); block.Children.Add(cell); }
            }
            _speedPageSources.Children.Add(block);
        }
        if (_speedPageSources.Children.Count == 0) _speedPageSources.Children.Add(SpeedEmpty(Loc.T("今天还没有记录", "Nothing recorded today")));
    }

    private static List<Quota> SpeedDemoQuotas(string id) => id switch
    {
        SpeedSources.Codex => [new("5h", 12, DateTimeOffset.Now.AddHours(2), 300), new("7d", 20, DateTimeOffset.Now.AddDays(3), 10080)],
        SpeedSources.ClaudeDesktop => [new("5h", 31, DateTimeOffset.Now.AddHours(4), 300), new("7d", 64, DateTimeOffset.Now.AddDays(2), 10080)],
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
    private IEnumerable<FrameworkElement> QuotaCells(Quota quota, int index, string colour, ProviderId provider, ProviderSnapshot? snapshot, bool demo)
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
        var share = SpeedText(Math.Round(used) + "%", 10.5, Look.Primary, FontWeights.SemiBold); share.MinWidth = 28; share.TextAlignment = TextAlignment.Right;
        // The price beside the share: this window's cost so far, and ≈ what it comes to when the share is used up.
        var price = SpeedText("", 10.5, Look.Secondary); price.Margin = new Thickness(6, 0, 0, 0);
        var from = quota.ResetAt is { } resetAt ? resetAt - TimeSpan.FromMinutes(minutes) : DateTimeOffset.Now - TimeSpan.FromMinutes(minutes);
        var usd = demo ? used * (index == 0 ? 0.025 : 0.7) : SpeedWindowCost(provider, snapshot, from);
        if (usd > 0)
        {
            var (spent, symbol) = _app.SpeedMoney(usd, Shared.ConverterBaseCurrency);
            price.Text = symbol + spent.ToString("0.00", CultureInfo.InvariantCulture);
            if (used >= 1) price.Text += " / ≈" + _app.SpeedMoney(usd * 100 / used, Shared.ConverterBaseCurrency).Amount.ToString("0.00", CultureInfo.InvariantCulture);
        }
        var reset = SpeedText(quota.ResetAt is { } at ? ResetText(at) : "", 10.5, Look.Secondary); reset.TextAlignment = TextAlignment.Right; reset.Margin = new Thickness(6, 0, 0, 0);
        foreach (var cell in new FrameworkElement[] { name, bar, share, price, reset }) cell.Margin = new Thickness(cell.Margin.Left, 3, cell.Margin.Right, 0);
        return [At(name, 0, 0), At(bar, 0, 1), At(share, 0, 2), At(price, 0, 3), At(reset, 0, 4)];
    }

    // The columns every source shares: the window's name, its bar, the share, the price, a gap, and the resets and rates at the right.
    private static Grid SpeedSourceGrid()
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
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

    private void FillSpeedAgents(SpeedSnapshot s)
    {
        _speedPageAgents!.Children.Clear();
        foreach (var agent in s.Agents.OrderBy(a => a.Phase).ThenByDescending(a => s.LiveByAgent.GetValueOrDefault(a.Key)).Take(8))
        {
            var source = SpeedSourceRows.FirstOrDefault(r => r.Id == agent.Source);
            var sourceName = source.Name ?? agent.Source;
            var live = s.LiveByAgent.GetValueOrDefault(agent.Key);
            var rate = SpeedText(live >= 0.5 ? SpeedFormat.Tokens(live) : "–", 12, live >= 0.5 ? Look.Primary : Look.Secondary, FontWeights.SemiBold);
            rate.MinWidth = 40; rate.TextAlignment = TextAlignment.Right;
            // Generating: three dots in the source's colour; waiting on tools: a small "tools" tag.
            FrameworkElement phase = agent.Phase == SpeedPhase.Generating
                ? new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { SpeedDot(source.Colour ?? "#94A3B8", 4), SpeedDot(source.Colour ?? "#94A3B8", 4), SpeedDot(source.Colour ?? "#94A3B8", 4) } }
                : SpeedText(Loc.T("工具", "tools"), 10, Look.Secondary);
            phase.Margin = new Thickness(8, 0, 4, 0);
            foreach (var dot in (phase as StackPanel)?.Children.OfType<Ellipse>() ?? []) dot.Margin = new Thickness(0, 0, 3, 0);
            var title = SpeedText(agent.Project.Length > 0 ? agent.Project : sourceName, 12.5, Look.Primary, FontWeights.SemiBold);
            var sub = SpeedText(sourceName + (agent.Model.Length > 0 ? " · " + agent.Model : ""), 10.5, Look.Secondary);
            var line = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
            DockPanel.SetDock(rate, DockSide.Right); DockPanel.SetDock(phase, DockSide.Right);
            line.Children.Add(rate); line.Children.Add(phase);
            line.Children.Add(new StackPanel { Children = { title, sub } });
            _speedPageAgents.Children.Add(line);
        }
        if (_speedPageAgents.Children.Count == 0) _speedPageAgents.Children.Add(SpeedEmpty(Loc.T("现在没有智能体在工作", "No agents are working right now")));
    }

    private void FillSpeedToday(SpeedSnapshot s)
    {
        var today = _speedPageToday!;
        today.Children.Clear(); today.RowDefinitions.Clear(); today.ColumnDefinitions.Clear();
        today.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); today.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        (string Label, string Value)[] cells =
        [
            (Loc.T("输出", "Output"), SpeedFormat.Tokens(s.Today.Output)),
            (Loc.T("输入（含缓存）", "Input (incl. cache)"), SpeedFormat.Tokens(s.Today.Input)),
            (Loc.T("请求", "Requests"), s.Today.Requests.ToString("N0", CultureInfo.CurrentUICulture)),
            (Loc.T("平均速度", "Average speed"), Math.Round(s.AverageSpeed) + " tok/s")
        ];
        for (var i = 0; i < cells.Length; i++)
        {
            if (i % 2 == 0) today.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var cell = new StackPanel { Margin = new Thickness(0, 2, 38, 6), Children = { SpeedText(cells[i].Label, 11, Look.Secondary), SpeedText(cells[i].Value, 17, Look.Primary, FontWeights.SemiBold) } };
            today.Children.Add(At(cell, i / 2, i % 2));
        }
        // The day's peak with its time, and its cost at API prices with an info button that says what the cost is, under the orb.
        var peakAt = s.TodayPeakAtMs > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(s.TodayPeakAtMs).LocalDateTime.ToString("t", CultureInfo.CurrentUICulture) : "";
        _speedPagePills!.Children.Clear();
        var pills = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(0, 6, 0, 0) };
        var peak = SpeedPill(Loc.T("峰值", "Peak"), Math.Round(s.TodayPeak) + " tok/s", peakAt, null);
        var spend = SpeedPill(Loc.T("费用", "Cost"), SpeedMoneyText(s.TodayCostUsd), "", SpeedCostInfo());
        peak.Margin = new Thickness(0, 0, 4, 0); spend.Margin = new Thickness(4, 0, 0, 0);
        pills.Children.Add(peak); pills.Children.Add(spend);
        _speedPagePills.Children.Add(pills);
    }

    // The note the cost's info button opens: what the figure is, which sources are subscriptions, and the rate it was converted at.
    private FrameworkElement SpeedCostInfo()
    {
        var button = new Border
        {
            Width = 14, Height = 14, CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1), BorderBrush = UI.Brush(Look.Secondary), Cursor = System.Windows.Input.Cursors.Hand,
            Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent,
            Child = new TextBlock { Text = "i", FontSize = 9, FontWeight = FontWeights.SemiBold, Foreground = UI.Brush(Look.Secondary), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }
        };
        AutomationProperties.SetName(button, Loc.T("今天的费用，API 等价", "Today's cost, API-equivalent"));
        var subscriptions = string.Join(", ", SpeedSourceRows.Where(row => Snapshots.FirstOrDefault(p => p.Id == (row.Id == SpeedSources.Codex ? ProviderId.Codex : ProviderId.Claude))?.Quotas.Count > 0).Select(row => row.Name));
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
        var popup = new System.Windows.Controls.Primitives.Popup
        {
            PlacementTarget = button, Placement = System.Windows.Controls.Primitives.PlacementMode.Top, StaysOpen = false, AllowsTransparency = true,
            Child = new Border { Background = UI.Brush(Look.Hex("popup")), BorderBrush = UI.Brush(Look.Hex("popupBorder")), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(Look.Corner(8)), Child = body }
        };
        button.MouseLeftButtonUp += (_, _) => popup.IsOpen = !popup.IsOpen;
        return button;
    }

    private static string SpeedSymbol(decimal amount, string code) => App.SpeedSymbol(code) + amount.ToString("0.0000", CultureInfo.InvariantCulture);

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

// The live chart: one-second buckets as an area, the measured part solid and the estimated part fainter on top of it, and a
// dashed line at today's peak, labelled, when it falls within the scale (DESIGN 4, Live).
internal sealed class SpeedChart : FrameworkElement
{
    private IReadOnlyList<SpeedBucket> _buckets = [];
    private double _peak;
    private Color _colour = SpeedOrb.HeatColor(0.12);
    public int Span { get; set; } = 120;
    public Brush Track { get; set; } = Brushes.Gray;
    public Brush Label { get; set; } = Brushes.Gray;
    // The value at the top of the chart: the highest second shown, or today's peak when close, never under 10 tok/s.
    public double Top { get; private set; } = 10;

    public void Set(IReadOnlyList<SpeedBucket> buckets, double peak, Color colour)
    {
        _buckets = buckets; _peak = peak; _colour = colour;
        var highest = buckets.Count == 0 ? 0 : buckets.Max(b => b.Measured + b.Estimated);
        Top = Math.Max(10, Math.Max(highest, peak <= highest * 1.6 || highest < 1 ? peak : 0) * 1.15);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight, top = 14;
        if (w <= 0 || h <= 0) return;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
        var axis = new Pen(new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)), 1); axis.Freeze();
        dc.DrawLine(axis, new Point(0, h - 0.5), new Point(w, h - 0.5));
        double Y(double v) => h - Math.Min(1, v / Top) * (h - top);
        if (_buckets.Count >= 2)
        {
            Geometry Area(Func<SpeedBucket, double> value)
            {
                var geometry = new StreamGeometry();
                using (var g = geometry.Open())
                {
                    g.BeginFigure(new Point(0, h), true, true);
                    for (var i = 0; i < _buckets.Count; i++) g.LineTo(new Point(w * i / (_buckets.Count - 1), Y(value(_buckets[i]))), true, true);
                    g.LineTo(new Point(w, h), true, false);
                }
                geometry.Freeze();
                return geometry;
            }
            var estimated = new LinearGradientBrush(Color.FromArgb(90, _colour.R, _colour.G, _colour.B), Color.FromArgb(8, _colour.R, _colour.G, _colour.B), 90); estimated.Freeze();
            var estimatedEdge = new Pen(new SolidColorBrush(Color.FromArgb(200, _colour.R, _colour.G, _colour.B)), 1.2) { DashStyle = new DashStyle([3, 2], 0) }; estimatedEdge.Freeze();
            var measured = new LinearGradientBrush(Color.FromArgb(150, _colour.R, _colour.G, _colour.B), Color.FromArgb(20, _colour.R, _colour.G, _colour.B), 90); measured.Freeze();
            var edge = new Pen(new SolidColorBrush(_colour), 1.4); edge.Freeze();
            if (_buckets.Any(b => b.Estimated > 0)) dc.DrawGeometry(estimated, estimatedEdge, Area(b => b.Measured + b.Estimated));
            dc.DrawGeometry(measured, edge, Area(b => b.Measured));
        }
        if (_peak > 0 && _peak <= Top)
        {
            var y = Y(_peak);
            var peakColour = Color.FromArgb(170, 0x38, 0xBD, 0xF8);
            var dash = new Pen(new SolidColorBrush(peakColour), 1) { DashStyle = new DashStyle([4, 3], 0) }; dash.Freeze();
            dc.DrawLine(dash, new Point(0, y), new Point(w, y));
            var text = new FormattedText(Loc.T("峰值 ", "Peak ") + Math.Round(_peak), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
                new Typeface("Segoe UI"), 10, Label, VisualTreeHelper.GetDpi(this).PixelsPerDip);
            dc.DrawText(text, new Point(w - text.Width - 2, Math.Max(0, y - text.Height - 1)));
        }
    }
}
