using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using DeckIsland.Core;

namespace DeckIsland;

internal enum ScreenTimeGrouping { Apps, Categories }

internal sealed class ScreenTimeViewState
{
    // Null until the page is first shown: it then opens on 30 days when past days are kept, else on today.
    public ScreenTimeRange? Range { get; set; }
    // The day the Day view shows, and the last day of the week the Week view shows (null: the latest).
    public DateOnly? Date { get; set; }
    public DateOnly? End { get; set; }
    public bool Compare { get; set; }
    public ScreenTimeGrouping Grouping { get; set; }
    public void Open(ScreenTimeRange range, DateOnly? date = null) { Range = range; if (date is not null) Date = date; }
}

// The Screen Time page: one toolbar (date steps, a quiet summary, Compare, Day / Week / 30d), the chart right under it, and the
// period's apps. It shows only what the tracker stores (ScreenTime, ScreenTimeExtras): foreground time with input in the last two
// minutes, per day, per hour and per app, for the last ScreenTime.KeepDays days. Idle time and media playback are not measured, so
// neither is shown.
internal sealed class ScreenTimeView : ScrollViewer
{
    private const int TopApps = 6;
    internal const string Mint = "#3AD6A0", Lavender = "#B4A3FF";
    private readonly ScreenTimeViewState _state;
    private readonly Func<DeckSettings, string, ImageSource?> _icon;
    private DeckSettings _settings = null!;
    private PanelLook _look = null!;
    private ScreenTimeReport _report = null!;
    private DateTime _now;
    private static string InProgress => Loc.T("进行中", "in progress");
    private static string NoRecord => Loc.T("无记录", "No record");
    private static string OtherApps => Loc.T("其他应用", "Other apps");
    private static string Unattributed => Loc.T("未归类时间", "Unattributed time");

    public ScreenTimeView(ScreenTimeViewState state, DeckSettings settings, DateTime now, PanelLook look,
        Func<DeckSettings, string, ImageSource?> icon)
    {
        _state = state;
        _icon = icon;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Focusable = false;
        ScrollChanged += (_, e) =>
        {
            if (e.Source == this && e.ViewportHeightChange != 0) _fitHeight?.Invoke();
        };
        Refresh(settings, now, look);
    }

    public void Refresh(DeckSettings settings, DateTime now, PanelLook look)
    {
        _settings = settings;
        _look = look;
        _now = now;
        _report = new(settings, now);
        _state.Range ??= settings.ScreenTimeHistory.Count > 0 ? ScreenTimeRange.Month : ScreenTimeRange.Day;
        Build();
    }

    // What one range shows: the toolbar's summary, the chart's columns and scale, and the days whose apps are listed.
    private sealed record Period(string Label, int? Total, string Note, ScreenTimeColumn[] Columns, bool Hourly, bool CanCompare,
        string? Message, IReadOnlyList<DateOnly> Days, string CurrentKey, string PriorKey, DateOnly? Previous, DateOnly? Next, bool Latest);

    private Action? _fitHeight;

