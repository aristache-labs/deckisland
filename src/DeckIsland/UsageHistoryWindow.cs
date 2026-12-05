using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using AgentSpeed.Core;
using AgentSpeed.Core.Monitoring;
using AgentSpeed.Core.Perf;
using AgentSpeed.Core.Traffic;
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
    private readonly StackPanel _page = new() { Margin = new Thickness(24, 6, 12, 24) };
    private readonly StackPanel _header = new() { Margin = new Thickness(24, 14, 24, 14) };
    private readonly ContentControl _footer = new();
    private readonly TextBlock _rangeTitle;
    private readonly Style _buttonStyle;
    private string? _toolbarKey;
    private readonly string _surface;
    private readonly string _card;
    private readonly string _rule;
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(2) };
    private HashSet<string> _available = [];
    private long _lastRender;
    private DateTimeOffset? _quietRefresh;
    private TextBlock? _updated;
    private DateTimeOffset? _updatedAt;

    // "Updated 23s ago", kept current by the tick.
    private string UpdatedText()
    {
        var ago = DateTimeOffset.Now - (_updatedAt ?? DateTimeOffset.Now);
        var when = ago.TotalSeconds < 5 ? Loc.T("刚刚", "just now")
            : ago.TotalMinutes < 1 ? Loc.T($"{(int)ago.TotalSeconds} 秒前", $"{(int)ago.TotalSeconds}s ago")
            : ago.TotalHours < 1 ? Loc.T($"{(int)ago.TotalMinutes} 分钟前", $"{(int)ago.TotalMinutes} min ago")
            : _updatedAt!.Value.LocalDateTime.ToString("t");
        return Loc.T("更新于 ", "Updated ") + when;
    }
    // The sources shown (their catalog ids); null is all of them.
    private HashSet<string>? _only;
    private HistoryRange _range = HistoryRange.Days7;
    private (DateTime Start, DateTime End)? _custom;
    // The toolbar chip overrides Settings > Agent speed > Cost for this window; a single chosen source always shows its cost.
    private bool? _subscriptionsChip;
    private bool _subscriptions;
    private enum Metric { Output, Cost, Traffic }
    private Metric _metric;
    private (SourceKind Source, string Model)? _perfModel;
    // The day table's order (newest first by default), the chart's inspected day, and the table rows by date for the chart to reach.
    private HistoryColumn _sortColumn = HistoryColumn.Date;
    private bool _ascending;
    private DateTime? _selectedDay;
    private readonly Dictionary<DateTime, Border> _rowsByDate = [];
    private readonly ScrollViewer _scroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
    private readonly Style _headingStyle;
    // Room between the Agents figures and the model names.
    private static readonly Thickness ModelsGap = new(24, 0, 4, 0);
    private Dictionary<(DateTime Day, string Source), TrafficBytes> _traffic = [];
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

    private bool _subscriptionOnly;

    private sealed record HistorySource(string Id, string Name, string Colour, bool Subscription);
    private sealed record SourceOption(string Name, Brush Swatch, string Tag);

    internal static void Open(App app, IReadOnlyCollection<string>? sources, int? days = null)
    {
        app.EnsureSpeedWatcher();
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
        _p.Apply(Resources);
        _surface = _p.Dark ? "#202020" : "#F5F5F5";
        _card = _p.Dark ? "#292929" : "#FFFFFF";
        _rule = _p.Dark ? "#3D3D3D" : "#DDDDDD";
        Resources["SettingsInput"] = UI.Brush(_p.Dark ? "#2D2D2D" : "#FFFFFF");
        Resources["SettingsInputBorder"] = UI.Brush(_rule);
        Style = (Style)FindResource(typeof(Window));
        _buttonStyle = MakeButtonStyle();
        _headingStyle = MakeButtonStyle(focusRing: false);
        Title = Loc.T("使用历史", "Usage History"); Width = 920; Height = 680; MinWidth = 720; MinHeight = 540;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = new FontFamily("Segoe UI"); Background = UI.Brush(_surface); Foreground = UI.Brush(_p.Primary);
        UseLayoutRounding = true;
        Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/DeckIsland;component/Assets/DeckIsland.ico"));
        SourceInitialized += (_, _) => Native.SettingsChrome.SetTheme(this, _p.Dark);
        _header.Children.Add(Text(Title, 20, bold: true));
        _rangeTitle = Text("", 13);
        _rangeTitle.Margin = new Thickness(0, 3, 0, 14);
        _header.Children.Add(_rangeTitle);
        var root = new DockPanel { Background = Background };
        DockPanel.SetDock(_header, Dock.Top);
        DockPanel.SetDock(_footer, Dock.Bottom);
        root.Children.Add(_header);
        root.Children.Add(_footer);
        _scroll.Content = _page;
        root.Children.Add(_scroll);
        Content = root;
        _tick.Tick += (_, _) =>
        {
            RefreshLiveDay();
            if (_updated is not null && _updatedAt is not null) _updated.Text = UpdatedText();
            if (!_available.SetEquals(_app.AvailableSpeedSources()) ||
                (_span.End >= DateTime.Today && Environment.TickCount64 - _lastRender >= 30_000)) Render();
        };
        // The analysis publishes while it runs, from its own thread: the window follows it.
        EventHandler changed = (_, _) => Dispatcher.BeginInvoke(() => { if (IsLoaded) Render(); });
        _app.SpeedHistoryHub.Changed += changed;
        Closed += (_, _) => _app.SpeedHistoryHub.Changed -= changed;
        _tick.Start();
        Closed += (_, _) => { _tick.Stop(); _open = null; };
    }

    private TextBlock Text(string text, double size, string? colour = null, bool bold = false)
    {
        return UI.Centered(text, size, colour ?? _p.Primary, bold ? FontWeights.SemiBold : null, FontFamily);
    }

    // focusRing: the accent outline while focused; without it only the system's keyboard focus rectangle shows, so a clicked
    // heading does not look pressed.
    private Style MakeButtonStyle(bool focusRing = true)
    {
        var chrome = new FrameworkElementFactory(typeof(Border), "Chrome");
        chrome.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        chrome.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
        chrome.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
        presenter.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        chrome.AppendChild(presenter);
        var template = new ControlTemplate(typeof(Button)) { VisualTree = chrome };
        var hover = new Trigger { Property = IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Border.BackgroundProperty, UI.Brush(_p.Inset), "Chrome"));
        template.Triggers.Add(hover);
        var focus = new Trigger { Property = IsKeyboardFocusedProperty, Value = true };
        focus.Setters.Add(new Setter(Border.BorderBrushProperty, UI.Brush(_p.Accent), "Chrome"));
        focus.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(1), "Chrome"));
        if (focusRing) template.Triggers.Add(focus);
        return new Style(typeof(Button)) { Setters = { new Setter(Control.TemplateProperty, template) } };
    }

    private Button Chip(string text, bool active, Action click, bool filled = false)
    {
        var button = new Button
        {
            Style = _buttonStyle, Content = Text(text, 12, bold: active), Padding = new Thickness(10, 4, 10, 4),
            Background = active || filled ? UI.Brush(_p.Dark ? "#363636" : "#E8E8E8") : Brushes.Transparent,
            Cursor = Cursors.Hand, MinHeight = 24, HorizontalContentAlignment = HorizontalAlignment.Center
        };
        button.Click += (_, _) => click();
        Automation(button, text);
        return button;
    }

    private Border Segment(UIElement row) => new()
    {
        Child = row, BorderThickness = new Thickness(1), BorderBrush = UI.Brush(_rule),
        CornerRadius = new CornerRadius(6), Padding = new Thickness(2), VerticalAlignment = VerticalAlignment.Center
    };

    private Border Card(UIElement content, Thickness? padding = null) => new()
    {
        Child = content, Background = UI.Brush(_card), CornerRadius = new CornerRadius(8),
        Margin = new Thickness(0, 0, 0, 20), Padding = padding ?? new Thickness(16, 14, 16, 12)
    };

    private static void Automation(UIElement element, string name) => System.Windows.Automation.AutomationProperties.SetName(element, name);

    // Rows of the store as the window's day rows: input counts fresh and cached input apart, cost is in dollars.
    private static HistoryDay ToDay(DailyUsage d) => new(DateTime.ParseExact(d.Day, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), PortMonitor.SourceId(d.Source),
        d.Totals.Requests, Math.Max(0, d.Totals.Input - d.Totals.CachedInput - d.Totals.CacheWriteInput), d.Totals.CachedInput, d.Totals.CacheWriteInput, d.Totals.Output,
        (d.Cost?.CostMicroUsd ?? 0) / 1_000_000m, [.. d.Models.OrderByDescending(m => m.Output).Select(m => m.Model)])
    {
        Reasoning = d.Totals.Reasoning, MeasuredOutput = d.MeasuredOutput, MeasuredMs = d.MeasuredMs, Peak = d.Peak, Agents = d.Agents, Unfinalized = d.Unfinalized
    };

    private bool IsSubscription(string id) => _app.Settings.SpeedSubscriptions.Contains(id);

    private void Render()
    {
        _lastRender = Environment.TickCount64;
        _available = _app.AvailableSpeedSources();
        var sources = SpeedSources.Catalog.Where(c => _available.Contains(c.Id))
            .Select(c => new HistorySource(c.Id, c.Name, c.Colour, IsSubscription(c.Id))).ToList();
        var selected = _only?.Where(_available.Contains).ToHashSet();
        if (selected is { Count: 0 }) selected = null;
        var chosen = sources.Where(s => selected is null || selected.Contains(s.Id)).ToList();
        var chosenIds = chosen.Select(s => s.Id).ToHashSet();
        // Only an explicit single-source view shows its API-equivalent cost; All Sources follows the setting even with one source.
        _subscriptions = (_subscriptionsChip ?? _app.Settings.SpeedCountSubscriptions) || selected is { Count: 1 };

        var hub = _app.SpeedHistoryHub;
        var days = hub.Days.Where(d => chosenIds.Contains(PortMonitor.SourceId(d.Source))).ToArray();
        var trafficRows = _app.SpeedTrafficHub.Days.Where(t => t.SampledMs > 0 && t.Source is { } source
            && chosenIds.Contains(PortMonitor.SourceId(source))).ToArray();
        var first = days.Select(d => (DateTime?)IsoDay(d.Day)).Concat(trafficRows.Select(t => (DateTime?)IsoDay(t.Day))).Min();
        _span = UsageHistory.Resolve(_range, DateTime.Today, first, _custom);
        var (start, end) = _span;
        RefreshLiveDay();
        var previous = UsageHistory.Previous(start, end);
        // A single day shows the 7 days ending on it as its trend; any other range, its own days.
        var trendStart = start == end ? start.AddDays(-6) : start;
        var from = new[] { previous.Start, trendStart }.Min();

        _traffic = trafficRows.GroupBy(t => (Day: IsoDay(t.Day), Source: PortMonitor.SourceId(t.Source!.Value)))
            .Where(g => g.Key.Day >= start && g.Key.Day <= end)
            .ToDictionary(g => g.Key, g => new TrafficBytes(g.Sum(t => t.Total(_app.Settings.SpeedTrafficIncludeTools).Rx), g.Sum(t => t.Total(_app.Settings.SpeedTrafficIncludeTools).Tx)));
        var bySource = chosen.ToDictionary(s => s, s => UsageHistory.Merge(days.Where(d => PortMonitor.SourceId(d.Source) == s.Id)
            .Select(ToDay).Where(d => d.Date >= from && d.Date <= end)
            .Select(d => _subscriptions || !s.Subscription ? d : d with { Cost = 0m }), s.Id));
        _code = selected is { Count: 1 } ? selected.First() : "all";
        _rangeUsage = [.. days.Where(d => IsoDay(d.Day) is var date && date >= start && date <= end)];
        var all = UsageHistory.Merge(bySource.Values.SelectMany(rows => rows), _code);
        // The stored peak is of all sources together: a view of fewer sources has none of its own to show.
        var partial = selected is not null && chosen.Count < sources.Count;
        var trafficByDay = _traffic.GroupBy(p => p.Key.Day).ToDictionary(g => g.Key, g => (g.Sum(p => p.Value.Rx), g.Sum(p => p.Value.Tx)));
        _shown = UsageHistory.WithTraffic(all.Where(d => d.Date >= start && d.Date <= end)
            .Select(d => partial ? d with { Peak = null, PeakAtMs = null } : d), trafficByDay, _code);
        if (_selectedDay is { } chosenDay && (chosenDay < start || chosenDay > end)) _selectedDay = null;
        var before = all.Where(d => d.Date >= previous.Start && d.Date <= previous.End).ToList();

        _subscriptionOnly = !_subscriptions && _shown.Count > 0 && chosen.Where(source =>
            bySource[source].Any(d => d.Date >= start)).All(source => source.Subscription);
        _rangeTitle.Text = RangeTitle(start, end);
        var toolbarKey = string.Join("|", sources.Select(s => s.Id)) + ":" + string.Join(",", selected ?? [])
            + ":" + _range + ":" + _subscriptions + ":" + string.Join(",", _app.Settings.SpeedSubscriptions);
        if (_toolbarKey != toolbarKey)
        {
            _toolbarKey = toolbarKey;
            var focusName = Keyboard.FocusedElement is UIElement focused && _header.IsAncestorOf(focused)
                ? System.Windows.Automation.AutomationProperties.GetName(focused) : null;
            if (_header.Children.Count > 2) _header.Children.RemoveAt(2);
            var (toolbar, controls) = Toolbar(sources, selected);
            _header.Children.Add(toolbar);
            if (focusName is not null)
                controls.FirstOrDefault(c => System.Windows.Automation.AutomationProperties.GetName(c) == focusName)?.Focus();
        }
        _footer.Content = Footer();
        // A background refresh rebuilds the page: the focused control is found again by its accessible name.
        var pageFocus = Keyboard.FocusedElement is UIElement inPage && _page.IsAncestorOf(inPage)
            ? System.Windows.Automation.AutomationProperties.GetName(inPage) : null;
        if (!string.IsNullOrEmpty(pageFocus))
            Dispatcher.InvokeAsync(() => FindNamed(_page, pageFocus)?.Focus(), DispatcherPriority.Loaded);
        _rowsByDate.Clear();
        _page.Children.Clear();
        if (_shown.Count == 0 && _traffic.Count == 0)
        {
            _page.Children.Add(Text(hub.State.Kind == HistoryStateKind.Analyzing ? Loc.T("正在分析本机记录…", "Analysing the transcripts on this PC…") : Loc.T("还没有用量记录", "No usage recorded yet"), 14, _p.Secondary));
            return;
        }
        _page.Children.Add(Cards(all, before, trendStart, start, end));
        _page.Children.Add(Card(Chart(bySource, start, end)));
        _page.Children.Add(Card(ModesSection()));
        if (PerfSection(start, end, chosenIds) is { } performance) _page.Children.Add(Card(performance));
        _page.Children.Add(Card(Table(), new Thickness(4)));
    }

    private void RefreshLiveDay()
    {
        var now = DateTimeOffset.Now;
        if (!IsVisible || WindowState == WindowState.Minimized || _span != (now.Date, now.Date)) return;
        var hub = _app.SpeedHistoryHub;
        if (hub.RefreshHandler is null || hub.State.Kind is not (HistoryStateKind.Ready or HistoryStateKind.Failed)) return;
        if (_quietRefresh is { } last && now - last < TimeSpan.FromSeconds(30)) return;

        _quietRefresh = now;
        hub.Refresh();
    }

    private static UIElement? FindNamed(DependencyObject root, string name)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is UIElement { Focusable: true } element && System.Windows.Automation.AutomationProperties.GetName(element) == name) return element;
            if (FindNamed(child, name) is { } found) return found;
        }
        return null;
    }

    private static DateTime IsoDay(string value) => DateTime.ParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture);
    private static string Iso(DateTime day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private string RangeTitle(DateTime start, DateTime end)
    {
        var days = (end - start).Days + 1;
        if (start == end)
        {
            var label = _range == HistoryRange.Today ? Loc.T("今天", "Today") : _range == HistoryRange.Yesterday ? Loc.T("昨天", "Yesterday") : null;
            return (label is null ? "" : label + " · ") + start.ToString("MMM d, yyyy, ddd");
        }
        return start.ToString(start.Year == end.Year ? "MMM d" : "MMM d, yyyy") + " – " + end.ToString("MMM d, yyyy")
            + " · " + Loc.T($"{days} 天", $"{days} days");
    }

    private (FrameworkElement Panel, List<Control> Controls) Toolbar(List<HistorySource> sources, HashSet<string>? selected)
    {
        var controls = new List<Control>();
        var bar = new Grid();
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.ColumnDefinitions.Add(new ColumnDefinition());
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        bar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        bar.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var filters = new StackPanel { Orientation = Orientation.Horizontal };
        var source = new ComboBox { Style = (Style)FindResource("SettingsCombo"), Width = 160, Height = 32, VerticalContentAlignment = VerticalAlignment.Center, FontSize = 12 };
        Automation(source, Loc.T("来源", "Source"));
        source.Resources[new DataTemplateKey(typeof(SourceOption))] = SourceTemplate();
        var all = selected is { Count: > 1 } ? Loc.T("已选来源", "Selected Sources") : Loc.T("全部来源", "All Sources");
        source.Items.Add(new SourceOption(all, AllSourcesSwatch(sources), ""));
        foreach (var item in sources)
            source.Items.Add(new SourceOption(item.Name, UI.Brush(item.Colour), item.Subscription ? "   " + Subscription : ""));
        source.SelectedIndex = selected is { Count: 1 } ? sources.FindIndex(x => selected.Contains(x.Id)) + 1 : 0;
        source.SelectionChanged += (_, _) =>
        {
            var index = source.SelectedIndex;
            if (index >= 0) { _only = index == 0 ? null : [sources[index - 1].Id]; Render(); }
        };
        filters.Children.Add(source);
        controls.Add(source);
        if (sources.Any(x => x.Subscription))
        {
            var check = Chip("", _subscriptions, () => { _subscriptionsChip = !_subscriptions; Render(); });
            check.Content = Glyph("\uE8C7", 14);
            check.Margin = new Thickness(8, 0, 0, 0);
            check.Padding = new Thickness(8, 4, 8, 4);
            check.ToolTip = Loc.T("含订阅费用（API 等价）", "Include subscriptions (API-equivalent)");
            Automation(check, Loc.T("含订阅费用", "Include subscriptions"));
            filters.Children.Add(check);
            controls.Add(check);
        }
        bar.Children.Add(filters);
        var ranges = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var (range, zh, en) in Ranges)
        {
            var button = Chip(Loc.T(zh, en), _range == range, () => { _range = range; _custom ??= (DateTime.Today.AddDays(-6), DateTime.Today); Render(); });
            button.Padding = new Thickness(5, 4, 5, 4);
            ranges.Children.Add(button);
            controls.Add(button);
        }
        var rangeBox = Segment(ranges);
        // Keep the ranges inline while allowing wider labels to fit a compact window.
        var rangeFit = new Viewbox
        {
            Child = rangeBox, StretchDirection = StretchDirection.DownOnly,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 0, 8, 0)
        };
        Grid.SetColumn(rangeFit, 1);
        bar.Children.Add(rangeFit);
        var export = Chip(Loc.T("导出 CSV…", "Export CSV…"), false, ExportCsv);
        AddExportIcon(export, true);
        export.ToolTip = Loc.T("导出 CSV…", "Export CSV…");
        export.VerticalAlignment = VerticalAlignment.Center;
        var exportBox = new Border { Child = export, BorderThickness = new Thickness(1), BorderBrush = UI.Brush(_rule), CornerRadius = new CornerRadius(6), Padding = new Thickness(4, 2, 4, 2), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(exportBox, 2);
        bar.Children.Add(exportBox);
        controls.Add(export);
        if (_range == HistoryRange.Custom)
        {
            var pickers = CustomPickers();
            Grid.SetRow(pickers, 1);
            Grid.SetColumnSpan(pickers, 3);
            bar.Children.Add(pickers);
        }
        source.HorizontalContentAlignment = HorizontalAlignment.Left;
        return (bar, controls);
    }

    private Brush AllSourcesSwatch(List<HistorySource> sources)
    {
        if (sources.Count == 0) return UI.Brush(_p.Accent);
        if (sources.Count == 1) return UI.Brush(sources[0].Colour);

        var center = new Point(1, 1);
        var drawing = new DrawingGroup();
        drawing.Children.Add(new GeometryDrawing(UI.Brush(sources[0].Colour), null, new EllipseGeometry(center, 1, 1)));
        var sweep = 2 * Math.PI / sources.Count;
        Point Edge(int index) => new(1 + Math.Sin(index * sweep), 1 - Math.Cos(index * sweep));
        for (var i = 1; i < sources.Count; i++)
        {
            var wedge = new StreamGeometry();
            using (var path = wedge.Open())
            {
                path.BeginFigure(center, true, true);
                path.LineTo(Edge(i), false, false);
                path.ArcTo(Edge(i + 1), new Size(1, 1), 0, false, SweepDirection.Clockwise, false, false);
            }
            drawing.Children.Add(new GeometryDrawing(UI.Brush(sources[i].Colour), null, wedge));
        }

        var swatch = new DrawingBrush(drawing);
        swatch.Freeze();
        return swatch;
    }

    private DataTemplate SourceTemplate()
    {
        var row = new FrameworkElementFactory(typeof(StackPanel));
        row.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        var dot = new FrameworkElementFactory(typeof(System.Windows.Shapes.Ellipse));
        dot.SetValue(WidthProperty, 9d);
        dot.SetValue(HeightProperty, 9d);
        dot.SetValue(MarginProperty, new Thickness(0, 0, 8, 0));
        dot.SetBinding(System.Windows.Shapes.Shape.FillProperty, new Binding(nameof(SourceOption.Swatch)));
        row.AppendChild(dot);
        var name = new FrameworkElementFactory(typeof(TextBlock));
        name.SetBinding(TextBlock.TextProperty, new Binding(nameof(SourceOption.Name)));
        row.AppendChild(name);
        var badge = new FrameworkElementFactory(typeof(TextBlock));
        badge.SetValue(TextBlock.ForegroundProperty, UI.Brush(_p.Secondary));
        badge.SetValue(TextBlock.FontSizeProperty, 11d);
        badge.SetBinding(TextBlock.TextProperty, new Binding(nameof(SourceOption.Tag)));
        row.AppendChild(badge);
        return new DataTemplate(typeof(SourceOption)) { VisualTree = row };
    }

    private ControlTemplate SubscriptionTemplate()
    {
        var row = new FrameworkElementFactory(typeof(StackPanel));
        row.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
        row.SetValue(BackgroundProperty, Brushes.Transparent);
        var box = new FrameworkElementFactory(typeof(Border), "CheckboxBorder");
        box.SetValue(WidthProperty, 20d);
        box.SetValue(HeightProperty, 20d);
        box.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
        box.SetValue(Border.BorderBrushProperty, UI.Brush(_p.Secondary));
        box.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        box.SetValue(MarginProperty, new Thickness(0, 0, 10, 0));
        box.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        var tick = new FrameworkElementFactory(typeof(TextBlock), "CheckboxTick");
        tick.SetValue(TextBlock.TextProperty, "✓");
        tick.SetValue(TextBlock.ForegroundProperty, UI.Brush(_p.Primary));
        tick.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        tick.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        tick.SetValue(VisibilityProperty, Visibility.Hidden);
        box.AppendChild(tick);
        row.AppendChild(box);
        row.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
        var template = new ControlTemplate(typeof(CheckBox)) { VisualTree = row };
        var check = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
        check.Setters.Add(new Setter(VisibilityProperty, Visibility.Visible, "CheckboxTick"));
        check.Setters.Add(new Setter(Border.BackgroundProperty, UI.Brush(_p.Inset), "CheckboxBorder"));
        template.Triggers.Add(check);
        var focus = new Trigger { Property = IsKeyboardFocusedProperty, Value = true };
        focus.Setters.Add(new Setter(Border.BorderBrushProperty, UI.Brush(_p.Accent), "CheckboxBorder"));
        template.Triggers.Add(focus);
        return template;
    }

    private void AddExportIcon(Button button, bool iconOnly = false)
    {
        var caption = (TextBlock)button.Content;
        button.Content = null;
        var icon = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M 1,6 H 12 M 8,2 L 12,6 L 8,10 M 15,1 V 11"), Stroke = UI.Brush(_p.Primary),
            StrokeThickness = 1, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0)
        };
        if (iconOnly) { icon.Margin = new Thickness(0, 2, 0, 2); button.Content = icon; return; }
        button.Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { icon, caption } };
    }

    private TextBlock Glyph(string glyph, double size, string? colour = null) => new()
    {
        Text = glyph, FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = size,
        Foreground = UI.Brush(colour ?? _p.Primary), VerticalAlignment = VerticalAlignment.Center
    };

    private string Subscription => Loc.T("订阅", "Subscription");

    private static System.Windows.Shapes.Ellipse Dot(string colour, double size = 8) =>
        new() { Fill = UI.Brush(colour), Width = size, Height = size, Margin = new Thickness(0, 0, 8, 0) };

    private UIElement CustomPickers()
    {
        var current = _custom ?? (DateTime.Today.AddDays(-6), DateTime.Today);
        var from = new DatePicker { SelectedDate = current.Start, DisplayDateEnd = DateTime.Today, Width = 130 };
        var to = new DatePicker { SelectedDate = current.End, DisplayDateEnd = DateTime.Today, Width = 130, Margin = new Thickness(6, 0, 10, 0) };
        // The end never falls before the start.
        void Apply() { if (from.SelectedDate is { } a && to.SelectedDate is { } b) { _custom = (a, b < a ? a : b); Render(); } }
        var panel = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
        panel.Children.Add(Text(Loc.T("从", "From") + " ", 12, _p.Secondary)); panel.Children.Add(from);
        panel.Children.Add(Text("  " + Loc.T("到", "To") + " ", 12, _p.Secondary)); panel.Children.Add(to);
        panel.Children.Add(Chip(Loc.T("应用", "Apply"), false, Apply));
        return panel;
    }

    private UIElement Cards(List<HistoryDay> all, List<HistoryDay> before, DateTime trendStart, DateTime start, DateTime end)
    {
        var tiles = new List<Border>();
        var byDay = all.ToDictionary(row => row.Date);
        var sparkColour = _p.Dark ? "#D5D5D5" : "#505050";
        string Compare(double now, double was) => was <= 0 ? "" : ((now - was) / was).ToString("+0%;−0%;0%")
            + (start == end ? Loc.T(" 较前一天", " vs the day before") : Loc.T(" 较前一段", " vs previous period"));
        void Tile(string title, string value, string note, string tip, Func<HistoryDay, double?> pick, string? unit = null, bool showSpark = true, double? missing = 0)
        {
            var spark = new UsageHistorySpark { Margin = new Thickness(0, 7, 0, 5), Height = 20 };
            if (!showSpark) spark.Visibility = Visibility.Collapsed;
            if (showSpark)
                spark.Set(Enumerable.Range(0, (end - trendStart).Days + 1)
                    .Select(i => byDay.TryGetValue(trendStart.AddDays(i), out var row) ? pick(row) : missing), sparkColour);
            var figure = Text(value, 25, bold: true);
            var figureSize = figure.FontSize;
            figure.SizeChanged += (_, _) =>
            {
                if (figure.ActualWidth <= 0 || figure.ActualWidth == double.PositiveInfinity) return;
                var fit = new FormattedText(value, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                    new Typeface(FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), figureSize, Foreground,
                    VisualTreeHelper.GetDpi(figure).PixelsPerDip).WidthIncludingTrailingWhitespace + (unit is null ? 0 : 31);
                figure.FontSize = Math.Clamp(figureSize * figure.ActualWidth / Math.Max(1, fit), 17, figureSize);
            };
            figure.TextTrimming = TextTrimming.CharacterEllipsis;
            figure.Margin = new Thickness(0, 4, 0, 0);
            if (unit is not null) figure.Inlines.Add(new System.Windows.Documents.Run(" " + unit) { FontSize = 12, FontWeight = FontWeights.Normal });
            var caption = Text(note, 12);
            caption.TextTrimming = TextTrimming.CharacterEllipsis;
            caption.TextWrapping = TextWrapping.Wrap;
            caption.MaxHeight = 32;
            if (note.StartsWith('+') || note.StartsWith('−'))
            {
                var space = note.IndexOf(' ');
                caption.Text = "";
                caption.Inlines.Add(new System.Windows.Documents.Run(note[..space]) { Foreground = UI.Brush(note[0] == '+' ? _p.Positive : _p.Negative), FontWeight = FontWeights.SemiBold });
                caption.Inlines.Add(new System.Windows.Documents.Run(note[space..]));
            }
            var label = Text(title, 12);
            label.ToolTip = title;
            label.TextWrapping = TextWrapping.Wrap;
            var stack = new Grid();
            stack.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            stack.ColumnDefinitions.Add(new ColumnDefinition());
            for (var row = 0; row < 4; row++) stack.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            foreach (var (part, row) in new (UIElement, int)[] { (label, 0), (figure, 1), (spark, 2), (caption, 3) })
            {
                Grid.SetRow(part, row);
                Grid.SetColumnSpan(part, 2);
                stack.Children.Add(part);
            }
            var tile = Card(stack);
            tile.SizeChanged += (_, e) =>
            {
                var side = showSpark && e.NewSize.Width >= 300;
                Grid.SetColumnSpan(figure, side ? 1 : 2);
                Grid.SetRow(spark, side ? 1 : 2);
                Grid.SetColumn(spark, side ? 1 : 0);
                Grid.SetColumnSpan(spark, side ? 1 : 2);
                spark.Margin = side ? new Thickness(18, 6, 0, 0) : new Thickness(0, 7, 0, 5);
                spark.Width = side ? 64 : double.NaN;
                spark.HorizontalAlignment = side ? HorizontalAlignment.Right : HorizontalAlignment.Stretch;
            };
            tile.Margin = new Thickness(6, 0, 6, 0);
            tile.MinHeight = 136;
            tile.ToolTip = tip;
            tiles.Add(tile);
        }
        var output = _shown.Sum(d => d.Output);
        var input = _shown.Sum(d => d.Input);
        var requests = _shown.Sum(d => d.Requests);
        var cost = _shown.Sum(d => d.Cost);
        var speed = Speed(_shown);
        var busiest = _shown.MaxBy(d => d.Input);
        Tile(Loc.T("输出 token", "Output tokens"), Count(output), Compare(output, before.Sum(d => d.Output)), output.ToString("N0"), d => d.Output);
        Tile(Loc.T("输入 token（含缓存）", "Input tokens (incl. cache)"), Count(input),
            start == end ? Compare(input, before.Sum(d => d.Input)) : busiest is null ? "" : Loc.T("最高用量日 ", "Busiest day ") + busiest.Date.ToString("MMM d"),
            input.ToString("N0"), d => d.Input);
        Tile(Loc.T("请求", "Requests"), Count(requests), start == end ? Compare(requests, before.Sum(d => d.Requests)) : Loc.T($"活跃 {_shown.Count} 天", $"Active on {_shown.Count} days"),
            requests.ToString("N0"), d => d.Requests);
        Tile(Loc.T("平均速度", "Average speed"), speed?.ToString("0") ?? "–", Compare(speed ?? 0, Speed(before) ?? 0),
            Loc.T("测得输出 ÷ 测得时间", "Measured output ÷ measured time"), Average, speed is null ? null : "tok/s", missing: null);
        var pricedDays = _shown.Count(d => d.Cost > 0);
        Tile(Loc.T("费用（API 等价）", "Cost (API-equivalent)"), _subscriptionOnly ? Subscription : (UnpricedRequests > 0 ? "≥" : "") + Money(cost),
            pricedDays > 0 && start != end ? Money(cost / pricedDays) + Loc.T(" 每天", " per day") : Compare((double)cost, (double)before.Sum(d => d.Cost)),
            Loc.T("按官方 API 标价估算", "Estimated from API list prices"), d => (double)d.Cost, showSpark: !_subscriptionOnly);
        var top = new UniformGrid();
        var bottom = new UniformGrid { Columns = 2, Margin = new Thickness(0, 12, 0, 0) };
        var panel = new StackPanel { Margin = new Thickness(-6, 0, -6, 20), Children = { top, bottom } };
        bool? laidWide = null;
        void Lay(bool wide)
        {
            if (laidWide == wide) return;
            laidWide = wide;
            top.Children.Clear();
            bottom.Children.Clear();
            for (var i = 0; i < tiles.Count; i++)
            {
                (wide || i < 3 ? top : bottom).Children.Add(tiles[i]);
                tiles[i].MinHeight = wide || i < 3 ? 136 : 100;
            }
            top.Columns = wide ? 5 : 3;
            bottom.Visibility = wide ? Visibility.Collapsed : Visibility.Visible;
        }
        Lay(false);
        panel.SizeChanged += (_, e) => Lay(e.NewSize.Width >= 830);
        return panel;
    }

    private static double? Average(HistoryDay day) => day.AverageSpeed;
    private static double? Speed(IEnumerable<HistoryDay> rows) =>
        rows.Sum(d => d.MeasuredMs) is > 0 and var ms ? rows.Sum(d => d.MeasuredOutput) * 1000.0 / ms : null;
    private static string SpeedLabel(double? speed) => speed is { } value ? value.ToString("0") + " tok/s" : "—";
    // Three significant digits like agent-speed: 2.89M, 18.4k, 142M.
    private static string Count(double count) => SpeedFormat.Usage(count);
    // In the display currency of the app (Converter's base) at the last known rate; dollars when no rate is known.
    private string Money(decimal cost)
    {
        var (amount, symbol) = _app.SpeedMoney((double)cost, _app.Settings.ConverterBaseCurrency);
        return App.SpeedAmount(amount.ToString("N2", CultureInfo.CurrentCulture), symbol);
    }

    // Requests of the range whose model has no known price: their cost is not in the figures, so the total is "at least" what it shows.
    private long UnpricedRequests => _rangeUsage.Sum(d => d.Cost?.UnpricedRequests ?? 0);
    private static string Bytes(double bytes) => bytes switch
    {
        >= 1e9 => (bytes / 1e9).ToString("0.##") + " GB",
        >= 1e6 => (bytes / 1e6).ToString("0.##") + " MB",
        >= 1e3 => (bytes / 1e3).ToString("0.##") + " KB",
        _ => bytes.ToString("0") + " B"
    };

    private static string Network(TrafficBytes bytes) => "↓ " + Bytes(bytes.Rx) + " · ↑ " + Bytes(bytes.Tx);
    private static TrafficBytes SumTraffic(IEnumerable<TrafficBytes> values) => values.Aggregate(default(TrafficBytes),
        (total, bytes) => new TrafficBytes(total.Rx + bytes.Rx, total.Tx + bytes.Tx));

    private UIElement Chart(Dictionary<HistorySource, List<HistoryDay>> bySource, DateTime start, DateTime end)
    {
        var stack = new StackPanel();
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
        var sources = bySource.Keys.Where(source => bySource[source].Any(day => day.Date >= start)
            || (_metric == Metric.Traffic && _traffic.Keys.Any(key => key.Source == source.Id)))
            .OrderByDescending(source => bySource[source].Where(d => d.Date >= start).Sum(d => d.Output)).ToArray();
        var title = new DockPanel();
        string[] labels = [Loc.T("每日输出", "Daily output"), Loc.T("费用", "Cost"), Loc.T("流量", "Traffic")];
        var switches = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var metric in Enum.GetValues<Metric>())
            switches.Children.Add(Chip(labels[(int)metric], _metric == metric, () => { _metric = metric; Render(); }));
        var chartTabs = Segment(switches);
        DockPanel.SetDock(chartTabs, Dock.Left);
        title.Children.Add(chartTabs);
        var legend = new WrapPanel { Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        if (start == end)
        {
            legend.Children.Add(Text(Loc.T("按来源", "By source"), 12, bold: true));
            if (end == DateTime.Today)
                legend.Children.Add(new Border { Background = UI.Brush(_rule), CornerRadius = new CornerRadius(8),
                    Margin = new Thickness(10, 0, 0, 0), Padding = new Thickness(6, 1, 6, 1), Child = Text(Loc.T("进行中", "In progress"), 10) });
        }
        else
        {
            foreach (var source in sources)
                legend.Children.Add(new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0), Children =
                    { new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(2), Background = UI.Brush(source.Colour), Margin = new Thickness(0, 0, 6, 0) }, Text(source.Name, 12) } });
        }
        title.Children.Add(legend);
        var detail = _metric == Metric.Traffic && _traffic.Count > 0 ? Network(SumTraffic(_traffic.Values))
            : _metric == Metric.Output && start != end ? Loc.T("━ 平均速度 · tok/s", "━ Average speed · tok/s") : "";
        var detailBlock = Text(detail, 12);
        DockPanel.SetDock(detailBlock, Dock.Right);
        header.Children.Add(detailBlock);
        header.Children.Add(title);
        stack.Children.Add(header);

        double Value(HistorySource source, DateTime date, HistoryDay? row)
        {
            var bytes = _traffic.GetValueOrDefault((date, source.Id));
            return _metric switch
            {
                Metric.Cost => (double)(row?.Cost ?? 0),
                Metric.Traffic => (double)bytes.Rx + bytes.Tx,
                _ => row?.Output ?? 0
            };
        }
        if (_metric == Metric.Traffic && _traffic.Count == 0)
        {
            stack.Children.Add(Text(Loc.T("此范围没有网络测量记录", "No recorded traffic in this range"), 13, _p.Secondary));
            return stack;
        }
        var indexed = sources.ToDictionary(source => source, source => bySource[source].ToDictionary(d => d.Date));
        if (start == end)
        {
            var byModel = _code != "all" && _metric != Metric.Traffic && sources.Length == 1
                && _rangeUsage.Any(d => d.Models.Count > 0);
            if (byModel && legend.Children[0] is TextBlock breakdownTitle)
                breakdownTitle.Text = Loc.T("按模型", "By model");
            var rows = sources.Select(source =>
            {
                var day = indexed[source].GetValueOrDefault(start);
                return (source.Name, source.Colour, source.Subscription, Output: day?.Output ?? 0, Cost: day?.Cost ?? 0,
                    Speed: day?.AverageSpeed, Value: Value(source, start, day));
            });
            if (byModel)
            {
                var source = sources[0];
                rows = _rangeUsage.SelectMany(d => d.Models).GroupBy(m => m.Model).Select(group =>
                {
                    var output = group.Sum(m => m.Output);
                    var cost = !_subscriptions && source.Subscription ? 0 : group.Sum(m => m.Cost?.CostMicroUsd ?? 0) / 1_000_000m;
                    var ms = group.Sum(m => m.MeasuredMs);
                    double? speed = ms > 0 ? group.Sum(m => m.MeasuredOutput) * 1000.0 / ms : null;
                    return (group.Key.Length == 0 ? Loc.T("未知模型", "No model metadata") : group.Key, source.Colour, source.Subscription,
                        output, cost, speed, _metric == Metric.Cost ? (double)cost : output);
                });
            }
            var ordered = rows.OrderByDescending(row => row.Value).ToArray();
            var total = ordered.Sum(row => row.Value);
            var max = ordered.Length > 0 ? ordered[0].Value : 0;
            double[] widths = [154, 0, 76, 88, 56, 104];
            stack.Children.Add(Row(widths, ["", "", Loc.T("输出", "Output"), Loc.T("费用", "Cost"), Loc.T("占比", "Share"), Loc.T("平均速度", "Avg speed")], 26, header: true));
            foreach (var (name, colour, subscription, output, cost, speed, value) in ordered)
            {
                var row = Row(widths, ["", "", Count(output), !_subscriptions && subscription ? Subscription : Money(cost),
                    (total > 0 ? value / total : 0).ToString("0%"), SpeedLabel(speed)], 36);
                var swatch = new DockPanel();
                var dot = Dot(colour);
                DockPanel.SetDock(dot, Dock.Left);
                swatch.Children.Add(dot);
                var label = Text(name, 13);
                label.TextTrimming = TextTrimming.CharacterEllipsis;
                swatch.Children.Add(label);
                Put(row, swatch, 0);
                Put(row, Bar(max > 0 ? value / max : 0, start == DateTime.Today ? UsageHistoryChart.Hatch(colour) : UI.Brush(colour), 10), 1);
                stack.Children.Add(row);
            }
            return stack;
        }

        var points = Enumerable.Range(0, (end - start).Days + 1).Select(offset =>
        {
            var date = start.AddDays(offset);
            var rows = sources.Select(source => (Source: source, Day: indexed[source].GetValueOrDefault(date))).ToArray();
            var parts = rows.Select(x => (x.Source.Colour, Value(x.Source, date, x.Day))).ToArray();
            var speed = _metric == Metric.Output ? Speed(rows.Select(x => x.Day).OfType<HistoryDay>()) : null;
            var usage = UsageHistory.Merge(rows.Select(x => x.Day).OfType<HistoryDay>(), _code).FirstOrDefault();
            var totals = usage is null ? "" : "\n" + Loc.T("输出 ", "Output ") + usage.Output.ToString("N0")
                + " · " + Loc.T("输入 ", "Input ") + usage.Input.ToString("N0")
                + " · " + Loc.T("请求 ", "Requests ") + usage.Requests.ToString("N0");
            var tip = date.ToString("D") + totals + string.Concat(rows.Select((x, i) => parts[i].Item2 > 0
                ? "\n● " + x.Source.Name + "  " + MetricValue(parts[i].Item2) : "")) + (speed is null ? "" : "\n" + SpeedLabel(speed));
            return new UsageHistoryPoint(parts, speed, tip);
        }).ToArray();
        var chart = new UsageHistoryChart(start, points, MetricValue, _p.Secondary, _rule, _p.Primary)
        {
            Height = 254, Focusable = true, FocusVisualStyle = null,
            Selected = _selectedDay is { } day ? (day - start).Days : -1
        };
        chart.SelectionChanged += index => _selectedDay = start.AddDays(index);
        chart.Activated += index => ShowRow(start.AddDays(index));
        Automation(chart, labels[(int)_metric]);
        System.Windows.Automation.AutomationProperties.SetHelpText(chart, Loc.T("用左右方向键查看每天，按 Enter 跳到表格行", "Left and Right inspect each day; Enter goes to its table row"));
        stack.Children.Add(chart);
        return stack;
    }

    private string MetricValue(double value) => _metric switch
    {
        Metric.Cost => Money((decimal)value),
        Metric.Traffic => Bytes(value),
        _ => Count(value)
    };

    private Grid Row(double[] widths, string[] values, double height, bool header = false)
    {
        var row = new Grid { MinHeight = height };
        foreach (var width in widths)
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = width == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(width) });
        for (var i = 0; i < values.Length; i++)
        {
            if (values[i].Length == 0) continue;
            var cell = Text(values[i], header ? 11 : 12, header ? _p.Secondary : _p.Primary, i == 0 && !header);
            cell.TextAlignment = i == 0 ? TextAlignment.Left : TextAlignment.Right;
            cell.TextTrimming = TextTrimming.CharacterEllipsis;
            cell.Margin = new Thickness(0, 0, 4, 0);
            Put(row, cell, i);
        }
        return row;
    }

    private static void Put(Grid row, UIElement element, int col)
    {
        Grid.SetColumn(element, col);
        row.Children.Add(element);
    }

    private Grid Bar(double share, Brush fill, double height)
    {
        var bar = new Grid { Height = height, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 10, 0) };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - share, GridUnitType.Star) });
        var track = new Border { Background = UI.Brush(_p.Dark ? "#333333" : "#EBEBEB"), CornerRadius = new CornerRadius(3) };
        Grid.SetColumnSpan(track, 2);
        bar.Children.Add(track);
        if (share > 0) bar.Children.Add(new Border { Background = fill, CornerRadius = new CornerRadius(3) });
        return bar;
    }

    // Effort or speed over the range and sources, summing models, providers and evidence, in the order of EXECUTION-MODES with the unrecorded
    // bucket last, so the rows add up to the range's totals.
    private UIElement ModesSection()
    {
        var stack = new StackPanel();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 4) };
        var export = Chip(Loc.T("导出模式 CSV…", "Export modes CSV"), false, ExportModesCsv);
        AddExportIcon(export);
        DockPanel.SetDock(export, Dock.Right);
        head.Children.Add(export);
        var switcher = new StackPanel { Orientation = Orientation.Horizontal };
        var title = Text(Loc.T("推理强度与速度", "Effort and speed"), 13, bold: true);
        title.Margin = new Thickness(0, 0, 12, 0);
        switcher.Children.Add(title);
        var tabs = new StackPanel { Orientation = Orientation.Horizontal };
        tabs.Children.Add(Chip(Loc.T("推理强度", "Reasoning effort"), _modeKind == ExecutionModeKind.Effort, () => { _modeKind = ExecutionModeKind.Effort; Render(); }));
        tabs.Children.Add(Chip(Loc.T("速度", "Speed"), _modeKind == ExecutionModeKind.Speed, () => { _modeKind = ExecutionModeKind.Speed; Render(); }));
        switcher.Children.Add(Segment(tabs));
        head.Children.Add(switcher);
        stack.Children.Add(head);

        var groups = _rangeUsage.SelectMany(d => d.Modes).Where(m => m.Kind == _modeKind).GroupBy(m => m.Mode)
            .Select(g => (Mode: g.Key, Requests: g.Sum(m => m.Requests), Output: g.Sum(m => m.Output), Measured: g.Sum(m => m.MeasuredOutput), Ms: g.Sum(m => m.MeasuredMs)))
            .OrderBy(g => g.Mode == "unknown").ThenBy(g => g.Mode, EffortAndSpeed.Order(_modeKind)).ToList();
        var total = Math.Max(1, groups.Sum(g => g.Output));
        double[] widths = [26, 104, 0, 48, 76, 76, 104];
        stack.Children.Add(Row(widths, ["", "", "", "", Loc.T("请求", "Requests"), Loc.T("输出", "Output"), Loc.T("平均速度", "Avg speed")], 22, header: true));
        foreach (var g in groups)
        {
            var unknown = g.Mode == "unknown";
            var share = (double)g.Output / total;
            var label = unknown ? Loc.T("未记录", "Not recorded") : g.Mode == "standard" ? Loc.T("标准", "Standard") : g.Mode;
            var line = Row(widths, ["", "", "", share.ToString("0%"), g.Requests.ToString("N0"), Count(g.Output),
                g.Ms > 0 ? SpeedLabel(g.Measured * 1000.0 / g.Ms) : Loc.T("无测量", "No measurement")], 30);
            Put(line, ModeGlyph(g.Mode, unknown), 0);
            Put(line, Text(label, 13, unknown ? _p.Secondary : _p.Primary, !unknown), 1);
            Put(line, Bar(share, UI.Brush(_p.Dark ? "#CFCFCF" : "#666666"), 6), 2);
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

    private UIElement? PerfSection(DateTime start, DateTime end, HashSet<string> chosenIds)
    {
        var records = _app.SpeedHistoryHub.PerfRecords.Where(r => chosenIds.Contains(PortMonitor.SourceId(r.Source))).ToArray();
        var today = Iso(DateTime.Today);
        var rows = PerfHistory.RangeOf(records, Iso(start), Iso(end)).OrderByDescending(r => r.Pooled.Score).ToArray();
        if (rows.Length == 0) return null;
        var selected = rows.FirstOrDefault(r => (r.Source, r.Model) == _perfModel)
            ?? rows.Where(r => r.Pooled.Score.HasValue).MaxBy(r => r.Pooled.N) ?? rows[0];
        var stack = new StackPanel();
        var heading = Text(Loc.T("性能表现", "Performance") + "  ⓘ", 14, bold: true);
        heading.ToolTip = Loc.T("1000 是参考水平。", "1000 is the reference level.");
        heading.Margin = new Thickness(0, 0, 0, 14);
        stack.Children.Add(heading);
        string Model(PerfRangeRow row) => row.Model.Length > 0 ? row.Model : Loc.T("未知模型", "No model metadata");
        var usual = rows.ToDictionary(r => (r.Source, r.Model), r => PerfHistory.BaselineOf(records, r.Source, r.Model, today));
        var selectedUsual = usual[(selected.Source, selected.Model)];
        var catalog = SpeedSources.Catalog.FirstOrDefault(c => c.Id == PortMonitor.SourceId(selected.Source));
        var colour = catalog.Colour ?? _p.Primary;
        var trendStart = start == end ? end.AddDays(-13) : start;
        var trend = start == end
            ? PerfHistory.RangeOf(records.Where(r => r.Model == selected.Model), Iso(trendStart), Iso(end), selected.Source).FirstOrDefault()?.Trend ?? []
            : selected.Trend;
        var trends = trend.ToDictionary(t => t.Day, t => t.Score);
        var trendHeader = new DockPanel();
        var reference = Text(Loc.T("―  1000 参考", "―  1000 Reference") + (selectedUsual is { } score ? Loc.T("    ╌ 平常 ", "    ╌ Usual ") + score.ToString("N0") : ""), 11, _p.Secondary);
        DockPanel.SetDock(reference, Dock.Right);
        trendHeader.Children.Add(reference);
        trendHeader.Children.Add(Text(Loc.T("每日趋势", "Daily trend") + " · " + Model(selected) + " · " + (catalog.Name ?? PortMonitor.SourceId(selected.Source)), 12));
        stack.Children.Add(trendHeader);
        var series = Enumerable.Range(0, (end - trendStart).Days + 1).Select(offset =>
        {
            var date = trendStart.AddDays(offset);
            var score = trends.GetValueOrDefault(Iso(date));
            return new UsageHistoryPoint([], score, date.ToString("D") + (score is { } value ? " · " + value.ToString("N0") : " · —"));
        }).ToArray();
        var chart = new UsageHistoryChart(trendStart, series, value => value.ToString("N0"), _p.Secondary, _rule, colour, true, selectedUsual)
        {
            Height = 144, Margin = new Thickness(0, 4, 0, 14)
        };
        Automation(chart, Loc.T("每日性能趋势", "Daily performance trend"));
        stack.Children.Add(chart);

        double[] widths = [0, 104, 60, 58, 65, 58, 64, 56, 64, 58, 48];
        var heads = new[] { Loc.T("模型", "Model"), "", Loc.T("平常", "Usual"), Loc.T("计时", "Timed"), Loc.T("输出", "Output"),
            Loc.T("延迟", "Latency"), Loc.T("思考", "Thinking"), Loc.T("节奏", "Pace"), Loc.T("工具耗时", "Tool time"), Loc.T("工具成功", "Tool OK"), Loc.T("缓存", "Cache") };
        var table = new StackPanel { MinWidth = 760 };
        var headRow = Row(widths, heads, 26, header: true);
        // The score column's heading sits over the figures, left of the meters, with its chevron (the rows are sorted by score).
        var perfHead = SortHeading(Loc.T("性能", "Perf"), true, false, true, () => { });
        perfHead.IsHitTestVisible = false; perfHead.Focusable = false;
        perfHead.Margin = new Thickness(0, 0, PerfMeterWidth + 6, 0);
        Put(headRow, perfHead, 1);
        table.Children.Add(headRow);
        table.Children.Add(new Border { Background = UI.Brush(_rule), Height = 1, Margin = new Thickness(0, 0, 0, 3) });
        foreach (var row in rows)
        {
            var id = PortMonitor.SourceId(row.Source);
            var source = SpeedSources.Catalog.FirstOrDefault(c => c.Id == id);
            string Measure(PerfComponentId id, Func<double, string> format) =>
                row.Pooled.Components.FirstOrDefault(c => c.Id == id).Measure is { } value ? format(value) : "—";
            string Duration(double value) => value < 1000 ? value.ToString("0") + " ms" : (value / 1000).ToString("0.0") + " s";
            var line = Row(widths, ["", row.Pooled.Shown?.ToString("N0") ?? "—", usual[(row.Source, row.Model)]?.ToString("N0") ?? "—",
                row.Pooled.N.ToString("N0"), Measure(PerfComponentId.T, v => v.ToString("0") + " tok/s"), Measure(PerfComponentId.L, Duration),
                Measure(PerfComponentId.R, v => v.ToString("0.#") + " tok/s"), Measure(PerfComponentId.N, v => v.ToString("0.0") + "/min"),
                Measure(PerfComponentId.U, Duration), Measure(PerfComponentId.S, v => v.ToString("0%")), Measure(PerfComponentId.H, v => v.ToString("0%"))], 30);
            if (line.Children.OfType<TextBlock>().FirstOrDefault(c => Grid.GetColumn(c) == 1) is { } scoreCell)
                scoreCell.Margin = new Thickness(0, 0, PerfMeterWidth + 10, 0);
            if (row.Pooled.Shown is { } shown) Put(line, PerfMeter(shown), 1);
            var name = new DockPanel();
            var dot = Dot(source.Colour ?? _p.Secondary, 7);
            DockPanel.SetDock(dot, Dock.Left);
            dot.VerticalAlignment = VerticalAlignment.Center;
            name.Children.Add(dot);
            var model = Text(Model(row), 12, bold: true);
            model.Inlines.Add(new System.Windows.Documents.Run("  " + (source.Name ?? id)) { FontSize = 11, FontWeight = FontWeights.Normal, Foreground = UI.Brush(_p.Secondary) });
            if (row.Pooled.Score is null) model.Inlines.Add(new System.Windows.Documents.Run(Loc.T("  样本较少", "  Few samples")) { FontSize = 11, FontWeight = FontWeights.Normal });
            model.TextTrimming = TextTrimming.CharacterEllipsis;
            name.Children.Add(model);
            Put(line, name, 0);
            var active = row == selected;
            var button = Chip(Model(row) + " · " + (source.Name ?? id), active, () => { _perfModel = (row.Source, row.Model); Render(); });
            button.Content = line;
            button.Padding = new Thickness(6, 0, 6, 0);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            if (!active && table.Children.Count % 2 == 1) button.Background = UI.Brush(_p.Dark ? "#303030" : "#F4F4F4");
            table.Children.Add(button);
        }
        stack.Children.Add(HorizontalTable(table));
        var note = Text(Loc.T("每个来源和模型单独计算。参考值依据开发者日志校准。", "Each source and model is pooled on its own. Reference values were calibrated on the developer's logs."), 11, _p.Secondary);
        note.TextWrapping = TextWrapping.Wrap;
        note.Margin = new Thickness(0, 12, 0, 0);
        stack.Children.Add(note);
        return stack;
    }

    private const double PerfMeterWidth = 36;

    // The score's meter as agent-speed's PerfMeterBar draws it: 36 × 4 on a log scale from 250 to 4000, so the reference 1000
    // marked by the tick falls in the middle.
    private FrameworkElement PerfMeter(double score)
    {
        var fill = Math.Clamp(Math.Log2(Math.Max(1, score) / 250) / 4, 0, 1);
        var meter = new Grid { Width = PerfMeterWidth, Height = 8, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0), IsHitTestVisible = false };
        meter.Children.Add(new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = UI.Brush(_p.Dark ? "#3A3A3A" : "#E2E2E2") });
        meter.Children.Add(new Border { Height = 4, Width = Math.Max(4, fill * PerfMeterWidth), CornerRadius = new CornerRadius(2),
            HorizontalAlignment = HorizontalAlignment.Left, Background = UI.Brush(_p.Dark ? "#9AA5E6" : "#5B6BC9") });
        meter.Children.Add(new Border { Width = 1, Background = UI.Brush(_p.Secondary), Opacity = 0.6, HorizontalAlignment = HorizontalAlignment.Center });
        return meter;
    }

    // The chart chose a day: its table row scrolls into view and flashes for 1.2 s, as agent-speed's DailyTable does; a day
    // without a row stays chosen on the chart only.
    private void ShowRow(DateTime day)
    {
        _selectedDay = day;
        if (!_rowsByDate.TryGetValue(day, out var row)) return;
        row.BringIntoView(new Rect(0, -row.ActualHeight * 3, Math.Max(1, row.ActualWidth), row.ActualHeight * 7));
        var rest = row.Background is SolidColorBrush { Color: var c } && c.A > 0 ? c : Colors.Transparent;
        var accent = ((SolidColorBrush)UI.Brush(_p.Accent)).Color;
        var flash = new SolidColorBrush(Color.FromArgb(0x55, accent.R, accent.G, accent.B));
        row.Background = flash;
        flash.BeginAnimation(SolidColorBrush.ColorProperty, new System.Windows.Media.Animation.ColorAnimation(
            rest.A > 0 ? rest : Color.FromArgb(0, accent.R, accent.G, accent.B), TimeSpan.FromSeconds(1.2))
        { EasingFunction = new System.Windows.Media.Animation.CubicEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseIn } });
    }

    // A table that scrolls sideways: the wheel still scrolls the page under it (Shift+wheel scrolls the table).
    private ScrollViewer HorizontalTable(FrameworkElement table)
    {
        var viewer = new ScrollViewer { Content = table, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled };
        viewer.PreviewMouseWheel += (_, e) =>
        {
            e.Handled = true;
            if (Keyboard.Modifiers == ModifierKeys.Shift) { viewer.ScrollToHorizontalOffset(viewer.HorizontalOffset - e.Delta); return; }
            _scroll.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent, Source = _scroll });
        };
        return viewer;
    }

    // A sortable heading as agent-speed draws it: plain text, the chevron beside it only on the sorted column, centred on the
    // text: after it for a left-aligned column, before it for a right-aligned one.
    private Button SortHeading(string heading, bool active, bool ascending, bool right, Action click)
    {
        var text = Text(heading, 11, active ? _p.Primary : _p.Secondary, bold: active);
        var arrow = new TextBlock
        {
            Text = ascending ? "\uE70E" : "\uE70D", FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 8,
            Foreground = UI.Brush(_p.Primary), VerticalAlignment = VerticalAlignment.Center,
            Margin = right ? new Thickness(0, 1, 4, 0) : new Thickness(4, 1, 0, 0), Visibility = active ? Visibility.Visible : Visibility.Collapsed
        };
        var content = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (right) { content.Children.Add(arrow); content.Children.Add(text); } else { content.Children.Add(text); content.Children.Add(arrow); }
        var button = new Button
        {
            Style = _headingStyle, Content = content, Background = Brushes.Transparent, Padding = new Thickness(2, 3, 2, 3), Cursor = Cursors.Hand,
            HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center
        };
        button.Click += (_, _) => click();
        // Named apart from the chart's metric tabs, so focus kept through a refresh never lands on them.
        Automation(button, Loc.T("排序：", "Sort by ") + heading);
        System.Windows.Automation.AutomationProperties.SetHelpText(button, active
            ? Loc.T(ascending ? "升序排列" : "降序排列", ascending ? "Sorted ascending" : "Sorted descending") : "");
        return button;
    }

    private UIElement Table()
    {
        var table = new StackPanel { MinWidth = 1000 };
        double[] widths = [106, 76, 72, 122, 95, 138, 82, 88, 72, 64, 0];
        var headings = new[] { Loc.T("日期", "Date"), Loc.T("请求", "Requests"), Loc.T("输出", "Output"), Loc.T("输入（含缓存）", "Input (incl. cache)"),
            Loc.T("费用", "Cost"), Loc.T("网络", "Network"), Loc.T("缓存命中", "Cache hit"), Loc.T("平均速度", "Avg speed"), Loc.T("峰值", "Peak"), Loc.T("智能体", "Agents"), Loc.T("主要模型", "Top models") };
        var header = Row(widths, [.. headings.Select((h, i) => i == headings.Length - 1 ? h : "")], 33, header: true);
        if (header.Children[^1] is TextBlock modelHeading) { modelHeading.TextAlignment = TextAlignment.Left; modelHeading.Margin = ModelsGap; }
        // Every column but the models sorts by its value: a new column starts descending, the same one again flips the direction.
        foreach (var column in Enum.GetValues<HistoryColumn>())
        {
            Put(header, SortHeading(headings[(int)column], _sortColumn == column, _ascending, column != HistoryColumn.Date, () =>
            {
                _ascending = _sortColumn == column && !_ascending;
                _sortColumn = column;
                Render();
            }), (int)column);
        }
        table.Children.Add(new Border { Child = header, Padding = new Thickness(6, 0, 6, 0), BorderBrush = UI.Brush(_rule), BorderThickness = new Thickness(0, 0, 0, 1) });
        foreach (var day in UsageHistory.Sort(_shown, _sortColumn, _ascending))
        {
            var label = day.Date == DateTime.Today ? Loc.T("今天", "Today") : day.Date == DateTime.Today.AddDays(-1) ? Loc.T("昨天", "Yesterday") : day.Date.ToString("MMM d, ddd");
            var models = string.Join(", ", day.Models.Take(2)) + (day.Models.Count > 2 ? $" +{day.Models.Count - 2}" : "");
            var line = Row(widths, [label, day.Requests.ToString("N0"), Count(day.Output), Count(day.Input), day.Cost == 0 && _subscriptionOnly ? Subscription : Money(day.Cost),
                day.DownloadBytes is { } rx ? Network(new TrafficBytes(rx, day.UploadBytes ?? 0)) : "—",
                day.CacheHitPercent is { } p ? p.ToString("0") + "%" : "—", SpeedLabel(day.AverageSpeed), SpeedLabel(day.Peak), day.Agents.ToString("N0"), models], 32);
            if (line.Children[^1] is TextBlock model && Grid.GetColumn(model) == 10) { model.TextAlignment = TextAlignment.Left; model.Margin = ModelsGap; }
            if (day.PeakAtMs is { } peakAt && line.Children.OfType<TextBlock>().FirstOrDefault(c => Grid.GetColumn(c) == (int)HistoryColumn.Peak) is { } peakCell)
                peakCell.ToolTip = Loc.T("峰值时间 ", "Peak at ") + DateTimeOffset.FromUnixTimeMilliseconds(peakAt).LocalDateTime.ToString("t");
            var background = table.Children.Count % 2 == 0 ? UI.Brush(_p.Dark ? "#323232" : "#F4F4F4") : Brushes.Transparent;
            var border = new Border { Child = line, Padding = new Thickness(6, 0, 6, 0), Background = background, CornerRadius = new CornerRadius(4) };
            Automation(border, Iso(day.Date));
            _rowsByDate[day.Date] = border;
            table.Children.Add(border);
        }
        return HorizontalTable(table);
    }

    private UIElement Footer()
    {
        var row = new DockPanel();
        var state = _app.SpeedHistoryHub.State;
        var quiet = state.Kind == HistoryStateKind.Analyzing && _quietRefresh is { } requested
            && DateTimeOffset.Now - requested < TimeSpan.FromMinutes(2) && _updatedAt.HasValue;
        if (!quiet) _updatedAt = state.Kind == HistoryStateKind.Ready ? state.UpdatedAt ?? DateTimeOffset.Now : null;
        var status = state.Kind switch
        {
            HistoryStateKind.Analyzing when quiet => UpdatedText(),
            HistoryStateKind.Analyzing => Loc.T($"正在分析… {Math.Round(state.Progress * 100)}%（{state.FilesDone}/{state.FilesTotal} 个文件）", $"Analysing… {Math.Round(state.Progress * 100)}% ({state.FilesDone}/{state.FilesTotal} files)"),
            HistoryStateKind.Ready => UpdatedText(),
            HistoryStateKind.Failed => Loc.T("分析失败 ", "Analysis failed ") + state.Error,
            _ => Loc.T("等待分析", "Waiting to analyse")
        };
        _updated = Text(status, 12, _p.Secondary);
        DockPanel.SetDock(_updated, Dock.Left);
        row.Children.Add(_updated);
        if (_app.SpeedTrafficHub.Since is { } since)
        {
            var traffic = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(18, 0, 0, 0) };
            traffic.Children.Add(Glyph("\uE7F4", 12, _p.Secondary));
            traffic.Children.Add(Text(Loc.T(" 已记录网络流量，自 ", "  Network traffic recorded since ") + IsoDay(since).ToString("MMM d"), 12, _p.Secondary));
            DockPanel.SetDock(traffic, Dock.Left);
            row.Children.Add(traffic);
        }
        if (UnpricedRequests > 0 && !_subscriptionOnly)
        {
            var notice = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(18, 0, 0, 0) };
            notice.Children.Add(new TextBlock { Text = "ⓘ", FontSize = 12, Foreground = UI.Brush(_p.Secondary), Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            notice.Children.Add(Text(Loc.T($"{UnpricedRequests:N0} 个请求的模型没有已知价格，未计入费用", $"{UnpricedRequests:N0} requests with unknown model prices aren't in the cost"), 12, _p.Secondary));
            var show = Chip(Loc.T("查看", "Show"), false, ShowUnpriced);
            show.Margin = new Thickness(6, 0, 0, 0); show.Padding = new Thickness(6, 0, 6, 0); show.MinHeight = 0; show.Height = 20;
            notice.Children.Add(show);
            DockPanel.SetDock(notice, Dock.Left);
            row.Children.Add(notice);
        }
        var code = _app.Settings.ConverterBaseCurrency;
        if (code != "USD" && _app.Rates.UpdatedAt is { } rateDate)
        {
            var rate = Text(Loc.T("按 ", "Converted at the rate of ") + rateDate.LocalDateTime.ToString("d", CultureInfo.CurrentCulture) + Loc.T(" 的汇率换算", ""), 12, _p.Secondary);
            rate.Margin = new Thickness(12, 0, 0, 0);
            DockPanel.SetDock(rate, Dock.Right);
            row.Children.Add(rate);
        }
        var privacy = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(14, 0, 0, 0), Background = Brushes.Transparent,
            ToolTip = Loc.T("仅保存每日总计及模型性能数据。", "Only daily totals and each model's daily performance figures are kept.") };
        privacy.Children.Add(Glyph("\uE72E", 12, _p.Secondary));
        privacy.Children.Add(Text(Loc.T(" 仅总计", "  Totals only"), 12, _p.Secondary));
        DockPanel.SetDock(privacy, Dock.Right);
        row.Children.Insert(0, privacy);
        row.Children.Add(new Border());
        return new Border { Child = row, BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = UI.Brush(_rule), Padding = new Thickness(24, 9, 24, 9) };
    }

    // The models of the range without a known price, with their requests.
    private void ShowUnpriced()
    {
        var facts = _rangeUsage.SelectMany(d => d.Unpriced.Facts).GroupBy(f => f.Fact).Select(g => (Fact: g.Key, Requests: g.Sum(f => f.Requests))).OrderByDescending(g => g.Requests).Take(25).ToList();
        var lines = facts.Select(f => (f.Fact.Model.Length == 0 ? Loc.T("未知模型", "unknown model") : f.Fact.Model) + (f.Fact.Provider is { } provider ? " (" + provider + ")" : "") + (f.Fact.Fast ? " · fast" : "") + " — " + f.Requests.ToString("N0") + " " + Loc.T("个请求", "requests")).ToList();
        var noData = _rangeUsage.Sum(d => d.Unpriced.NoCostData);
        if (noData > 0) lines.Add(Loc.T("没有费用数据的请求：", "Requests without cost data: ") + noData.ToString("N0"));
        MessageBox.Show(this, string.Join(Environment.NewLine, lines), Loc.T("未计价的请求", "Requests without a price"), MessageBoxButton.OK, MessageBoxImage.Information);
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
