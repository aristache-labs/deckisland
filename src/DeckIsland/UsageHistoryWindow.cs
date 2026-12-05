using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using DeckIsland.Core;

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
    private ProviderId? _source;
    private HistoryRange _range = HistoryRange.Days7;
    private (DateTime Start, DateTime End)? _custom;
    private bool _subscriptions = true;
    private List<HistoryDay> _shown = [];
    private string _code = "all";
    private (DateTime Start, DateTime End) _span;

    private static readonly (HistoryRange Range, string Zh, string En)[] Ranges =
    [
        (HistoryRange.Today, "今天", "Today"), (HistoryRange.Yesterday, "昨天", "Yesterday"), (HistoryRange.Days7, "7 天", "7 days"),
        (HistoryRange.Days30, "30 天", "30 days"), (HistoryRange.Days90, "90 天", "90 days"), (HistoryRange.ThisYear, "今年", "This year"),
        (HistoryRange.All, "全部", "All"), (HistoryRange.Custom, "自定义…", "Custom…"),
    ];

    internal static void Open(App app, ProviderId? source, int? days = null)
    {
        if (_open is null) { _open = new UsageHistoryWindow(app); _open.Show(); }
        _open._source = source;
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

    private List<ProviderSnapshot> Sources => _app.Deck.Snapshots.Where(s => s.UsageAvailable && s.Entries.Count > 0).ToList();

    private void Render()
    {
        var sources = Sources;
        if (_source is { } wanted && sources.All(s => s.Id != wanted)) _source = null;
        var first = sources.Select(s => s.Entries.Min(e => (DateTime?)e.Time.LocalDateTime.Date)).Min();
        _span = UsageHistory.Resolve(_range, DateTime.Today, first, _custom);
        var (start, end) = _span;
        var previous = UsageHistory.Previous(start, end);
        // A single day shows the 7 days ending on it as its trend; any other range, its own days.
        var trendStart = start == end ? start.AddDays(-6) : start;
        var from = new[] { previous.Start, trendStart }.Min();

        var chosen = sources.Where(s => _source is null || s.Id == _source).ToList();
        var bySource = chosen.ToDictionary(s => s, s => UsageHistory.Days(s.Id.ToString(), s.Entries.Where(e => e.Time.LocalDateTime.Date >= from && e.Time.LocalDateTime.Date <= end),
            list => _subscriptions || s.Quotas.Count == 0 ? _app.Prices.Summarize(list).Amount : 0m));
        _code = _source?.ToString().ToLowerInvariant() ?? "all";
        var all = UsageHistory.Merge(bySource.Values.SelectMany(rows => rows), _code);
        _shown = all.Where(d => d.Date >= start && d.Date <= end).ToList();
        var before = all.Where(d => d.Date >= previous.Start && d.Date <= previous.End).ToList();

        _page.Children.Clear();
        _page.Children.Add(Toolbar(sources));
        _page.Children.Add(Text(RangeTitle(start, end), 12, _p.Secondary));
        ((FrameworkElement)_page.Children[^1]).Margin = new Thickness(0, 0, 0, 14);
        if (all.Count == 0 && _shown.Count == 0 && bySource.Count == 0) { _page.Children.Add(Text(Loc.T("还没有用量记录", "No usage recorded yet"), 14, _p.Secondary)); return; }
        _page.Children.Add(Cards(all, before, trendStart, start, end));
        _page.Children.Add(Section(Loc.T("每日输出", "Daily output")));
        _page.Children.Add(Chart(bySource, start, end));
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

    private UIElement Toolbar(List<ProviderSnapshot> sources)
    {
        var bar = new StackPanel();
        var sourceRow = new WrapPanel();
        sourceRow.Children.Add(Chip(Loc.T("全部来源", "All sources"), _source is null, () => { _source = null; Render(); }));
        foreach (var s in sources) sourceRow.Children.Add(Chip(s.Name, _source == s.Id, () => { _source = s.Id; Render(); }, UI.ColorFor(s.Id)));
        if (sources.Any(s => s.Quotas.Count > 0))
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
        var grid = new UniformGrid { Columns = 4 };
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
        Card(Loc.T("费用（API 等价）", "Cost (API-equivalent)"), "$" + cost.ToString("N2", CultureInfo.InvariantCulture), Versus(cost, Sum(before, d => (double)d.Cost)),
            Loc.T("按官方 API 标价估算，不是实际账单", "Estimated from API list prices, not your bill"), d => (double)d.Cost, _p.Accent);
        return grid;
    }

    private UIElement Chart(Dictionary<ProviderSnapshot, List<HistoryDay>> bySource, DateTime start, DateTime end)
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
            days.Add((day, parts.Select(x => (UI.ColorFor(x.Source.Id), (double)x.Row!.Output)).ToArray(), tip));
        }
        chart.Set(start, days, _p.Tertiary);
        return chart;
    }

    private UIElement Table()
    {
        var grid = new Grid { Margin = new Thickness(0, 0, 0, 8) };
        string[] heads = [Loc.T("日期", "Date"), Loc.T("请求", "Requests"), Loc.T("输出", "Output"), Loc.T("输入（含缓存）", "Input (incl. cache)"), Loc.T("缓存命中", "Cache hit"), Loc.T("费用", "Cost"), Loc.T("主要模型", "Top models")];
        for (int c = 0; c < heads.Length; c++)
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = c == heads.Length - 1 ? new GridLength(1, GridUnitType.Star) : c == 0 ? new GridLength(130) : new GridLength(100) });
        void Cell(int row, int col, string text, bool head = false, string? colour = null)
        {
            var block = Text(text, 12, head ? _p.Secondary : colour ?? _p.Primary, head);
            block.Margin = new Thickness(4, 4, 8, 4); block.TextAlignment = col is > 0 and < 6 ? TextAlignment.Right : TextAlignment.Left;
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
            Cell(r, 4, day.CacheHitPercent is { } p ? p.ToString("0", CultureInfo.InvariantCulture) + "%" : "—"); Cell(r, 5, "$" + day.Cost.ToString("N2", CultureInfo.InvariantCulture));
            Cell(r, 6, models, colour: _p.Secondary);
            r++;
        }
        return grid;
    }

    private UIElement Footer()
    {
        var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        var export = Chip(Loc.T("导出 CSV…", "Export CSV…"), false, ExportCsv);
        DockPanel.SetDock(export, Dock.Right); row.Children.Add(export);
        row.Children.Add(Text(Loc.T("只统计每天的合计，不保存对话内容。", "Daily totals only; no conversation content is kept."), 11, _p.Tertiary));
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
