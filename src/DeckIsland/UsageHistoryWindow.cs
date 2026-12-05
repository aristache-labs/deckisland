using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AgentSpeed.Core;
using AgentSpeed.Core.Monitoring;
using AgentSpeed.Core.Perf;
using DeckIsland.Core;
using DeckIsland.Core.AgentSpeed;

namespace DeckIsland;

// Token use by day, from the records the AI usage page already reads: a source filter, ranges, summary cards with a trend, a daily
// chart split by source, a day table and CSV export. A standalone window after agent-speed's Usage History (DESIGN 4b); one instance.
internal sealed class UsageHistoryWindow : Window
{
    private static UsageHistoryWindow? _open;
    private readonly App _app;
    private readonly SettingsPalette _p;
    private readonly StackPanel _page = new() { Margin = new Thickness(24, 16, 24, 16) };
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(30) };
    // The sources shown (their catalog ids); null is all of them.
    private HashSet<string>? _only;
    private HistoryRange _range = HistoryRange.Days7;
    private (DateTime Start, DateTime End)? _custom;
    private bool _subscriptions = true;
    private List<HistoryDay> _shown = [];
    private string _code = "all";
    private (DateTime Start, DateTime End) _span;
    // The store's days of the chosen sources and range, for the effort and speed section; the kind shown is remembered while the app lives.
    private List<DailyUsage> _rangeUsage = [];
    private static ExecutionModeKind _modeKind = ExecutionModeKind.Effort;

    private static readonly (HistoryRange Range, string Zh, string En)[] Ranges =
    [
        (HistoryRange.Today, "今天", "Today"), (HistoryRange.Yesterday, "昨天", "Yesterday"), (HistoryRange.Days7, "7 天", "7 days"),
        (HistoryRange.Days30, "30 天", "30 days"), (HistoryRange.Days90, "90 天", "90 days"), (HistoryRange.ThisYear, "今年", "This year"),
        (HistoryRange.All, "全部", "All"), (HistoryRange.Custom, "自定义…", "Custom…"),
    ];

    private const string CursorId = "cursor";
    private bool _hasCursor;

    private sealed record HistorySource(string Id, string Name, string Colour, bool Subscription);

    internal static void Open(App app, IReadOnlyCollection<string>? sources, int? days = null)
    {
        app.EnsureSpeedHistory();
        if (_open is null) { _open = new UsageHistoryWindow(app); _open.Show(); }
        _open._only = sources is { Count: > 0 } ? [.. sources] : null;
        if (days is { } d) _open._range = d == 1 ? HistoryRange.Today : HistoryRange.Days7;
        _open.Render();
        if (_open.WindowState == WindowState.Minimized) _open.WindowState = WindowState.Normal;
        _open.Activate();
    }

    private UsageHistoryWindow(App app)
    {
        _app = app;
        _p = new SettingsPalette(SettingsPalette.IsDark(app.Settings.Theme));
        Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/DeckIsland;component/SettingsResources.xaml", UriKind.Relative) });
        _p.Apply(Resources); Style = (Style)FindResource(typeof(Window));
        Title = Loc.T("使用历史", "Usage History"); Width = 920; Height = 680; MinWidth = 720; MinHeight = 540;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = UI.PanelFont; Background = UI.Brush(_p.Surface); Foreground = UI.Brush(_p.Primary);
        Native.SettingsChrome.Apply(this);
        SourceInitialized += (_, _) => Native.SettingsChrome.SetTheme(this, _p.Dark);
        Content = new ScrollViewer { Content = _page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        _tick.Tick += (_, _) => { if (_span.End >= DateTime.Today) Render(); };
        // The analysis publishes while it runs, from its own thread: the window follows it.
        EventHandler changed = (_, _) => Dispatcher.BeginInvoke(() => { if (IsLoaded) Render(); });
        _app.SpeedHistoryHub.Changed += changed;
        Closed += (_, _) => _app.SpeedHistoryHub.Changed -= changed;
        _tick.Start();
        Closed += (_, _) => { _tick.Stop(); _open = null; };
    }

    private TextBlock Text(string text, double size, string? colour = null, bool bold = false)
    {
        var block = UI.Line(text, size, colour ?? _p.Primary, bold ? FontWeights.SemiBold : null);
        block.VerticalAlignment = VerticalAlignment.Center; return block;
    }

    private Border Chip(string text, bool active, Action click, string? dot = null)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        if (dot is not null) row.Children.Add(new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = UI.Brush(dot), Margin = new Thickness(0, 0, 6, 0) });
        row.Children.Add(Text(text, 12.5, active ? _p.Primary : _p.Secondary, active));
        var chip = new Border
        {
            Child = row, Padding = new Thickness(10, 4, 10, 4), Margin = new Thickness(0, 0, 6, 6), CornerRadius = new CornerRadius(14), Cursor = Cursors.Hand,
            Background = UI.Brush(active ? _p.Inset : _p.Surface), BorderThickness = new Thickness(1), BorderBrush = UI.Brush(active ? _p.InputBorder : _p.Divider),
        };
        chip.MouseLeftButtonUp += (_, _) => click();
        Automation(chip, text);
        return chip;
    }

    private static void Automation(UIElement element, string name) => System.Windows.Automation.AutomationProperties.SetName(element, name);

    // Rows of the store as the window's day rows: input counts fresh and cached input apart, cost is in dollars.
    private static HistoryDay ToDay(DailyUsage d) => new(DateTime.ParseExact(d.Day, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), PortMonitor.SourceId(d.Source),
        d.Totals.Requests, Math.Max(0, d.Totals.Input - d.Totals.CachedInput - d.Totals.CacheWriteInput), d.Totals.CachedInput, d.Totals.CacheWriteInput, d.Totals.Output,
        (d.Cost?.CostMicroUsd ?? 0) / 1_000_000m, [.. d.Models.OrderByDescending(m => m.Output).Select(m => m.Model)])
    {
        Reasoning = d.Totals.Reasoning, MeasuredOutput = d.MeasuredOutput, MeasuredMs = d.MeasuredMs, Peak = d.Peak, Agents = d.Agents, Unfinalized = d.Unfinalized
    };

    private List<HistorySource> KnownSources(IEnumerable<DailyUsage> days) =>
        [.. SpeedSources.Catalog.Where(c => days.Any(d => PortMonitor.SourceId(d.Source) == c.Id))
            .Select(c => new HistorySource(c.Id, c.Name, c.Colour, c.Id is SpeedSources.Codex or SpeedSources.ClaudeCode or SpeedSources.ClaudeDesktop))];

    private void Render()
    {
        var hub = _app.SpeedHistoryHub;
        var days = hub.Days;
        var sources = KnownSources(days);
        // Cursor keeps no per-response timing, so it has tokens, requests, models and cost from the AI usage page's records, and no speed.
        var cursor = _app.Deck.Snapshots.FirstOrDefault(p => p.Id == ProviderId.Cursor && p.UsageAvailable && p.Entries.Count > 0);
        _hasCursor = cursor is not null;
        if (cursor is not null) sources.Add(new HistorySource(CursorId, "Cursor", UI.ColorFor(ProviderId.Cursor), true));
        if (_only is { } wanted) { wanted.IntersectWith(sources.Select(s => s.Id)); if (wanted.Count == 0) _only = null; }
        var first = days.Count == 0 ? (DateTime?)null : days.Min(d => DateTime.ParseExact(d.Day, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture));
        _span = UsageHistory.Resolve(_range, DateTime.Today, first, _custom);
        var (start, end) = _span;
        var previous = UsageHistory.Previous(start, end);
        // A single day shows the 7 days ending on it as its trend; any other range, its own days.
        var trendStart = start == end ? start.AddDays(-6) : start;
        var from = new[] { previous.Start, trendStart }.Min();

        var chosen = sources.Where(s => _only is null || _only.Contains(s.Id)).ToList();
        List<HistoryDay> CursorDays() => UsageHistory.Days(CursorId, cursor!.Entries.Where(e => e.Time.LocalDateTime.Date >= from && e.Time.LocalDateTime.Date <= end),
            list => _app.Prices.Summarize(list).Amount);
        var bySource = chosen.ToDictionary(s => s, s => (s.Id == CursorId ? CursorDays() : days.Where(d => PortMonitor.SourceId(d.Source) == s.Id).Select(ToDay).ToList())
            .Where(d => d.Date >= from && d.Date <= end)
            .Select(d => _subscriptions || !s.Subscription ? d : d with { Cost = 0m }).OrderBy(d => d.Date).ToList());
        _code = _only is { Count: 1 } ? _only.First() : "all";
        _rangeUsage = [.. days.Where(d => (_only is null || _only.Contains(PortMonitor.SourceId(d.Source))) && sources.Any(x => x.Id == PortMonitor.SourceId(d.Source))
            && DateTime.ParseExact(d.Day, "yyyy-MM-dd", CultureInfo.InvariantCulture) is var date && date >= start && date <= end)];
        var all = UsageHistory.Merge(bySource.Values.SelectMany(rows => rows), _code);
        _shown = all.Where(d => d.Date >= start && d.Date <= end).ToList();
        var before = all.Where(d => d.Date >= previous.Start && d.Date <= previous.End).ToList();

        _page.Children.Clear();
        _page.Children.Add(Toolbar(sources));
        _page.Children.Add(Text(RangeTitle(start, end), 12, _p.Secondary));
        ((FrameworkElement)_page.Children[^1]).Margin = new Thickness(0, 0, 0, 14);
        if (all.Count == 0)
        {
            _page.Children.Add(Text(hub.State.Kind == HistoryStateKind.Analyzing ? Loc.T("正在分析本机记录…", "Analysing the transcripts on this PC…") : Loc.T("还没有用量记录", "No usage recorded yet"), 14, _p.Secondary));
            _page.Children.Add(Footer());
            return;
        }
        _page.Children.Add(Cards(all, before, trendStart, start, end));
        _page.Children.Add(Section(Loc.T("每日输出", "Daily output")));
        _page.Children.Add(Chart(bySource, start, end));
        _page.Children.Add(ModesSection());
        if (PerfSection(start, end) is { } performance)
        {
            _page.Children.Add(Section(Loc.T("性能表现", "Performance")));
            _page.Children.Add(performance);
        }
        _page.Children.Add(Section(Loc.T("按天", "By day")));
        _page.Children.Add(Table());
        _page.Children.Add(Footer());
    }

    private string RangeTitle(DateTime start, DateTime end)
    {
        var days = (end - start).Days + 1;
        var text = start == end ? start.ToString("D", CultureInfo.CurrentCulture) : start.ToString("d", CultureInfo.CurrentCulture) + " – " + end.ToString("d", CultureInfo.CurrentCulture);
        return text + " · " + (days == 1 ? Loc.T("1 天", "1 day") : Loc.T($"{days} 天", $"{days} days"));
    }

    private UIElement Toolbar(List<HistorySource> sources)
    {
        var bar = new StackPanel();
        var sourceRow = new WrapPanel();
        sourceRow.Children.Add(Chip(Loc.T("全部来源", "All sources"), _only is null, () => { _only = null; Render(); }));
        foreach (var s in sources) sourceRow.Children.Add(Chip(s.Name, _only is { Count: 1 } one && one.Contains(s.Id), () => { _only = [s.Id]; Render(); }, s.Colour));
        if (sources.Any(s => s.Subscription))
            sourceRow.Children.Add(Chip((_subscriptions ? "✓ " : "") + Loc.T("含订阅费用", "Include subscriptions"), _subscriptions, () => { _subscriptions = !_subscriptions; Render(); }));
        bar.Children.Add(sourceRow);
        var rangeRow = new WrapPanel();
        foreach (var (range, zh, en) in Ranges) rangeRow.Children.Add(Chip(Loc.T(zh, en), _range == range, () => { _range = range; _custom ??= (DateTime.Today.AddDays(-6), DateTime.Today); Render(); }));
        bar.Children.Add(rangeRow);
        if (_range == HistoryRange.Custom) bar.Children.Add(CustomPickers());
        return bar;
    }

    private UIElement CustomPickers()
    {
        var current = _custom ?? (DateTime.Today.AddDays(-6), DateTime.Today);
        var from = new DatePicker { SelectedDate = current.Start, DisplayDateEnd = DateTime.Today, Width = 130 };
        var to = new DatePicker { SelectedDate = current.End, DisplayDateEnd = DateTime.Today, Width = 130, Margin = new Thickness(6, 0, 10, 0) };
        // The end never falls before the start.
        void Apply() { if (from.SelectedDate is { } a && to.SelectedDate is { } b) { _custom = (a, b < a ? a : b); Render(); } }
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 6) };
        panel.Children.Add(Text(Loc.T("从", "From") + " ", 12, _p.Secondary)); panel.Children.Add(from);
        panel.Children.Add(Text("  " + Loc.T("到", "To") + " ", 12, _p.Secondary)); panel.Children.Add(to);
        panel.Children.Add(Chip(Loc.T("应用", "Apply"), false, Apply));
        return panel;
    }

    private TextBlock Section(string title)
    {
        var block = Text(title, 14, _p.Primary, true); block.Margin = new Thickness(0, 18, 0, 8); return block;
    }

    private UIElement Cards(List<HistoryDay> all, List<HistoryDay> before, DateTime trendStart, DateTime start, DateTime end)
    {
        var grid = new UniformGrid { Columns = 5 };
        string Pct(double now, double was) => was <= 0 ? "" : (now >= was ? "+" : "−") + Math.Abs(Math.Round((now - was) / was * 100)).ToString("0", CultureInfo.InvariantCulture) + "%";
        string Versus(double now, double was) => Pct(now, was) is { Length: > 0 } p ? (start == end ? Loc.T("较前一天 ", "vs previous day ") : Loc.T("较前一段 ", "vs previous period ")) + p : Loc.T("无对比数据", "Nothing to compare");
        void Card(string title, string value, string note, string tip, Func<HistoryDay, double> pick, string colour)
        {
            var spark = new UsageHistorySpark { Margin = new Thickness(0, 6, 0, 0) };
            var series = Enumerable.Range(0, (end - trendStart).Days + 1).Select(i => all.FirstOrDefault(d => d.Date == trendStart.AddDays(i)) is { } d ? pick(d) : 0);
            spark.Set(series, colour);
            var stack = new StackPanel { Children = { Text(title, 11.5, _p.Secondary), Text(value, 22, _p.Primary, true), Text(note, 11, _p.Secondary), spark } };
            grid.Children.Add(new Border
            {
                Child = stack, Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 8, 0), CornerRadius = new CornerRadius(10),
                Background = UI.Brush(_p.Card), BorderBrush = UI.Brush(_p.Divider), BorderThickness = new Thickness(1), ToolTip = tip,
            });
        }
        double Sum(IEnumerable<HistoryDay> rows, Func<HistoryDay, double> pick) => rows.Sum(pick);
        var output = Sum(_shown, d => d.Output); var input = Sum(_shown, d => d.Input); var requests = Sum(_shown, d => d.Requests); var cost = Sum(_shown, d => (double)d.Cost);
        var active = Loc.T($"活跃 {_shown.Count} 天", $"Active {_shown.Count} days");
        Card(Loc.T("输出 token", "Output tokens"), UsageHistory.Compact(output), Versus(output, Sum(before, d => d.Output)), output.ToString("N0"), d => d.Output, _p.Accent);
        Card(Loc.T("输入 token（含缓存）", "Input tokens (incl. cache)"), UsageHistory.Compact(input), Versus(input, Sum(before, d => d.Input)), input.ToString("N0"), d => d.Input, _p.Accent);
        Card(Loc.T("请求", "Requests"), UsageHistory.Compact(requests), active, requests.ToString("N0"), d => d.Requests, _p.Accent);
        var speed = _shown.Sum(d => d.MeasuredMs) is > 0 and var ms ? _shown.Sum(d => d.MeasuredOutput) / (ms / 1000.0) : 0;
        var previousSpeed = before.Sum(d => d.MeasuredMs) is > 0 and var pms ? before.Sum(d => d.MeasuredOutput) / (pms / 1000.0) : 0;
        Card(Loc.T("平均速度", "Average speed"), speed > 0 ? Math.Round(speed).ToString("0", CultureInfo.InvariantCulture) + " tok/s" : "–", Versus(speed, previousSpeed),
            Loc.T("测得输出 ÷ 测得时间，不是每日平均的平均", "Measured output ÷ measured time, not an average of daily averages"), d => d.AverageSpeed ?? 0, _p.Accent);
        Card(Loc.T("费用（API 等价）", "Cost (API-equivalent)"), "$" + cost.ToString("N2", CultureInfo.InvariantCulture), Versus(cost, Sum(before, d => (double)d.Cost)),
            Loc.T("按官方 API 标价估算，不是实际账单", "Estimated from API list prices, not your bill"), d => (double)d.Cost, _p.Accent);
        return grid;
    }

    private UIElement Chart(Dictionary<HistorySource, List<HistoryDay>> bySource, DateTime start, DateTime end)
    {
        var chart = new UsageHistoryChart { Height = 220 };
        var days = new List<(DateTime, (string, double)[], string)>();
        for (var day = start; day <= end; day = day.AddDays(1))
        {
            var parts = bySource.Select(kv => (Source: kv.Key, Row: kv.Value.FirstOrDefault(r => r.Date == day))).Where(x => x.Row is not null).ToList();
            if (parts.Count == 0) continue;
            var total = parts.Sum(x => x.Row!.Output);
            var tip = day.ToString("ddd d", CultureInfo.CurrentCulture) + " " + day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
                + "\n" + Loc.T("输出 ", "Output ") + total.ToString("N0") + " · " + Loc.T("输入 ", "Input ") + parts.Sum(x => x.Row!.Input).ToString("N0")
                + " · " + Loc.T("请求 ", "Requests ") + parts.Sum(x => x.Row!.Requests).ToString("N0")
                + string.Concat(parts.OrderByDescending(x => x.Row!.Output).Select(x => "\n● " + x.Source.Name + " " + x.Row!.Output.ToString("N0")));
            days.Add((day, parts.Select(x => (x.Source.Colour, (double)x.Row!.Output)).ToArray(), tip));
        }
        chart.Set(start, days, _p.Tertiary);
        return chart;
    }

    // Effort or speed over the range and sources, summing models, providers and evidence, in the order of EXECUTION-MODES with the unrecorded
    // bucket last, so the rows add up to the range's totals.
    private UIElement ModesSection()
    {
        var stack = new StackPanel();
        var head = new DockPanel { Margin = new Thickness(0, 18, 0, 8) };
        var export = Chip(Loc.T("导出模式 CSV…", "Export modes CSV…"), false, ExportModesCsv);
        DockPanel.SetDock(export, Dock.Right); head.Children.Add(export);
        var switcher = new StackPanel { Orientation = Orientation.Horizontal };
        var title = Text(Loc.T("推理强度与速度", "Effort and speed"), 14, _p.Primary, true);
        title.Margin = new Thickness(0, 0, 14, 0);
        switcher.Children.Add(title);
        switcher.Children.Add(Chip(Loc.T("推理强度", "Effort"), _modeKind == ExecutionModeKind.Effort, () => { _modeKind = ExecutionModeKind.Effort; Render(); }));
        switcher.Children.Add(Chip(Loc.T("速度", "Speed"), _modeKind == ExecutionModeKind.Speed, () => { _modeKind = ExecutionModeKind.Speed; Render(); }));
        head.Children.Add(switcher);
        stack.Children.Add(head);

        var groups = _rangeUsage.SelectMany(d => d.Modes).Where(m => m.Kind == _modeKind).GroupBy(m => m.Mode)
            .Select(g => (Mode: g.Key, Requests: g.Sum(m => m.Requests), Output: g.Sum(m => m.Output), Measured: g.Sum(m => m.MeasuredOutput), Ms: g.Sum(m => m.MeasuredMs)))
            .OrderBy(g => g.Mode == "unknown").ThenBy(g => g.Mode, EffortAndSpeed.Order(_modeKind)).ToList();
        var total = Math.Max(1, groups.Sum(g => g.Output));
        foreach (var g in groups)
        {
            var unknown = g.Mode == "unknown";
            var line = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            foreach (var width in new[] { 26.0, 120, 0, 90, 90, 100 })
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = width == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(width) });
            var bar = new Grid { Height = 6, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 12, 0) };
            var share = Math.Clamp((double)g.Output / total, 0.001, 1);
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0.001, 1 - share), GridUnitType.Star) });
            var track = new Border { Background = UI.Brush(_p.Inset), CornerRadius = new CornerRadius(3) };
            Grid.SetColumnSpan(track, 2);
            bar.Children.Add(track);
            var fill = unknown ? _p.Divider : _modeKind == ExecutionModeKind.Speed && EffortAndSpeed.Bolts(g.Mode) > 0 ? "#FBBF24" : g.Mode == "max" ? "#F97316" : EffortAndSpeed.IsTopRung(g.Mode) ? "#EC4899" : _p.Accent;
            bar.Children.Add(new Border { Background = UI.Brush(fill), CornerRadius = new CornerRadius(3) });
            var label = Text(unknown ? Loc.T("未记录", "Unrecorded") : g.Mode, 12.5, unknown ? _p.Tertiary : _p.Primary, !unknown);
            var speed = g.Ms > 0 ? Math.Round(g.Measured / (g.Ms / 1000.0)).ToString("0", CultureInfo.InvariantCulture) + " tok/s" : "—";
            var cells = new (FrameworkElement Cell, int Column)[]
            {
                (ModeGlyph(g.Mode, unknown), 0), (label, 1), (bar, 2),
                (Text(g.Requests.ToString("N0", CultureInfo.InvariantCulture) + " " + Loc.T("次", "req"), 11.5, _p.Secondary), 3),
                (Text(UsageHistory.Compact(g.Output), 11.5, _p.Secondary), 4), (Text(speed, 11.5, _p.Secondary), 5)
            };
            foreach (var (cell, column) in cells)
            {
                if (column >= 3) cell.HorizontalAlignment = HorizontalAlignment.Right;
                Grid.SetColumn(cell, column); line.Children.Add(cell);
            }
            stack.Children.Add(line);
        }
        if (groups.All(g => g.Mode == "unknown"))
            stack.Children.Add(Text(_modeKind == ExecutionModeKind.Effort ? Loc.T("这个范围内没有记录到推理强度。", "No reasoning effort was recorded in this range.") : Loc.T("这个范围内没有记录到速度档位。", "No speed tier was recorded in this range."), 11.5, _p.Tertiary));
        return stack;
    }

    // The effort's meter, the speed's bolts (a hollow ring for standard), or a quiet dot for what was not recorded.
    private FrameworkElement ModeGlyph(string mode, bool unknown)
    {
        if (unknown) return new System.Windows.Shapes.Ellipse { Width = 6, Height = 6, Fill = UI.Brush(_p.Tertiary), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(2, 0, 0, 0) };
        if (_modeKind == ExecutionModeKind.Speed)
        {
            var bolts = EffortAndSpeed.Bolts(mode);
            if (bolts == 0) return new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Stroke = UI.Brush(_p.Secondary), StrokeThickness = 1, HorizontalAlignment = HorizontalAlignment.Left };
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            for (var i = 0; i < bolts; i++)
                row.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse("M 6,0.5 L 1.5,7 H 5 L 4,11.5 L 8.5,5 H 5 Z"), Fill = UI.Brush("#FBBF24"), Width = 7, Height = 11, Stretch = Stretch.Uniform, Margin = new Thickness(0, 0, 2, 0) });
            return row;
        }
        var level = EffortAndSpeed.Level(mode);
        var bars = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        for (var i = 0; i < 5; i++)
            bars.Children.Add(new Border { Width = 2.5, Height = 4 + i * 1.8, Margin = new Thickness(0, 0, 1.5, 0), VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(1), Background = UI.Brush(level is { } l && i < l ? _p.Primary : _p.Border) });
        return bars;
    }

    private void ExportModesCsv()
    {
        var (start, end) = _span;
        var dialog = new Microsoft.Win32.SaveFileDialog { Filter = "CSV|*.csv", DefaultExt = ".csv", FileName = $"deckisland-modes-{_code}-{start:yyyy-MM-dd}-{end:yyyy-MM-dd}.csv" };
        if (dialog.ShowDialog(this) != true) return;
        try { File.WriteAllText(dialog.FileName, UsageHistory.ModesCsv(_rangeUsage.SelectMany(d => d.Modes.Select(m => (d.Day, PortMonitor.SourceId(d.Source), m)))), new UTF8Encoding(true)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    // The performance score of every source and model over the range, pooled from the daily records (METRICS 6.11), with the same
    // source and model's usual score (the 14 days before today) and the daily trend; a day with fewer than 20 responses is a gap.
    private UIElement? PerfSection(DateTime start, DateTime end)
    {
        var kinds = _only?.Select(id => _app.SpeedKind(id)).OfType<SourceKind>().ToHashSet();
        var records = _app.SpeedHistoryHub.PerfRecords;
        var rows = PerfHistory.RangeOf(records, start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), end.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
            .Where(row => row.Pooled.Score is not null && (kinds is null || kinds.Contains(row.Source))).ToList();
        if (rows.Count == 0) return null;
        var today = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var stack = new StackPanel { Margin = new Thickness(0, 0, 0, 8) };
        foreach (var row in rows)
        {
            var id = PortMonitor.SourceId(row.Source);
            var colour = SpeedSources.Catalog.FirstOrDefault(c => c.Id == id).Colour ?? _p.Secondary;
            var name = SpeedSources.Catalog.FirstOrDefault(c => c.Id == id).Name ?? id;
            var line = new Grid { Margin = new Thickness(0, 4, 0, 4) };
            foreach (var width in new[] { 1.0, 0, 0, 0, 0 })
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = width > 0 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto, MinWidth = width > 0 ? 0 : 90 });
            var title = new StackPanel { Orientation = Orientation.Horizontal, Children = { new System.Windows.Shapes.Ellipse { Width = 8, Height = 8, Fill = UI.Brush(colour), Margin = new Thickness(0, 0, 8, 0) },
                Text(name, 12.5, _p.Primary, true), Text("  " + (row.Model.Length == 0 ? Loc.T("未知模型", "unknown model") : row.Model), 12, _p.Secondary) } };
            var score = Text(row.Pooled.Shown?.ToString("N0", CultureInfo.InvariantCulture) ?? "–", 13, _p.Primary, true);
            if (row.Pooled.N < 10) score.TextDecorations = [new TextDecoration { Location = TextDecorationLocation.Underline, Pen = new Pen(UI.Brush(_p.Tertiary), 1) { DashStyle = DashStyles.Dot } }];
            var usual = PerfHistory.BaselineOf(records, row.Source, row.Model, today) is { } baseline && row.Pooled.Score is { } now
                ? (PerfFormula.Round(100 * (now / baseline - 1)) is var pc && pc > 0 ? "+" : pc < 0 ? "−" : "±") + Math.Abs(PerfFormula.Round(100 * (now / baseline - 1))) + "% " + Loc.T("较平常", "vs usual") : "";
            var count = Text(row.Pooled.N.ToString("N0", CultureInfo.InvariantCulture) + " " + Loc.T("次请求", "responses"), 11.5, _p.Secondary);
            var spark = new UsageHistorySpark { Width = 110, Height = 22, VerticalAlignment = VerticalAlignment.Center };
            spark.Set(row.Trend.Where(t => t.Score is not null).Select(t => t.Score!.Value), colour);
            foreach (var (cell, column) in new (FrameworkElement, int)[] { (title, 0), (score, 1), (count, 2), (Text(usual, 11.5, _p.Secondary), 3), (spark, 4) })
            {
                cell.Margin = new Thickness(column == 0 ? 0 : 12, 0, 0, 0); cell.HorizontalAlignment = column == 0 ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                Grid.SetColumn(cell, column); line.Children.Add(cell);
            }
            stack.Children.Add(line);
        }
        var note = Text(Loc.T("1000 是参考水平，没有上限；参考值按开发者自己的日志校准，并非行业标准。", "1000 is the reference level, with no upper limit; the reference values were calibrated on the developer's own logs, not an industry standard."), 11, _p.Tertiary);
        note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(0, 6, 0, 0);
        stack.Children.Add(note);
        return stack;
    }

    private UIElement Table()
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        string[] heads = [Loc.T("日期", "Date"), Loc.T("请求", "Requests"), Loc.T("输出", "Output"), Loc.T("输入（含缓存）", "Input (incl. cache)"), Loc.T("缓存命中", "Cache hit"), Loc.T("平均速度", "Avg speed"), Loc.T("峰值", "Peak"), Loc.T("费用", "Cost"), Loc.T("主要模型", "Top models")];
        for (int c = 0; c < heads.Length; c++)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = c == heads.Length - 1 ? new GridLength(1, GridUnitType.Star) : c == 0 ? new GridLength(130) : new GridLength(100) });
        void Cell(int row, int col, string text, bool head = false, string? colour = null)
        {
            var block = Text(text, 12, head ? _p.Secondary : colour ?? _p.Primary, head);
            block.Margin = new Thickness(4, 4, 8, 4); block.TextAlignment = col is > 0 and < 8 ? TextAlignment.Right : TextAlignment.Left;
            Grid.SetRow(block, row); Grid.SetColumn(block, col); grid.Children.Add(block);
        }
        grid.RowDefinitions.Add(new RowDefinition());
        for (int c = 0; c < heads.Length; c++) Cell(0, c, heads[c], true);
        int r = 1;
        foreach (var day in _shown.OrderByDescending(d => d.Date))
        {
            grid.RowDefinitions.Add(new RowDefinition());
            if (r % 2 == 0) { var tint = new Border { Background = UI.Brush(_p.Inset), Opacity = 0.5 }; Grid.SetRow(tint, r); Grid.SetColumnSpan(tint, heads.Length); grid.Children.Insert(0, tint); }
            var label = day.Date == DateTime.Today ? Loc.T("今天", "Today") : day.Date == DateTime.Today.AddDays(-1) ? Loc.T("昨天", "Yesterday") : day.Date.ToString("ddd d MMM", CultureInfo.CurrentCulture);
            var models = string.Join(", ", day.Models.Take(2)) + (day.Models.Count > 2 ? $" +{day.Models.Count - 2}" : "");
            Cell(r, 0, label); Cell(r, 1, day.Requests.ToString("N0")); Cell(r, 2, UsageHistory.Compact(day.Output)); Cell(r, 3, UsageHistory.Compact(day.Input));
            Cell(r, 4, day.CacheHitPercent is { } p ? p.ToString("0", CultureInfo.InvariantCulture) + "%" : "—");
            Cell(r, 5, day.AverageSpeed is { } sp ? Math.Round(sp).ToString("0", CultureInfo.InvariantCulture) + " tok/s" : "—");
            Cell(r, 6, day.Peak is { } pk ? Math.Round(pk).ToString("0", CultureInfo.InvariantCulture) + " tok/s" : "—");
            Cell(r, 7, "$" + day.Cost.ToString("N2", CultureInfo.InvariantCulture));
            Cell(r, 8, models, colour: _p.Secondary);
            r++;
        }
        return grid;
    }

    private UIElement Footer()
    {
        var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        var export = Chip(Loc.T("导出 CSV…", "Export CSV…"), false, ExportCsv);
        DockPanel.SetDock(export, Dock.Right); row.Children.Add(export);
        var state = _app.SpeedHistoryHub.State;
        var status = state.Kind switch
        {
            HistoryStateKind.Analyzing => Loc.T($"正在分析… {Math.Round(state.Progress * 100)}%（{state.FilesDone}/{state.FilesTotal} 个文件）", $"Analysing… {Math.Round(state.Progress * 100)}% ({state.FilesDone}/{state.FilesTotal} files)"),
            HistoryStateKind.Ready => Loc.T("更新于 ", "Updated ") + (state.UpdatedAt ?? DateTimeOffset.Now).LocalDateTime.ToString("t", CultureInfo.CurrentCulture),
            HistoryStateKind.Failed => Loc.T("分析失败：", "Analysis failed: ") + state.Error,
            _ => Loc.T("等待分析", "Waiting to analyse")
        };
        var note = Text(status + "   ·   " + Loc.T("只统计每天的合计，不保存对话内容。", "Daily totals only; no conversation content is kept.")
            + (_hasCursor ? "   ·   " + Loc.T("Cursor 没有逐次请求的计时，所以没有速度。", "Cursor keeps no per-response timing, so it has no speed.") : ""), 11, _p.Tertiary);
        row.Children.Add(note);
        return row;
    }

    private void ExportCsv()
    {
        var (start, end) = _span;
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "CSV|*.csv", DefaultExt = ".csv",
            FileName = $"deckisland-usage-{_code}-{start:yyyy-MM-dd}-{end:yyyy-MM-dd}.csv",
        };
        if (dialog.ShowDialog(this) != true) return;
        try { File.WriteAllText(dialog.FileName, UsageHistory.Csv(_shown), new UTF8Encoding(true)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }
}
