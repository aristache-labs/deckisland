using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using DeckIsland.Core;

namespace DeckIsland;

internal sealed class ScreenTimeViewState
{
    public ScreenTimeRange Range { get; set; }
    public DateOnly? Date { get; set; }
    public int? Hour { get; set; }
    public void Open(ScreenTimeRange range, DateOnly? date = null) { Range = range; Date = date; Hour = null; }
}

internal sealed class ScreenTimeView : ScrollViewer
{
    private const int TopApps = 5;
    private static readonly string[] AppColors = ["#75D5BF", "#9EADE6", "#7CB6E8", "#D3B582", "#CCA4CD"];
    private readonly ScreenTimeViewState _state;
    private readonly Func<DeckSettings, string, ImageSource?> _icon;
    private DeckSettings _settings = null!;
    private PanelLook _look = null!;
    private ScreenTimeReport _report = null!;
    private DateTime _now;
    private static string InProgress => Loc.T("进行中", "In progress");
    private static string NoData => Loc.T("无数据", "No data");
    private static string OtherApps => Loc.T("其他应用", "Other apps");
    private static string Unattributed => Loc.T("未归类时间", "Unattributed time");
    private static string Tracked => Loc.T("记录总时长", "Total tracked time");

    public ScreenTimeView(ScreenTimeViewState state, DeckSettings settings, DateTime now, PanelLook look,
        Func<DeckSettings, string, ImageSource?> icon)
    {
        _state = state;
        _icon = icon;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Focusable = false;
        Refresh(settings, now, look);
    }

    public void Refresh(DeckSettings settings, DateTime now, PanelLook look)
    {
        _settings = settings;
        _look = look;
        _now = now;
        _report = new(settings, now);
        Build();
    }