    private void Build(string? focus = null)
    {
        var range = _state.Range ?? ScreenTimeRange.Day;
        var period = range == ScreenTimeRange.Day ? DayPeriod() : RangePeriod(range);
        bool compare = period.CanCompare && _state.Compare;
        var root = new StackPanel { Margin = new Thickness(0, 3, 0, 3) };
        root.Children.Add(Toolbar(range, period, compare));
        var graph = new StackPanel();
        if (period.Message is { } message)
        {
            var empty = Text(message, 12, secondary: true);
            empty.TextWrapping = TextWrapping.Wrap;
            empty.Margin = new Thickness(0, 22, 0, 22);
            graph.Children.Add(empty);
        }
        else
        {
            graph.Children.Add(Chart(period, compare));
            var legend = Legend(period, compare);
            if (legend.Children.Count > 0) graph.Children.Add(legend);
        }
        var apps = new StackPanel();
        AddApps(apps, period.Days);
        var body = new Grid { Children = { graph, apps } };
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(7, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        // Keep both panels readable when the island is resized to its smallest widths.
        void ArrangePanels(double width)
        {
            bool split = width >= 600;
            Grid.SetColumnSpan(graph, split ? 1 : 2);
            Grid.SetColumn(apps, split ? 1 : 0);
            Grid.SetColumnSpan(apps, split ? 1 : 2);
            Grid.SetRow(apps, split ? 0 : 1);
            graph.Margin = new Thickness(0, 0, split ? 16 : 0, 0);
            apps.Margin = new Thickness(0, split ? 6 : 14, 0, 0);
        }
        ArrangePanels(ActualWidth);
        body.SizeChanged += (_, e) => { if (e.WidthChanged) ArrangePanels(e.NewSize.Width); };
        // Fill the panel below the toolbar, leaving space for the legend and grouping controls.
        _fitHeight = () =>
        {
            double available = ViewportHeight - root.Children[0].DesiredSize.Height - root.Margin.Top - root.Margin.Bottom - 2;
            if (graph.Children[0] is ScreenTimeChart chart)
                chart.Height = Math.Max(158, available - 4 - (graph.Children.Count > 1 ? graph.Children[1].DesiredSize.Height : 0));
            if (apps.Children.OfType<ScrollViewer>().FirstOrDefault() is { } list)
                list.MaxHeight = Math.Max(160, available - apps.Margin.Top - apps.Children[0].DesiredSize.Height);
        };
        body.Loaded += (_, _) => _fitHeight();
        root.Children.Add(body);
        Content = root;
        if (focus is not null) { UpdateLayout(); FocusWithin(root, focus); }
    }

    private static bool FocusWithin(DependencyObject node, string tag)
    {
        if (node is FrameworkElement { Focusable: true, IsEnabled: true, Tag: string value } element && value == tag) return element.Focus();
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            if (FocusWithin(VisualTreeHelper.GetChild(node, i), tag)) return true;
        return false;
    }

    private Period DayPeriod()
    {
        var date = _report.Clamp(_state.Date ?? _report.Today);
        _state.Date = date;
        bool today = date == _report.Today;
        var reading = _report.Read(date);
        var priorDay = _report.PriorDay(date);
        var prior = priorDay is { } earlier ? _report.Read(earlier) : null;
        bool hourly = reading.Hours.Count == 24;
        // Only full hours are stored: today is compared up to the start of the current hour, and not at all before 01:00.
        bool canCompare = hourly && prior is { Hours.Count: 24 } && !(today && _now.Hour == 0);
        bool compare = canCompare && _state.Compare;
        string priorName = priorDay is { } p ? DayName(p) : "";
        var columns = Enumerable.Range(0, 24).Select(hour =>
        {
            int seconds = hourly ? reading.Hours[hour] : 0;
            var kind = today && hour > _now.Hour ? ScreenTimeColumnKind.Future
                : today && hour == _now.Hour ? ScreenTimeColumnKind.Partial
                : seconds == 0 ? ScreenTimeColumnKind.Zero : ScreenTimeColumnKind.Recorded;
            int? before = compare && !(today && hour >= _now.Hour) ? prior!.Hours[hour] : null;
            string title = kind == ScreenTimeColumnKind.Partial ? $"{Clock(hour)}–{Time(_now)}" : $"{Clock(hour)}–{Clock(hour + 1)}";
            return new ScreenTimeColumn(HourTick(hour), title, seconds, before, kind, kind == ScreenTimeColumnKind.Partial ? Loc.T("目前", "so far") : "",
                priorName, null, null);
        }).ToArray();
        string label = today ? Loc.T("今天", "Today") : date == _report.Today.AddDays(-1) ? Loc.T("昨天", "Yesterday") : DayName(date);
        string? message = reading.Total is null ? Loc.T("这一天没有屏幕使用时间记录。", "No Screen Time recorded for this date.")
            : !hourly ? reading.Total == 0 ? Loc.T("这一天记录的使用时长为零。", "Zero tracked time for this date.")
                : Loc.T("这一天没有保留每小时记录。", "Hourly detail isn't kept for this date.")
            : null;
        var previous = _report.Clamp(date.AddDays(-1));
        var next = _report.Clamp(date.AddDays(1));
        return new Period(label, reading.Total, "", columns, true, canCompare, message, [date],
            today ? Loc.T("今天", "Today") : DayName(date),
            priorName + (today ? Loc.T($" {Clock(_now.Hour)} 前", $" to {Clock(_now.Hour)}") : ""),
            previous == date ? null : previous, next == date ? null : next, today);
    }

    private Period RangePeriod(ScreenTimeRange range)
    {
        var end = _report.LastDay(range, range == ScreenTimeRange.Week ? _state.End ?? _report.Today : _report.Today);
        if (range == ScreenTimeRange.Week) _state.End = end;
        var days = _report.Days(range, end);
        var comparisons = range == ScreenTimeRange.Week ? days.Select(day => _report.Compare(day.Date)).ToArray() : new ScreenTimeComparison?[days.Length];
        bool canCompare = comparisons.Any(comparison => comparison is not null);
        bool compare = canCompare && _state.Compare;
        var columns = days.Select((day, i) =>
        {
            bool today = day.Date == _report.Today;
            var kind = day.Seconds is null ? ScreenTimeColumnKind.Missing : today ? ScreenTimeColumnKind.Partial
                : day.Seconds == 0 ? ScreenTimeColumnKind.Zero : ScreenTimeColumnKind.Recorded;
            var comparison = compare ? comparisons[i] : null;
            int? seconds = day.Seconds;
            string note = today ? InProgress : "";
            string priorTitle = _report.PriorDay(day.Date) is { } p ? DayName(p) : "";
            // Today against its earlier day: both cut at the same hour, so the columns compare like with like.
            if (comparison is { CutHour: { } cut })
            {
                seconds = comparison.Seconds;
                note = Loc.T($"{Clock(cut)} 前", $"to {Clock(cut)}");
                priorTitle += Loc.T($" {Clock(cut)} 前", $" to {Clock(cut)}");
            }
            string tick = range == ScreenTimeRange.Week ? day.Date.ToString(Loc.T("ddd d", "ddd d"), Loc.Culture) : day.Date.Day.ToString(CultureInfo.InvariantCulture);
            string? month = i == 0 || day.Date.Day == 1 ? day.Date.ToString(Loc.T("M月", "MMM"), Loc.Culture) : null;
            return new ScreenTimeColumn(tick, DayName(day.Date) + (today ? "  ·  " + Loc.T("今天", "today") : ""), seconds,
                comparison?.PriorSeconds, kind, note, priorTitle, day.Date, month);
        }).ToArray();
        bool latest = end == _report.Today;
        string label = latest ? range == ScreenTimeRange.Week ? Loc.T("最近 7 天", "Last 7 days") : Loc.T("最近 30 天", "Last 30 days")
            : $"{ShortDate(days[0].Date)} – {ShortDate(end)}";
        int missing = days.Count(day => day.Seconds is null);
        string note = missing == 0 ? "" : Loc.T($"{missing} 天无记录", missing == 1 ? "1 day without a record" : $"{missing} days without a record");
        int? total = days.Any(day => day.Seconds.HasValue) ? days.Sum(day => day.Seconds ?? 0) : null;
        DateOnly? previous = null, next = null;
        if (range == ScreenTimeRange.Week)
        {
            var back = _report.LastDay(range, end.AddDays(-7));
            var forward = _report.LastDay(range, end.AddDays(7));
            previous = back == end ? null : back;
            next = forward == end ? null : forward;
        }
        return new Period(label, total, note, columns, false, canCompare, null, [.. days.Select(day => day.Date)],
            $"{ShortDate(days[0].Date)} – {ShortDate(end)}", $"{ShortDate(days[0].Date.AddDays(-7))} – {ShortDate(end.AddDays(-7))}",
            previous, next, latest);
    }

    private FrameworkElement Toolbar(ScreenTimeRange range, Period period, bool compare)
    {
        var bar = new DockPanel { Margin = new Thickness(0, 0, 0, 6), MinHeight = 32 };
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(right, Dock.Right);
        if (period.CanCompare) right.Children.Add(CompareToggle(compare));
        right.Children.Add(Ranges(range));
        bar.Children.Add(right);

        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        // 30 days is the whole history, so only Day and Week step through dates.
        if (range != ScreenTimeRange.Month)
            foreach (int direction in new[] { -1, 1 })
            {
                var target = direction < 0 ? period.Previous : period.Next;
                string name = range == ScreenTimeRange.Day
                    ? direction < 0 ? Loc.T("前一天", "Previous day") : Loc.T("后一天", "Next day")
                    : direction < 0 ? Loc.T("上一周", "Previous week") : Loc.T("下一周", "Next week");
                string tag = direction < 0 ? "previous" : "next";
                var stroke = new Pen(UI.Brush(_look.Primary), 1.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
                var glyph = new Image { Width = 8, Height = 12,
                    Source = new DrawingImage(new GeometryDrawing(null, stroke, Geometry.Parse(direction < 0 ? "M 5,0 L 0,5 L 5,10" : "M 0,0 L 5,5 L 0,10"))) };
                var arrow = ActionButton(name, glyph, () =>
                {
                    if (target is not { } day) return;
                    if (range == ScreenTimeRange.Day) _state.Date = day; else _state.End = day;
                    Build(tag);
                });
                arrow.Width = 30;
                arrow.Height = 30;
                arrow.IsEnabled = target is not null;
                arrow.Tag = tag;
                left.Children.Add(arrow);
            }
        var summary = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(range == ScreenTimeRange.Month ? 0 : 8, 0, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 13, Foreground = UI.Brush(_look.Primary) };
        summary.Inlines.Add(new Run(period.Label) { FontWeight = FontWeights.SemiBold });
        summary.Inlines.Add(new Run("  ·  ") { Foreground = UI.Brush(_look.Secondary) });
        summary.Inlines.Add(new Run(period.Total is { } total ? Duration(total) : "—"));
        if (period.Note.Length > 0) summary.Inlines.Add(new Run("  ·  " + period.Note) { Foreground = UI.Brush(_look.Secondary), FontSize = 12 });
        summary.ToolTip = Loc.T("记录前台应用的使用时间；无键盘或鼠标输入超过两分钟后停止记录。",
            "Counts the app in front while you use the keyboard or mouse; stops after two minutes without input.");
        left.Children.Add(summary);
        if (!period.Latest)
        {
            var label = Text(Loc.T("今天", "Today"), 12, secondary: true);
            var back = ActionButton(Loc.T("回到今天", "Back to today"), label, () =>
            {
                if (range == ScreenTimeRange.Day) _state.Date = _report.Today; else _state.End = null;
                Build("today");
            });
            back.Padding = new Thickness(8, 4, 8, 4);
            back.Margin = new Thickness(6, 0, 0, 0);
            back.Tag = "today";
            left.Children.Add(back);
        }
        bar.Children.Add(left);
        return bar;
    }

    private FrameworkElement CompareToggle(bool on)
    {
        var glyph = new Image { Width = 11, Height = 11, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center,
            Source = new DrawingImage(new DrawingGroup { Children =
            {
                new GeometryDrawing(UI.Brush(_look.Readable(Lavender)), null, new RectangleGeometry(new Rect(0, 4, 4, 7), 1, 1)),
                new GeometryDrawing(UI.Brush(_look.Readable(Mint)), null, new RectangleGeometry(new Rect(6, 0, 4, 11), 1, 1))
            } }) };
        var toggle = new ToggleButton
        {
            Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { glyph, Text(Loc.T("对比", "Compare"), 12) } },
            IsChecked = on, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 0),
            Background = on ? UI.Brush(_look.FillSelected) : Brushes.Transparent,
            BorderBrush = UI.Brush(on ? _look.Readable(Lavender) : _look.Hairline),
            Template = ControlChrome(typeof(ToggleButton), 7), Tag = "compare", VerticalAlignment = VerticalAlignment.Center
        };
        AutomationProperties.SetName(toggle, Loc.T("与上一周期对比", "Compare with the previous period"));
        toggle.Click += (_, _) => { _state.Compare = !on; Build("compare"); };
        return toggle;
    }