    private void Build(string? focus = null)
    {
        var root = new StackPanel { Margin = new Thickness(0, 3, 0, 3) };
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, _state.Range == ScreenTimeRange.Day ? 4 : 8) };
        var ranges = new StackPanel { Orientation = Orientation.Horizontal };
        var track = new Border { Background = UI.Brush(_look.Fill), CornerRadius = new CornerRadius(8),
            Padding = new Thickness(3), Child = ranges, VerticalAlignment = VerticalAlignment.Center };
        DockPanel.SetDock(track, Dock.Right);
        header.Children.Add(track);
        foreach (var (range, name) in new[] { (ScreenTimeRange.Day, Loc.T("天", "Day")), (ScreenTimeRange.Week, Loc.T("周", "Week")),
            (ScreenTimeRange.Month, Loc.T("30 天", "30 days")) })
        {
            var segment = new RadioButton { GroupName = "ScreenTimeRange", Content = Text(name, 12, true),
                IsChecked = _state.Range == range, Padding = new Thickness(12, 4, 12, 4),
                Background = _state.Range == range ? UI.Brush(_look.FillSelected) : Brushes.Transparent,
                BorderBrush = Brushes.Transparent, Template = ControlChrome(typeof(RadioButton), 5), Tag = range.ToString() };
            AutomationProperties.SetName(segment, name);
            segment.Click += (_, _) =>
            {
                if (_state.Range == range) return;
                _state.Open(range, _state.Date);
                Build(range.ToString());
            };
            ranges.Children.Add(segment);
        }
        var title = Text(Loc.T("屏幕使用时间", "Screen Time"), 16, true);
        title.VerticalAlignment = VerticalAlignment.Center;
        header.Children.Add(title);
        root.Children.Add(header);
        if (_state.Range == ScreenTimeRange.Day) BuildDay(root);
        else BuildRange(root);
        Content = root;
        if (focus is not null) { UpdateLayout(); FocusWithin(root, focus); }
    }

    private static bool FocusWithin(DependencyObject node, string tag)
    {
        if (node is Control { IsEnabled: true, Tag: string value } control && value == tag) return control.Focus();
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            if (FocusWithin(VisualTreeHelper.GetChild(node, i), tag)) return true;
        return false;
    }

    private void BuildRange(StackPanel root)
    {
        var days = _report.Days(_state.Range);
        double? average = _report.Average(days);
        bool hasData = days.Any(day => day.Seconds.HasValue);
        var summary = new DockPanel { Margin = new Thickness(0, 0, 0, 10), LastChildFill = false };
        var period = Text($"{ShortDate(days[0].Date)} – {ShortDate(_report.Today)}", 12, secondary: true);
        period.VerticalAlignment = VerticalAlignment.Bottom;
        DockPanel.SetDock(period, Dock.Right);
        summary.Children.Add(period);
        var figures = new StackPanel { Orientation = Orientation.Horizontal };
        figures.Children.Add(Metric(hasData ? days.Sum(day => day.Seconds ?? 0) : null, Tracked));
        var avg = Metric(average is { } value ? (int)Math.Round(value) : null, Loc.T("日均时长", "Daily average"));
        avg.Margin = new Thickness(24, 0, 0, 0);
        figures.Children.Add(avg);
        summary.Children.Add(figures);
        root.Children.Add(summary);

        var hoursPerTick = Math.Max(1, (int)Math.Ceiling(days.Max(day => day.Seconds ?? 0) / (3 * 3600d)));
        var points = days.Select((day, i) =>
        {
            bool today = day.Date == _report.Today;
            string tick = days.Length == 7 ? day.Date.ToString("ddd", Loc.Culture)
                : i is 0 or 7 or 14 or 21 or 29 ? ShortDate(day.Date) : "";
            string date = day.Date.ToString("D", Loc.Culture);
            string detail = $"{date}  ·  {(day.Seconds is { } seconds ? Duration(seconds, exact: true) : NoData)}";
            if (today) detail += $"  ·  {InProgress}";
            var parts = day.Seconds is > 0 ? new[] { (day.Seconds.Value, _look.Readable(_look.Accent)) } : [];
            return new Bar(tick, detail, parts, day.Seconds, today, false, () =>
            {
                _state.Open(ScreenTimeRange.Day, day.Date);
                Build(ScreenTimeRange.Day.ToString());
            });
        }).ToArray();
        string hint = hasData ? Loc.T("选择日期查看详情", "Select a date to view its day") : Loc.T("此范围内没有记录", "No Screen Time recorded in this range");
        root.Children.Add(Chart(points, 108, hoursPerTick * 3600, hourAxis: false, average, hint));
        var legend = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        if (average.HasValue) legend.Children.Add(Key(Loc.T("日均（不含今天及无数据日期）", "Daily average (excludes today and missing days)"), _look.Primary, dotted: true));
        legend.Children.Add(Key(Loc.T("今天进行中", "Today in progress"), _look.Primary, outlined: true));
        if (days.Any(day => day.Seconds is null)) legend.Children.Add(Key(NoData, _look.Secondary, dash: true));
        if (days.Any(day => day.Seconds == 0)) legend.Children.Add(Text("•  " + Loc.T("已记录的零使用", "Recorded zero"), 11, secondary: true));
        root.Children.Add(legend);
    }

    private void BuildDay(StackPanel root)
    {
        var date = _report.Clamp(_state.Date ?? _report.Today);
        _state.Date = date;
        var reading = _report.Read(date);
        var title = new DockPanel { Margin = new Thickness(0, 0, 0, 7) };
        var arrows = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (int direction in new[] { -1, 1 })
        {
            var next = _report.Clamp(date.AddDays(direction));
            string name = direction < 0 ? Loc.T("前一天", "Previous day") : Loc.T("后一天", "Next day");
            string tag = direction < 0 ? "previous" : "next";
            var stroke = new Pen(UI.Brush(_look.Primary), 1.7)
                { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            var chevron = Geometry.Parse(direction < 0 ? "M 5,0 L 0,5 L 5,10" : "M 0,0 L 5,5 L 0,10");
            var glyph = new Image { Width = 9, Height = 13, Source = new DrawingImage(new GeometryDrawing(null, stroke, chevron)) };
            var arrow = ActionButton(name, glyph, () =>
            {
                _state.Open(ScreenTimeRange.Day, next);
                Build(next == _report.Oldest ? "next" : next == _report.Today ? "previous" : tag);
            });
            arrow.Width = 30;
            arrow.Height = 28;
            arrow.IsEnabled = next != date;
            arrow.Tag = tag;
            arrows.Children.Add(arrow);
        }
        DockPanel.SetDock(arrows, Dock.Right);
        title.Children.Add(arrows);
        var heading = new StackPanel();
        string dateText = date == _report.Today ? Loc.T("今天", "Today") + $"  ·  {InProgress}"
            : date == _report.Today.AddDays(-1) ? Loc.T("昨天", "Yesterday") + $"  ·  {ShortDate(date)}"
            : date.ToString(Loc.T("M月d日 dddd", "dddd, MMM d"), Loc.Culture);
        heading.Children.Add(Text(dateText, 12, secondary: true));
        heading.Children.Add(Text(reading.Total is { } total ? Duration(total) : "—", 28, true));
        string comparison = Tracked;
        if (reading.Total is { } completed && _report.PreviousWeekAverage(date) is { } average)
        {
            int minutes = (int)Math.Round((completed - average) / 60);
            string difference = (minutes > 0 ? "+" : "−") + Duration(Math.Abs(minutes) * 60);
            comparison += "  ·  " + (minutes == 0 ? Loc.T("与此前 7 天均值相同", "Matches prior 7-day average")
                : Loc.T($"{difference}，对比此前 7 天均值", $"{difference} vs. prior 7-day average"));
        }
        var caption = Text(comparison, 11, secondary: true);
        caption.TextWrapping = TextWrapping.NoWrap;
        caption.TextTrimming = TextTrimming.CharacterEllipsis;
        caption.ToolTip = Loc.T("记录前台应用使用时间。无键盘或鼠标输入超过两分钟后停止记录。对比仅使用此前 7 天中有记录的日期。",
            "Tracks foreground app use and stops counting after two minutes without input. The comparison uses recorded dates in the previous seven days.");
        heading.Children.Add(caption);
        title.Children.Add(heading);
        root.Children.Add(title);
        root.Children.Add(new Border { Height = 1, Background = UI.Brush(_look.Hairline), Margin = new Thickness(0, 0, 0, 8) });

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.8, GridUnitType.Star) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var activity = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
        var apps = new StackPanel();
        var appPane = new Border { BorderThickness = new Thickness(1, 0, 0, 0), BorderBrush = UI.Brush(_look.Hairline),
            Padding = new Thickness(12, 0, 0, 0), Child = apps };
        Grid.SetColumn(appPane, 1);
        body.Children.Add(activity);
        body.Children.Add(appPane);
        root.Children.Add(body);

        var top = reading.Apps.Take(TopApps).Select((app, index) => (app.Key, Color: _look.Readable(_look.HighContrast ? _look.Accent : AppColors[index])))
            .ToDictionary(app => app.Key, app => app.Color, StringComparer.OrdinalIgnoreCase);
        string other = _look.Readable(_look.HighContrast ? _look.Secondary : "#8A94A8");
        string unknown = _look.Secondary;
        bool HasApps(int hour) => reading.AppHours.Values.Any(series => series[hour] > 0);
        bool stacked = reading.AppHours.Values.Any(series => series.Any(seconds => seconds > 0));
        if (_state.Hour is { } staleHour && !HasApps(staleHour)) _state.Hour = null;
        activity.Children.Add(Text(Loc.T("每小时使用时长", "Activity by hour"), 13, true));
        if (reading.Hours.Count > 0)
        {
            string hint = stacked ? Loc.T("每小时记录的分钟数", "Tracked minutes per hour")
                : Loc.T("仅记录了每小时总时长", "Combined hourly totals");
            var readout = Text(hint, 11, secondary: true);
            activity.Children.Add(readout);
            var points = reading.Hours.Select((seconds, hour) =>
            {
                var parts = new List<(int Seconds, string Color)>();
                if (stacked)
                {
                    foreach (var (name, color) in top)
                        if (reading.AppHours.GetValueOrDefault(name)?[hour] is > 0 and int count) parts.Add((count, color));
                    int remaining = reading.AppHours.Where(app => !top.ContainsKey(app.Key)).Sum(app => app.Value[hour]);
                    if (remaining > 0) parts.Add((remaining, other));
                }
                int combined = seconds - parts.Sum(part => part.Seconds);
                if (combined > 0) parts.Add((combined, stacked ? unknown : _look.Readable(_look.Accent)));
                bool future = date == _report.Today && hour > _now.Hour && seconds == 0;
                string detail = $"{Interval(hour)}  ·  {Duration(seconds, exact: true)}";
                if (date == _report.Today && hour == _now.Hour) detail += $"  ·  {InProgress}";
                return new Bar(hour % 6 == 0 ? HourTick(hour) : "", detail, parts, future ? null : seconds,
                    date == _report.Today && hour == _now.Hour, _state.Hour == hour, HasApps(hour) ? () =>
                    {
                        _state.Hour = hour;
                        Build($"hour-{hour}");
                    } : null);
            }).ToArray();
            activity.Children.Add(Chart(points, 73, 1800, hourAxis: true, average: null, hint, readout));
            var legend = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            if (_state.Hour.HasValue)
            {
                foreach (var (name, color) in top)
                    if (reading.AppHours.TryGetValue(name, out var series) && series.Any(seconds => seconds > 0))
                        legend.Children.Add(Key(name, color));
                if (reading.AppHours.Any(app => !top.ContainsKey(app.Key) && app.Value.Any(seconds => seconds > 0)))
                    legend.Children.Add(Key(OtherApps, other));
            }
            if (stacked && reading.Hours.Where((seconds, hour) => seconds > reading.AppHours.Values.Sum(series => series[hour])).Any())
                legend.Children.Add(Key(Unattributed, unknown));
            if (legend.Children.Count > 0) activity.Children.Add(legend);
        }
        else
        {
            string status = reading.Total is null ? Loc.T("这一天没有使用记录。", "No Screen Time recorded for this date.")
                : reading.Total == 0 ? Loc.T("这一天记录的使用时长为零。", "Zero tracked time for this date.")
                : Loc.T("这一天没有保留每小时记录。", "Hourly data is unavailable for this date.");
            var empty = Text(status, 12, secondary: true);
            empty.Margin = new Thickness(0, 12, 0, 0);
            empty.TextWrapping = TextWrapping.Wrap;
            activity.Children.Add(empty);
        }

        var appHeading = Text(Loc.T("使用的应用", "Apps used"), 13, true);
        if (_state.Hour is { } selected)
        {
            int hourTotal = reading.Hours[selected];
            var appHeader = new DockPanel();
            var accent = UI.Brush(_look.Readable(_look.Accent, 4.5));
            var intervalLabel = Text(Interval(selected), 11, true);
            intervalLabel.Foreground = accent;
            var interval = new Border { Child = intervalLabel, Padding = new Thickness(5, 2, 5, 2),
                Margin = new Thickness(4, 0, 0, 0), CornerRadius = new CornerRadius(5), Background = UI.Brush(_look.FillSelected) };
            DockPanel.SetDock(interval, Dock.Right);
            appHeader.Children.Add(interval);
            appHeader.Children.Add(appHeading);
            apps.Children.Add(appHeader);
            string hourDuration = Duration(hourTotal, exact: true);
            var shares = Text(Loc.T($"占本小时记录时长的比例（{hourDuration}）", $"Share of {hourDuration} tracked"), 11, secondary: true);
            shares.Margin = new Thickness(0, 3, 0, 4);
            apps.Children.Add(shares);
            string resetName = Loc.T("显示全天", "Show full day");
            var resetLabel = Text(resetName, 11, true);
            resetLabel.Foreground = accent;
            var reset = ActionButton(resetName, resetLabel, () =>
            {
                _state.Hour = null;
                Build($"hour-{selected}");
            });
            reset.HorizontalAlignment = HorizontalAlignment.Left;
            reset.Padding = new Thickness(0, 2, 6, 2);
            reset.Margin = new Thickness(0, 5, 0, 0);
            int attributed = 0, rest = 0;
            foreach (var (name, series) in reading.AppHours.OrderByDescending(app => app.Value[selected]))
            {
                int seconds = series[selected];
                if (seconds <= 0) continue;
                attributed += seconds;
                if (top.TryGetValue(name, out string? color)) apps.Children.Add(AppRow(name, seconds, color, _icon(_settings, name), hourTotal));
                else rest += seconds;
            }
            if (rest > 0) apps.Children.Add(AppRow(OtherApps, rest, other, hourTotal: hourTotal));
            if (hourTotal > attributed) apps.Children.Add(AppRow(Unattributed, hourTotal - attributed, unknown, hourTotal: hourTotal));
            apps.Children.Add(reset);
        }
        else
        {
            apps.Children.Add(appHeading);
            apps.Children.Add(Text(Loc.T("全天", "Full day"), 11, secondary: true));
            foreach (var (name, seconds) in reading.Apps.Take(TopApps))
                apps.Children.Add(AppRow(name, seconds, reading.AppHours.TryGetValue(name, out var series) && series.Any(value => value > 0)
                    ? top[name] : null, _icon(_settings, name)));
            int hourlyRest = reading.AppHours.Where(app => !top.ContainsKey(app.Key)).Sum(app => app.Value.Sum());
            int rest = Math.Max(reading.Apps.Skip(TopApps).Sum(app => app.Value), hourlyRest);
            if (rest > 0) apps.Children.Add(AppRow(OtherApps, rest, hourlyRest > 0 ? other : null));
            int unattributed = (reading.Total ?? 0) - reading.Apps.Take(TopApps).Sum(app => app.Value) - rest;
            if (unattributed > 0) apps.Children.Add(AppRow(Unattributed, unattributed, null));
            if (apps.Children.Count == 2) apps.Children.Add(Text(Loc.T("没有应用记录", "No apps recorded"), 12, secondary: true));
        }
    }

    private FrameworkElement AppRow(string name, int seconds, string? color, ImageSource? source = null, int hourTotal = 0)
    {
        var row = new DockPanel { MinHeight = 21 };
        var time = Text(Duration(seconds, exact: hourTotal > 0), 12, true);
        DockPanel.SetDock(time, Dock.Right);
        row.Children.Add(time);
        var dot = new Border { Width = 7, Height = 7, CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 7, 0), Background = color is null ? Brushes.Transparent : UI.Brush(color) };
        row.Children.Add(dot);
        if (source is not null)
            row.Children.Add(new Image { Source = source, Width = 15, Height = 15, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        var label = Text(name, 12);
        label.Margin = new Thickness(0, 0, 8, 0);
        label.TextTrimming = TextTrimming.CharacterEllipsis;
        label.ToolTip = name;
        row.Children.Add(label);
        if (hourTotal == 0 || color is null) return row;
        var share = new ShareBar { Height = 3, Margin = new Thickness(14, 0, 0, 5) };
        share.SetTrack(_look.Track);
        share.Set([(seconds / (double)hourTotal, color)]);
        return new StackPanel { Children = { row, share } };
    }

    private StackPanel Metric(int? seconds, string caption) => new()
    {
        Children = { Text(seconds is { } value ? Duration(value) : "—", 24, true), Text(caption, 12, secondary: true) }
    };

    private TextBlock Text(string text, double size, bool bold = false, bool secondary = false)
    {
        var item = UI.Text(text, size, secondary ? _look.Secondary : _look.Primary, bold ? FontWeights.SemiBold : FontWeights.Normal);
        item.VerticalAlignment = VerticalAlignment.Center;
        return item;
    }

    private Button ActionButton(string name, object? content, Action click)
    {
        var button = new Button { Content = content, Template = ControlChrome(typeof(Button), 5),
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

    private FrameworkElement Chart(Bar[] bars, double height, int step, bool hourAxis, double? average, string hint, TextBlock? readout = null)
    {
        const double axisWidth = 43;
        const double chartTop = 9;
        int ticks = hourAxis ? 2 : 3;
        int maximum = step * ticks;
        var layout = new Grid { Height = height + chartTop + 22, Margin = new Thickness(0, 5, 0, 0) };
        var columns = new Grid { Margin = new Thickness(axisWidth, chartTop, 7, 22), UseLayoutRounding = false };
        layout.Children.Add(new ChartScale(bars, _look, height, step, ticks, hourAxis, _settings.Uses24HourClock) { IsHitTestVisible = false });
        layout.Children.Add(columns);
        var detail = readout ?? Text(hint, 11, secondary: true);
        detail.TextWrapping = TextWrapping.NoWrap;
        detail.TextTrimming = TextTrimming.CharacterEllipsis;
        for (int i = 0; i < bars.Length; i++)
        {
            var bar = bars[i];
            columns.ColumnDefinitions.Add(new ColumnDefinition());
            var marks = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
            foreach (var (seconds, color) in bar.Parts.Reverse())
                marks.Children.Add(new Border { Background = UI.Brush(color), Height = height * seconds / maximum });
            if (bar.Total == 0 || !hourAxis && bar.Total is null)
                marks.Children.Add(new Border { Background = UI.Brush(_look.Secondary), Height = bar.Total == 0 ? 3 : 1,
                    Width = bar.Total == 0 ? 3 : 7, CornerRadius = new CornerRadius(1.5) });
            var mark = new Border { Child = marks, VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(2),
                MaxWidth = hourAxis ? 13 : bars.Length == 7 ? 35 : 17,
                Margin = new Thickness(2, 0, 2, 0),
                BorderThickness = bar.Current && bar.Total > 0 ? new Thickness(1) : new Thickness(0),
                BorderBrush = UI.Brush(_look.Primary), ClipToBounds = true };
            var cell = new Grid { Background = Brushes.Transparent };
            if (bar.Selected)
                cell.Children.Add(new Border { Background = UI.Brush(_look.FillSelected), BorderBrush = UI.Brush(_look.Primary),
                    BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), IsHitTestVisible = false });
            cell.Children.Add(mark);
            if (bar.Open is { } open)
            {
                var button = ActionButton(bar.Detail, null, open);
                button.Cursor = Cursors.Hand;
                button.Tag = $"hour-{i}";
                button.SetValue(Panel.ZIndexProperty, 1);
                mark.IsHitTestVisible = false;
                cell.Children.Add(button);
                // Fill the slot so the whole bar column can receive pointer and keyboard input.
                cell.Background = null;
                button.GotKeyboardFocus += (_, _) => detail.Text = bar.Detail;
                button.LostKeyboardFocus += (_, _) => { if (!cell.IsMouseOver) detail.Text = hint; };
            }
            if (bar.Total.HasValue || !hourAxis)
            {
                cell.MouseEnter += (_, _) => detail.Text = bar.Detail;
                cell.MouseLeave += (_, _) => { if (!cell.IsKeyboardFocusWithin) detail.Text = hint; };
            }
            Grid.SetColumn(cell, i);
            columns.Children.Add(cell);
        }
        if (average is { } value)
        {
            double y = chartTop + height * (1 - value / maximum);
            layout.Children.Add(new Line { X1 = 0, X2 = 1, Stretch = Stretch.Fill, Stroke = UI.Brush(_look.Primary), StrokeThickness = 1,
                StrokeDashArray = new DoubleCollection([2, 4]), Margin = new Thickness(axisWidth, y, 7, 0),
                VerticalAlignment = VerticalAlignment.Top, IsHitTestVisible = false });
        }
        return readout is null ? new StackPanel { Children = { layout, detail } } : layout;
    }

    private FrameworkElement Key(string label, string color, bool dotted = false, bool outlined = false, bool dash = false)
    {
        var line = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 14, 0) };
        FrameworkElement mark = dotted
            ? new Line { X2 = 17, Stroke = UI.Brush(color), StrokeDashArray = new DoubleCollection([2, 4]) }
            : new Border { Width = 8, Height = outlined ? 9 : dash ? 2 : 7, CornerRadius = new CornerRadius(1),
                BorderThickness = new Thickness(1), BorderBrush = UI.Brush(color),
                Background = outlined ? Brushes.Transparent : UI.Brush(color) };
        mark.Margin = new Thickness(0, 0, 6, 0);
        mark.VerticalAlignment = VerticalAlignment.Center;
        line.Children.Add(mark);
        line.Children.Add(Text(label, 11, secondary: true));
        return line;
    }

    private sealed class ChartScale(Bar[] bars, PanelLook look, double height, int step, int ticks, bool hourAxis, bool twentyFour) : FrameworkElement
    {
        protected override void OnRender(DrawingContext dc)
        {
            const double left = 43, top = 9;
            double right = ActualWidth - 7;
            if (right <= left) return;
            double ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var line = new Pen(UI.Brush(look.Hairline), 1);
            for (int tick = 0; tick <= ticks; tick++)
            {
                double y = top + height * (1 - (double)tick / ticks);
                dc.DrawLine(line, new Point(left, y), new Point(right, y));
                string text = hourAxis ? $"{tick * step / 60}" : $"{tick * step / 3600}" + Loc.T("时", "h");
                var label = MonitorDraw.Text(text, 11, look.Secondary, ppd);
                dc.DrawText(label, new Point(left - label.Width - 8, y - label.Height / 2));
            }
            for (int i = 0; i < bars.Length; i++)
            {
                if (bars[i].Tick.Length == 0) continue;
                var label = MonitorDraw.Text(bars[i].Tick, 11, bars[i].Current ? look.Primary : look.Secondary, ppd);
                double x = left + (i + (hourAxis ? 0 : .5)) * (right - left) / bars.Length - label.Width / 2;
                dc.DrawText(label, new Point(Math.Clamp(x, 0, Math.Max(0, ActualWidth - label.Width)), top + height + 5));
            }
            if (hourAxis && twentyFour)
            {
                var end = MonitorDraw.Text("24:00", 11, look.Secondary, ppd);
                dc.DrawText(end, new Point(right - end.Width, top + height + 5));
            }
        }
    }

    private static string ShortDate(DateOnly date) => date.ToString(Loc.T("M月d日", "MMM d"), Loc.Culture);
    private string HourTick(int hour) => _settings.Uses24HourClock ? $"{hour:00}:00" : new DateTime(2000, 1, 1, hour, 0, 0).ToString("htt", Loc.Culture).ToLowerInvariant();
    private string Interval(int hour)
    {
        string Clock(int time) => _settings.Uses24HourClock ? $"{time:00}:00"
            : new DateTime(2000, 1, 1, time % 24, 0, 0).ToString("h:mm tt", Loc.Culture);
        return $"{Clock(hour)}–{Clock(hour + 1)}";
    }

    private static string Duration(int seconds, bool exact = false)
    {
        if (seconds is > 0 and < 60 && !exact) return Loc.T("不到 1 分钟", "<1 min");
        var parts = new List<string>(3);
        if (seconds >= 3600) parts.Add(Loc.T($"{seconds / 3600} 小时", $"{seconds / 3600} h"));
        if (seconds / 60 % 60 > 0 || !exact && parts.Count == 0)
            parts.Add(Loc.T($"{seconds / 60 % 60} 分钟", $"{seconds / 60 % 60} min"));
        if (exact && (seconds % 60 > 0 || parts.Count == 0)) parts.Add(Loc.T($"{seconds % 60} 秒", $"{seconds % 60} s"));
        return string.Join(" ", parts);
    }

    private sealed record Bar(string Tick, string Detail, IReadOnlyList<(int Seconds, string Color)> Parts, int? Total,
        bool Current, bool Selected, Action? Open);
}