    private FrameworkElement Ranges(ScreenTimeRange current)
    {
        var ranges = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (range, name) in new[] { (ScreenTimeRange.Day, Loc.T("天", "Day")), (ScreenTimeRange.Week, Loc.T("周", "Week")),
            (ScreenTimeRange.Month, Loc.T("30 天", "30d")) })
        {
            bool on = current == range;
            var segment = new RadioButton { GroupName = "ScreenTimeRange", Content = Text(name, 12, on), IsChecked = on,
                Padding = new Thickness(11, 4, 11, 4), MinHeight = 26,
                Background = on ? UI.Brush(_look.FillSelected) : Brushes.Transparent,
                BorderBrush = Brushes.Transparent, Template = ControlChrome(typeof(RadioButton), 6), Tag = range.ToString() };
            AutomationProperties.SetName(segment, range == ScreenTimeRange.Month ? Loc.T("30 天", "30 days") : name);
            segment.Click += (_, _) =>
            {
                if (_state.Range == range) return;
                _state.Range = range;
                if (range == ScreenTimeRange.Week) _state.End = null;
                Build(range.ToString());
            };
            ranges.Children.Add(segment);
        }
        return new Border { Background = UI.Brush(_look.Fill), CornerRadius = new CornerRadius(8), Padding = new Thickness(2), Child = ranges,
            VerticalAlignment = VerticalAlignment.Center };
    }

    private FrameworkElement Chart(Period period, bool compare)
    {
        int peak = period.Columns.Max(column => Math.Max(column.Seconds ?? 0, column.Prior ?? 0));
        int maximum;
        string[] labels;
        if (period.Hourly)
        {
            maximum = 3600;
            labels = ["0", "20", "40", Loc.T("60 分", "60 min")];
        }
        else
        {
            int[] steps = [20, 30, 60, 120, 180, 240, 360, 480];
            int step = peak == 0 ? 60 : steps.FirstOrDefault(minutes => minutes * 3 * 60 >= peak, 480);
            maximum = step * 3 * 60;
            labels = [.. Enumerable.Range(0, 4).Select(tick => AxisDuration(tick * step))];
        }
        var chart = new ScreenTimeChart(period.Columns, maximum, labels, compare, period.Hourly, _look, seconds => Duration(seconds),
            period.Hourly ? null : day =>
            {
                _state.Range = ScreenTimeRange.Day;
                _state.Date = day;
                Build("chart");
            })
        { Height = 158, Margin = new Thickness(0, 4, 0, 0), Tag = "chart" };
        AutomationProperties.SetName(chart, Loc.T("屏幕使用时间图表。左右方向键查看", "Screen Time chart. Left and right arrows inspect")
            + (period.Hourly ? Loc.T("每小时。", " hours.") : Loc.T("每天，Enter 打开当天。", " days; Enter opens a day.")));
        return chart;
    }

    private WrapPanel Legend(Period period, bool compare)
    {
        var legend = new WrapPanel { Margin = new Thickness(42, 2, 0, 0) };
        var kinds = period.Columns.Select(column => column.Kind).ToHashSet();
        if (compare)
        {
            legend.Children.Add(Key(period.CurrentKey, _look.Readable(Mint), KeyMark.Solid));
            legend.Children.Add(Key(period.PriorKey, _look.Readable(Lavender), KeyMark.Solid));
        }
        if (kinds.Contains(ScreenTimeColumnKind.Partial)) legend.Children.Add(Key(Loc.T("进行中", "In progress"), _look.Readable(Mint), KeyMark.Outline));
        if (kinds.Contains(ScreenTimeColumnKind.Missing)) legend.Children.Add(Key(NoRecord, _look.Secondary, KeyMark.Dash));
        if (!period.Hourly && kinds.Contains(ScreenTimeColumnKind.Zero)) legend.Children.Add(Key(Loc.T("已记录的零使用", "Recorded zero"), _look.Secondary, KeyMark.Dot));
        return legend;
    }

    private void AddApps(StackPanel root, IReadOnlyList<DateOnly> days)
    {
        var totals = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int tracked = 0;
        foreach (var day in days)
        {
            var reading = _report.Read(day);
            if (reading.Total is not { } total) continue;
            tracked += total;
            foreach (var (name, seconds) in reading.Apps) totals[name] = totals.GetValueOrDefault(name) + seconds;
        }
        int unattributed = Math.Max(0, tracked - totals.Values.Sum());

        root.Children.Add(Groupings());
        if (tracked == 0)
        {
            var none = Text(Loc.T("这段时间没有应用记录。", "No apps recorded in this period."), 12, secondary: true);
            none.Margin = new Thickness(0, 6, 0, 0);
            root.Children.Add(none);
            return;
        }

        var rows = new List<(string Name, int Seconds, ImageSource? Icon)>();
        if (_state.Grouping == ScreenTimeGrouping.Categories)
        {
            foreach (var group in totals.GroupBy(app => ScreenTimeExtras.Category(app.Key)).OrderByDescending(group => group.Sum(app => app.Value)))
                rows.Add((group.Key == ScreenCategory.Other ? Loc.T("未分类", "Uncategorized") : ScreenTimeExtras.Name(group.Key), group.Sum(app => app.Value), null));
        }
        else
        {
            var ordered = totals.OrderByDescending(app => app.Value).ThenBy(app => app.Key, StringComparer.OrdinalIgnoreCase).ToList();
            foreach (var (name, seconds) in ordered.Take(TopApps)) rows.Add((name, seconds, _icon(_settings, name)));
            int rest = ordered.Skip(TopApps).Sum(app => app.Value);
            if (rest > 0) rows.Add((OtherApps, rest, null));
        }
        if (unattributed > 0) rows.Add((Unattributed, unattributed, null));
        var list = new StackPanel();
        AutomationProperties.SetName(list, _state.Grouping == ScreenTimeGrouping.Categories ? Loc.T("类别", "Categories") : Loc.T("应用", "Apps"));
        for (int i = 0; i < rows.Count; i++) list.Children.Add(Row(rows[i].Name, rows[i].Seconds, tracked, rows[i].Icon, i == 0));
        root.Children.Add(new ScrollViewer
        {
            Content = list, MaxHeight = 160, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false
        });
    }

    private FrameworkElement Groupings()
    {
        var choices = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (grouping, name) in new[] { (ScreenTimeGrouping.Apps, Loc.T("应用", "Apps")), (ScreenTimeGrouping.Categories, Loc.T("类别", "Categories")) })
        {
            bool on = _state.Grouping == grouping;
            var choice = new RadioButton { GroupName = "ScreenTimeGrouping", Content = Text(name, 12, on, secondary: !on), IsChecked = on,
                Padding = new Thickness(8, 3, 8, 3), MinHeight = 24, Background = on ? UI.Brush(_look.Fill) : Brushes.Transparent,
                BorderBrush = Brushes.Transparent, Template = ControlChrome(typeof(RadioButton), 6), Tag = "group-" + grouping };
            AutomationProperties.SetName(choice, name);
            choice.Click += (_, _) =>
            {
                if (_state.Grouping == grouping) return;
                _state.Grouping = grouping;
                Build("group-" + grouping);
            };
            choices.Children.Add(choice);
        }
        return choices;
    }

    private FrameworkElement Row(string name, int seconds, int tracked, ImageSource? icon, bool first)
    {
        double share = seconds * 100.0 / tracked;
        string percent = share < 1 ? "<1%" : $"{Math.Round(share):0}%";
        var row = new DockPanel { Height = 30 };
        var pct = Text(percent, 12, secondary: true);
        pct.Width = 34;
        pct.TextAlignment = TextAlignment.Right;
        DockPanel.SetDock(pct, Dock.Right);
        row.Children.Add(pct);
        var time = Text(Duration(seconds), 12, true);
        DockPanel.SetDock(time, Dock.Right);
        row.Children.Add(time);
        FrameworkElement mark = icon is not null
            ? new Image { Source = icon, Width = 16, Height = 16 }
            : new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(4), Background = UI.Brush(_look.Fill),
                Child = new TextBlock { Text = name.Length > 0 ? name[..1].ToUpper(Loc.Culture) : "", FontSize = 9, FontWeight = FontWeights.SemiBold,
                    Foreground = UI.Brush(_look.Secondary), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        mark.VerticalAlignment = VerticalAlignment.Center;
        mark.Margin = new Thickness(0, 0, 9, 0);
        row.Children.Add(mark);
        var label = Text(name, 12);
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        label.Margin = new Thickness(0, 0, 5, 0);
        label.ToolTip = name;
        row.Children.Add(label);
        var meter = new Grid { Height = 2, VerticalAlignment = VerticalAlignment.Bottom };
        meter.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(share, GridUnitType.Star) });
        meter.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(0, 100 - share), GridUnitType.Star) });
        meter.Children.Add(new Border { Background = UI.Brush(_look.Readable(Mint)), CornerRadius = new CornerRadius(1) });
        var line = new Border { Child = new Grid { Children = { row, meter } }, BorderBrush = UI.Brush(_look.Hairline), BorderThickness = new Thickness(0, first ? 0 : 1, 0, 0) };
        AutomationProperties.SetName(line, $"{name}, {Duration(seconds)}, {percent}");
        return line;
    }

    private TextBlock Text(string text, double size, bool bold = false, bool secondary = false)
    {
        var item = UI.Text(text, size, secondary ? _look.Secondary : _look.Primary, bold ? FontWeights.SemiBold : FontWeights.Normal);
        item.VerticalAlignment = VerticalAlignment.Center;
        return item;
    }

    private Button ActionButton(string name, object? content, Action click)
    {
        var button = new Button { Content = content, Template = ControlChrome(typeof(Button), 6),
            Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, Padding = new Thickness(0) };
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => click();
        return button;
    }

    private ControlTemplate ControlChrome(Type type, double radius)
    {
        var border = new FrameworkElementFactory(typeof(Border), "Chrome");
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
        border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
        content.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(content);
        var template = new ControlTemplate(type) { VisualTree = border };
        void State(DependencyProperty property, bool value, DependencyProperty target, object paint)
        {
            var trigger = new Trigger { Property = property, Value = value };
            trigger.Setters.Add(new Setter(target, paint, "Chrome"));
            template.Triggers.Add(trigger);
        }
        State(IsMouseOverProperty, true, Border.BorderBrushProperty, UI.Brush(_look.Secondary));
        State(ButtonBase.IsPressedProperty, true, Border.BackgroundProperty, UI.Brush(_look.FillSelected));
        State(IsKeyboardFocusedProperty, true, Border.BorderBrushProperty, UI.Brush(_look.Primary));
        State(IsEnabledProperty, false, OpacityProperty, .35);
        return template;
    }

    private enum KeyMark { Solid, Outline, Dash, Dot }

    private FrameworkElement Key(string label, string color, KeyMark kind)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0) };
        var brush = UI.Brush(color);
        var mark = kind switch
        {
            KeyMark.Outline => new Border { Width = 8, Height = 9, CornerRadius = new CornerRadius(1.5), BorderThickness = new Thickness(1), BorderBrush = brush },
            KeyMark.Dash => new Border { Width = 8, Height = 1.5, Background = brush },
            KeyMark.Dot => new Border { Width = 3, Height = 3, CornerRadius = new CornerRadius(1.5), Background = brush },
            _ => new Border { Width = 8, Height = 8, CornerRadius = new CornerRadius(1.5), Background = brush }
        };
        mark.Margin = new Thickness(0, 0, 6, 0);
        mark.VerticalAlignment = VerticalAlignment.Center;
        line.Children.Add(mark);
        line.Children.Add(Text(label, 11, secondary: true));
        return line;
    }

    private static string ShortDate(DateOnly date) => date.ToString(Loc.T("M月d日", "MMM d"), Loc.Culture);
    private static string DayName(DateOnly date) => date.ToString(Loc.T("M月d日 ddd", "ddd, MMM d"), Loc.Culture);
    private string HourTick(int hour) => _settings.Uses24HourClock ? $"{hour:00}:00" : new DateTime(2000, 1, 1, hour, 0, 0).ToString("htt", Loc.Culture).ToLowerInvariant();
    private string Clock(int hour) => _settings.Uses24HourClock ? $"{hour:00}:00" : new DateTime(2000, 1, 1, hour % 24, 0, 0).ToString("h:mm tt", Loc.Culture);
    private string Time(DateTime time) => time.ToString(_settings.Uses24HourClock ? "HH:mm" : "h:mm tt", Loc.Culture);

    private static string AxisDuration(int minutes) => minutes == 0 ? "0"
        : minutes < 60 ? Loc.T($"{minutes} 分", $"{minutes} min")
        : minutes % 60 == 0 ? Loc.T($"{minutes / 60} 时", $"{minutes / 60} h") : Loc.T($"{minutes / 60.0:0.#} 时", $"{minutes / 60.0:0.#} h");

    internal static string Duration(int seconds)
    {
        if (seconds is > 0 and < 60) return Loc.T("不到 1 分钟", "<1 min");
        int minutes = Math.Max(0, seconds) / 60;
        if (minutes < 60) return Loc.T($"{minutes} 分钟", $"{minutes} min");
        return minutes % 60 == 0 ? Loc.T($"{minutes / 60} 小时", $"{minutes / 60} h")
            : Loc.T($"{minutes / 60} 小时 {minutes % 60} 分钟", $"{minutes / 60} h {minutes % 60} min");
    }
}
