using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeckIsland.Core;
using DeckIsland.Core.Notices;

namespace DeckIsland;

// The clock and its panel (Step 21), after Crest's BarClock.tsx, NoticesView.tsx and CalendarView.tsx: the time over the date, in a
// fixed width so the bar never shifts, ticking at the minute (or the second). A click opens DeckIsland's notices over the month and
// the agenda; where the screen is too short for both, the calendar shows alone (DockReplacementClock.Fit).
internal sealed partial class DockReplacementBar
{
    private Button? _clockButton;
    private int _clockShift;
    private DateOnly? _clockPicked;
    private const double MonthWidth = 260, DayHeight = 36;

    private FrameworkElement ClockItem()
    {
        if (ClockVersion() is { } version) return version;
        var culture = CultureInfo.CurrentCulture;
        double timeSize = 13 * _widgetFactor, dateSize = 11 * _widgetFactor;
        var time = Text("", timeSize);
        var date = Text("", dateSize);
        foreach (var t in new[] { time, date }) { t.HorizontalAlignment = HorizontalAlignment.Center; t.Typography.NumeralAlignment = FontNumeralAlignment.Tabular; }
        var face = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { time } };
        if (_settings.ClockDate) face.Children.Add(date);
        // The widest time and date of the year, so the clock keeps one width.
        double width = Widest([TimeSample(culture)], timeSize, time);
        if (_settings.ClockDate) width = Math.Max(width, Widest(DockReplacementClock.DateSamples(DateTime.Now.Year, culture), dateSize, date));
        face.Width = Math.Ceiling(width);

        var tick = new DispatcherTimer();
        void Show()
        {
            var now = DateTime.Now;
            time.Text = DockReplacementClock.TimeText(now, _settings.ClockSeconds, culture);
            date.Text = DockReplacementClock.DateText(now, culture);
            if (_clockButton is not null) System.Windows.Automation.AutomationProperties.SetName(_clockButton, now.ToString("f", culture));
            tick.Interval = DockReplacementClock.NextTick(now, _settings.ClockSeconds);
        }
        tick.Tick += (_, _) => Show();
        _clockButton = BarButton("", face);
        _clockButton.Loaded += (_, _) => { Show(); tick.Start(); };
        _clockButton.Unloaded += (_, _) => tick.Stop();
        Show();
        var slot = new Border { Padding = new Thickness(8, 0, 8, 0), Child = _clockButton };
        return _tiles ? Surface(slot, TileRadius()) : slot;
    }

    private string TimeSample(CultureInfo culture) => DockReplacementClock.TimeText(new DateTime(2000, 1, 1, 22, 58, 58), _settings.ClockSeconds, culture).Replace('2', '8').Replace('5', '8');

    private static double Widest(IEnumerable<string> texts, double size, TextBlock like)
    {
        var face = new Typeface(like.FontFamily, like.FontStyle, like.FontWeight, like.FontStretch);
        double dpi = 1;
        return texts.Max(t => new FormattedText(t, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, size, Brushes.Black, dpi).WidthIncludingTrailingWhitespace);
    }

    // --- The panel ---

    // Over the clock, or over the widget that opens it too (time progress, the date).
    public void ToggleClock(FrameworkElement? from = null)
    {
        if ((from ?? _clockButton) is { } anchor) OpenClockPanel("clock", anchor, calendarOnly: false);
    }

    // The next-event widget's panel: the clock's calendar with the day's events at the right, without the notices.
    public void ToggleCalendar(FrameworkElement from) => OpenClockPanel("calendar", from, calendarOnly: true);

    private bool _calendarOnly;

    private void OpenClockPanel(string key, FrameworkElement from, bool calendarOnly)
    {
        _clockShift = 0;
        _clockPicked = null;
        _noticeNote = null;
        _calendarOnly = calendarOnly;
        Panel.Toggle(key, from, ClockFit().Size, ClockView, focus: from.IsKeyboardFocused, opened: () => FollowClock(key, calendarOnly));
    }

    // While the panel shows: notices and events that change draw it again.
    private void FollowClock(string key, bool calendarOnly)
    {
        Host.RefreshCalendarIfOld(TimeSpan.FromMinutes(5));
        if (!calendarOnly) Host.Notices.Hub.MarkAllViewed();
        void Again() { if (Panel.OpenKey == key) Panel.Swap(ClockFit().Size, ClockView(), quiet: true); }
        void Changed() => Dispatcher.BeginInvoke(Again);
        Host.Notices.Hub.Changed += Changed;
        Host.CalendarUpdated += Changed;
        void Closed() { Host.Notices.Hub.Changed -= Changed; Host.CalendarUpdated -= Changed; Panel.Closed -= Closed; }
        Panel.Closed += Closed;
    }

    // shortcut: the room is the primary work area less the bar; a bar on another monitor of a different height gets the primary's.
    private ((double W, double H) Size, bool Alone) ClockFit() => _calendarOnly
        ? ((DockReplacementClock.CalendarSize.W, Math.Min(DockReplacementClock.CalendarSize.H, SystemParameters.WorkArea.Height - Height - 2 * DockReplacementPanels.Pad)), true)
        : DockReplacementClock.Fit(SystemParameters.WorkArea.Height - Height - 2 * DockReplacementPanels.Pad);

    private FrameworkElement ClockView()
    {
        var (size, alone) = ClockFit();
        double inner = size.H - 2 * DockReplacementPanels.Pad - 2, calendar = Math.Min(inner, DockReplacementClock.CalendarSize.H - 2 * DockReplacementPanels.Pad - 2);
        var grid = new Grid { Height = inner };
        if (!alone)
        {
            grid.RowDefinitions.Add(new RowDefinition());
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(0) });
        }
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(calendar) });
        if (!alone)
        {
            grid.Children.Add(NoticesPart());
            var rule = new Border { Background = new SolidColorBrush(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF)), Margin = new Thickness(0, 0, 0, 0) };
            Grid.SetRow(rule, 1);
            grid.Children.Add(rule);
        }
        var cal = CalendarPart();
        Grid.SetRow(cal, alone ? 0 : 2);
        grid.Children.Add(cal);
        return grid;
    }

    // --- Notices ---

    private FrameworkElement NoticesPart()
    {
        var center = Host.Notices;
        var part = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var head = new DockPanel { Height = 32 };
        var settings = QuickButton(QuickGlyph("", 14, QuickInk), Loc.T("通知设置", "Notification settings"), () => Host.OpenSettingsPage(SettingsWindow.NoticesSettingsPage));
        settings.Width = 32;
        DockPanel.SetDock(settings, Dock.Right);
        head.Children.Add(settings);
        var list = center.Hub.Notices.Where(n => !n.Unlisted).OrderByDescending(n => n.ReceivedAt).ToList();
        if (list.Count > 0 && center.Enabled)
        {
            var clear = PillButton(Loc.T("全部清除", "Clear all"), () => center.RemoveEverywhere(null));
            clear.Margin = new Thickness(0, 0, 4, 0);
            DockPanel.SetDock(clear, Dock.Right);
            head.Children.Add(clear);
        }
        head.Children.Add(QuickText(Loc.T("通知", "Notices"), 15, FontWeights.SemiBold));
        DockPanel.SetDock(head, Dock.Top);
        part.Children.Add(head);
        // What the last mute or hide did, with Undo.
        if (_noticeNote is { } note)
        {
            var bar = new DockPanel { Height = 30, Margin = new Thickness(0, 0, 0, 4) };
            var undo = PillButton(Loc.T("撤销", "Undo"), () => { note.Undo(); _noticeNote = null; Panel.Swap(ClockFit().Size, ClockView(), quiet: true); });
            DockPanel.SetDock(undo, Dock.Right);
            bar.Children.Add(undo);
            bar.Children.Add(QuickText(note.Text, 12, opacity: 0.75, trim: true));
            DockPanel.SetDock(bar, Dock.Top);
            part.Children.Add(bar);
        }

        if (!center.Enabled || list.Count == 0)
        {
            part.Children.Add(Empty("", !center.Enabled ? Loc.T("通知已关闭", "Notifications are off") : Loc.T("没有通知", "No notifications"),
                !center.Enabled ? Loc.T("在设置中打开通知，它们会显示在这里。", "Turn them on in Settings to see them here.")
                    : Loc.T("新通知会显示在这里。", "New notifications show up here.")));
            return part;
        }
        var rows = new StackPanel();
        var now = DateTime.Now;
        foreach (var n in list.Take(NoticeRows)) rows.Children.Add(NoticeRow(n, now));
        part.Children.Add(new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
        return part;
    }

    // shortcut: the newest 100 are drawn; the history keeps more, and a longer list would want virtualizing.
    private const int NoticeRows = 100;

    private FrameworkElement NoticeRow(Notice n, DateTime now)
    {
        var center = Host.Notices;
        var row = new DockPanel { Margin = new Thickness(4, 6, 4, 6) };
        var icon = NoticeIcon(n);
        icon.VerticalAlignment = VerticalAlignment.Top;
        icon.Margin = new Thickness(0, 2, 10, 0);
        DockPanel.SetDock(icon, Dock.Left);
        row.Children.Add(icon);

        // Mute (kept here, never shown on the island), hide (no longer received) and delete, as Crest's row buttons.
        var tools = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Opacity = 0 };
        tools.Children.Add(RowTool("", Loc.T("静音：只在这里显示", "Mute: show here only"), () => Rule(n, muted: true)));
        tools.Children.Add(RowTool("", Loc.T("不再接收此应用", "Hide from this app"), () => Rule(n, muted: false)));
        tools.Children.Add(RowTool("", Loc.T("删除", "Delete"), () => center.RemoveEverywhere(n)));

        DockPanel.SetDock(tools, Dock.Right);
        row.Children.Add(tools);

        var words = new StackPanel();
        var top = new DockPanel();
        var when = QuickText(DockReplacementClock.ShortTime(n.ReceivedAt.LocalDateTime, now, CultureInfo.CurrentCulture, Loc.T), 11, opacity: 0.45);
        DockPanel.SetDock(when, Dock.Right);
        top.Children.Add(when);
        if (Host.Settings.NoticeRule(n.AppKey)?.Level == NoticeLevel.Silent)
        {
            var mark = QuickGlyph("\uE7ED", 10, QuickInk);
            mark.Opacity = 0.6;
            mark.Margin = new Thickness(0, 0, 4, 0);
            mark.ToolTip = Loc.T("已静音", "Muted");
            DockPanel.SetDock(mark, Dock.Left);
            top.Children.Add(mark);
        }
        top.Children.Add(QuickText(n.AppName, 11, opacity: 0.6, trim: true));
        words.Children.Add(top);
        if (n.Title.Length > 0) words.Children.Add(QuickText(n.Title, 13, FontWeights.SemiBold, trim: true));
        if (n.Body.Length > 0)
        {
            var body = QuickText(n.Body, 12, opacity: 0.75);
            body.TextWrapping = TextWrapping.Wrap;
            body.TextTrimming = TextTrimming.CharacterEllipsis;
            body.MaxHeight = 34;
            words.Children.Add(body);
        }
        row.Children.Add(words);

        string name = $"{n.AppName}, {n.Title}";
        var button = QuickButton(row, name, () => OpenNotice(n));
        button.MouseEnter += (_, _) => tools.Opacity = 1;
        button.MouseLeave += (_, _) => tools.Opacity = button.IsKeyboardFocusWithin ? 1 : 0;
        button.GotKeyboardFocus += (_, _) => tools.Opacity = 1;
        return button;
    }

    // The app the notice came from: as its toast opens it, else its running window found by name (a terminal's Claude Code, say).
    private async void OpenNotice(Notice n)
    {
        if (Host.Notices.CanOpen(n) && await Host.Notices.OpenAsync(n)) { Panel.Close(); return; }
        string name = n.AppName.Replace(" ", "", StringComparison.Ordinal);
        if (name.Length == 0) return;
        foreach (var p in System.Diagnostics.Process.GetProcesses())
            using (p)
            {
                IntPtr hwnd;
                string title;
                try { hwnd = p.MainWindowHandle; title = p.MainWindowTitle; } catch (InvalidOperationException) { continue; }
                if (hwnd == IntPtr.Zero) continue;
                if (!p.ProcessName.Contains(name, StringComparison.OrdinalIgnoreCase) && !title.Contains(n.AppName, StringComparison.OrdinalIgnoreCase)) continue;
                DeckIsland.Native.DockAppWindows.Focus(hwnd);
                Panel.Close();
                return;
            }
    }

    private FrameworkElement NoticeIcon(Notice n)
    {
        const double size = 36;
        if (Host.Notices.Icons.Get(n.IconRef, out _) is BitmapSource image)
            return new Border { Width = size, Height = size, CornerRadius = new CornerRadius(9), Background = new ImageBrush(image) { Stretch = Stretch.UniformToFill } };
        string letter = n.AppName.Length > 0 ? n.AppName[..1].ToUpperInvariant() : "?";
        return new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(9), Background = new SolidColorBrush(NoticeIcons.Fallback(n.AppKey)),
            Child = QuickText(letter, 15, FontWeights.SemiBold),
        };
    }

    private Button RowTool(string glyph, string name, Action click)
    {
        var button = PreviewButton(name, QuickGlyph(glyph, 11, QuickInk));
        // Handled here: Click bubbles, and the row around it would open the app.
        button.Click += (_, e) => { e.Handled = true; click(); };
        button.Focusable = true;
        button.Width = button.Height = 24;
        button.ToolTip = name;
        return button;
    }

    private (string Text, Action Undo)? _noticeNote;

    // Mute keeps the app's notices here only (not on the island); hide stops receiving the app, and its notices leave the list.
    // Either says so above the list, with Undo.
    private void Rule(Notice n, bool muted)
    {
        var before = Host.Settings.NoticeRule(n.AppKey)?.Copy();
        // A notice whose app is unknown (no key) takes only itself: the rule would otherwise reach every such notice.
        var gone = muted ? [] : n.AppKey.Length == 0 ? [n] : Host.Notices.Hub.Notices.Where(x => x.AppKey == n.AppKey).ToList();
        if (n.AppKey.Length == 0) { foreach (var x in gone) Host.Notices.Delete(x); Panel.Swap(ClockFit().Size, ClockView(), quiet: true); return; }
        EditNoticeRule(n, r => { if (muted) r.Level = NoticeLevel.Silent; else r.Enabled = false; });
        foreach (var x in gone) Host.Notices.Delete(x);
        string app = n.AppName.Length > 0 ? n.AppName : Loc.T("此应用", "This app");
        _noticeNote = (muted ? Loc.T($"{app} 已静音：只在这里显示", $"{app} muted: shown here only") : Loc.T($"已隐藏 {app}：不再接收", $"{app} hidden: no longer received"), () =>
        {
            var settings = Host.Settings.Copy();
            settings.NoticeApps.RemoveAll(r => r.Key == n.AppKey);
            if (before is not null) settings.NoticeApps.Add(before);
            Host.UpdateSettings(settings);
        });
        Panel.Swap(ClockFit().Size, ClockView(), quiet: true);
    }

    private static void EditNoticeRule(Notice n, Action<NoticeAppRule> edit)
    {
        var settings = Host.Settings.Copy();
        var rule = settings.NoticeRule(n.AppKey);
        if (rule is null) settings.NoticeApps.Add(rule = new NoticeAppRule { Key = n.AppKey, Name = n.AppName });
        edit(rule);
        Host.UpdateSettings(settings);
    }

    private FrameworkElement Empty(string glyph, string title, string line)
    {
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        stack.Children.Add(QuickGlyph(glyph, 22, QuickInk));
        var t = QuickText(title, 13, FontWeights.SemiBold);
        t.HorizontalAlignment = HorizontalAlignment.Center;
        t.Margin = new Thickness(0, 8, 0, 2);
        stack.Children.Add(t);
        var l = QuickText(line, 11, opacity: 0.6);
        l.HorizontalAlignment = HorizontalAlignment.Center;
        l.TextAlignment = TextAlignment.Center;
        l.TextWrapping = TextWrapping.Wrap;
        stack.Children.Add(l);
        return stack;
    }

    // --- Calendar ---

    private FrameworkElement CalendarPart()
    {
        var culture = CultureInfo.CurrentCulture;
        var today = DateOnly.FromDateTime(DateTime.Today);
        var from = _clockPicked ?? today;
        var sources = Host.Settings.CalendarSources.ToDictionary(s => s.Id);
        var events = Host.CalendarEvents;

        var grid = new Grid { Margin = new Thickness(0, 4, 0, 0) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(MonthWidth) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });
        grid.RowDefinitions.Add(new RowDefinition());
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(20) });
        var head = CalendarHead();
        Grid.SetColumnSpan(head, 3);
        grid.Children.Add(head);
        var month = Month(events, sources, today, from, culture);
        Grid.SetRow(month, 1);
        grid.Children.Add(month);

        FrameworkElement right = sources.Count == 0 && !events.Any()
            ? EmptyCalendar()
            : AgendaList(events, sources, today, from, culture);
        Grid.SetColumn(right, 2);
        Grid.SetRow(right, 1);
        grid.Children.Add(right);

        var foot = CalendarFoot();
        Grid.SetRow(foot, 2);
        Grid.SetColumnSpan(foot, 3);
        grid.Children.Add(foot);
        return grid;
    }

    private FrameworkElement Month(IReadOnlyList<CalendarEvent> events, IReadOnlyDictionary<Guid, CalendarSource> sources, DateOnly today, DateOnly picked, CultureInfo culture)
    {
        var anchor = new DateOnly(today.Year, today.Month, 1).AddMonths(_clockShift);
        var month = new StackPanel();
        var head = new DockPanel { Height = 26 };
        Button Arrow(string glyph, string name, int by)
        {
            var b = QuickButton(QuickGlyph(glyph, 10, QuickInk), name, () => { _clockShift = DockReplacementClock.Shift(_clockShift, by); Panel.Swap(ClockFit().Size, ClockView(), quiet: true); });
            b.Width = b.Height = 24;
            b.IsEnabled = DockReplacementClock.Shift(_clockShift, by) != _clockShift;
            b.Opacity = b.IsEnabled ? 0.7 : 0.3;
            return b;
        }
        var back = Arrow("", Loc.T("上个月", "Previous month"), -1);
        var next = Arrow("", Loc.T("下个月", "Next month"), 1);
        DockPanel.SetDock(back, Dock.Left);
        DockPanel.SetDock(next, Dock.Right);
        head.Children.Add(back);
        head.Children.Add(next);
        string title = anchor.ToDateTime(TimeOnly.MinValue).ToString("Y", culture);
        var titleButton = QuickButton(QuickText(culture.TextInfo.ToTitleCase(title), 12, FontWeights.SemiBold), Loc.T("今天", "Today"), () =>
        {
            _clockShift = 0;
            _clockPicked = null;
            Panel.Swap(ClockFit().Size, ClockView(), quiet: true);
        });
        titleButton.HorizontalAlignment = HorizontalAlignment.Center;
        head.Children.Add(titleButton);
        month.Children.Add(head);

        var first = culture.DateTimeFormat.FirstDayOfWeek;
        var cells = DockReplacementClock.MonthGrid(anchor, first);
        var names = new UniformGrid { Columns = 7, Margin = new Thickness(0, 0, 0, 2) };
        foreach (var (day, _) in cells.Take(7))
        {
            var n = QuickText(culture.DateTimeFormat.GetShortestDayName(day.DayOfWeek), 10, opacity: 0.45);
            n.HorizontalAlignment = HorizontalAlignment.Center;
            names.Children.Add(n);
        }
        month.Children.Add(names);

        var days = new UniformGrid { Columns = 7, Rows = 6 };
        foreach (var (day, inMonth) in cells) days.Children.Add(DayCell(day, inMonth, day == today, day == picked, DockReplacementClock.Dots(events, day), sources, culture));
        month.Children.Add(days);
        return month;
    }

    private Button DayCell(DateOnly day, bool inMonth, bool today, bool picked, IReadOnlyList<Guid> dots, IReadOnlyDictionary<Guid, CalendarSource> sources, CultureInfo culture)
    {
        var number = QuickText(day.Day.ToString(culture), 13, today ? FontWeights.SemiBold : FontWeights.Normal, opacity: inMonth || today ? 1 : 0.35);
        number.HorizontalAlignment = HorizontalAlignment.Center;
        if (today) number.Foreground = Brushes.White;
        var disc = new Border { Width = 24, Height = 24, CornerRadius = new CornerRadius(12), Background = today ? QuickAccent : null, Child = number };
        var marks = new StackPanel { Orientation = Orientation.Horizontal, Height = 5, HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var id in dots)
            marks.Children.Add(new Border
            {
                Width = 4, Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(1, 0, 1, 0), Opacity = inMonth ? 1 : 0.4,
                Background = sources.TryGetValue(id, out var s) && ColorConverter.ConvertFromString(s.Color) is Color c ? new SolidColorBrush(c) : QuickAccent,
            });
        var face = new Border
        {
            Height = DayHeight, CornerRadius = new CornerRadius(8), Background = picked ? new SolidColorBrush(Color.FromArgb(0x2E, 0xFF, 0xFF, 0xFF)) : Brushes.Transparent,
            Child = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { disc, marks } },
        };
        var button = QuickButton(face, day.ToDateTime(TimeOnly.MinValue).ToString("D", culture), () =>
        {
            _clockPicked = day == DateOnly.FromDateTime(DateTime.Today) ? null : day;
            Panel.Swap(ClockFit().Size, ClockView(), quiet: true);
        }, pressed: picked);
        return button;
    }

    private FrameworkElement AgendaList(IReadOnlyList<CalendarEvent> events, IReadOnlyDictionary<Guid, CalendarSource> sources, DateOnly today, DateOnly from, CultureInfo culture)
    {
        var now = DateTime.Now;
        var list = new StackPanel();
        foreach (var (day, items) in DockReplacementClock.Agenda(events, from))
        {
            var label = QuickText(DockReplacementClock.DayLabel(day, today, culture, Loc.T).ToUpper(culture), 10, FontWeights.SemiBold, opacity: 0.45);
            label.Margin = new Thickness(0, 4, 0, 4);
            list.Children.Add(label);
            if (items.Count == 0) { var none = QuickText(Loc.T("没有日程", "No events"), 12, opacity: 0.35); none.Margin = new Thickness(0, 0, 0, 6); list.Children.Add(none); }
            foreach (var e in items) list.Children.Add(EventRow(e, sources, now, culture));
        }
        return new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
    }

    private FrameworkElement EventRow(CalendarEvent e, IReadOnlyDictionary<Guid, CalendarSource> sources, DateTime now, CultureInfo culture)
    {
        bool past = DockReplacementClock.Past(e, now);
        var row = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
        string? color = sources.GetValueOrDefault(e.Source)?.Color;
        var bar = new Border
        {
            Width = 3, Height = 16, CornerRadius = new CornerRadius(1.5), Margin = new Thickness(0, 0, 10, 0), Opacity = past ? 0.45 : 1,
            Background = color is not null && ColorConverter.ConvertFromString(color) is Color c ? new SolidColorBrush(c) : QuickAccent,
        };
        DockPanel.SetDock(bar, Dock.Left);
        row.Children.Add(bar);
        string time = e.AllDay ? Loc.T("全天", "All day") : e.End > e.Start ? $"{e.Start.ToString("t", culture)} – {e.End.ToString("t", culture)}" : e.Start.ToString("t", culture);
        var when = QuickText(time, 11, opacity: 0.55);
        when.MinWidth = 104;
        DockPanel.SetDock(when, Dock.Left);
        row.Children.Add(when);
        if (!past && e.MeetingLink is { } link)
        {
            var join = QuickButton(QuickGlyph("", 11, QuickInk), Loc.T("加入会议", "Join"), () => UI.OpenUrl(link));
            join.Width = join.Height = 24;
            join.ToolTip = $"{Loc.T("加入会议", "Join")} · {CalendarFeed.LinkUri(link)?.Host}";
            DockPanel.SetDock(join, Dock.Right);
            row.Children.Add(join);
        }
        var title = QuickText(e.Title.Length > 0 ? e.Title : Loc.T("（无标题）", "(No title)"), 12, opacity: past ? 0.6 : 1, trim: true);
        if (e.Location.Length > 0) title.Text += " · " + e.Location;
        row.Children.Add(title);
        if (sources.GetValueOrDefault(e.Source)?.Name is { Length: > 0 } name) row.ToolTip = name;
        return row;
    }

    private FrameworkElement EmptyCalendar()
    {
        var stack = (StackPanel)Empty("", Loc.T("没有连接日历", "No calendar connected"),
            Loc.T("添加 ICS 链接（Google、Outlook、iCloud），DeckIsland 只读取。", "Add an ICS link (Google, Outlook, iCloud). DeckIsland only reads it."));
        var add = PillButton(Loc.T("添加日历", "Add calendar"), () => Host.OpenSettingsPage(SettingsWindow.ConnectionsSettingsPage));
        add.Margin = new Thickness(0, 10, 0, 0);
        add.HorizontalAlignment = HorizontalAlignment.Center;
        stack.Children.Add(add);
        return stack;
    }

    // "Calendar", with refresh and the calendar settings at its end, as Crest's header actions.
    private FrameworkElement CalendarHead()
    {
        var head = new DockPanel();
        var gear = QuickButton(QuickGlyph("\uE9E9", 12, QuickInk), Loc.T("日历设置", "Calendar settings"), () => Host.OpenSettingsPage(SettingsWindow.ConnectionsSettingsPage));
        gear.Width = gear.Height = 28;
        DockPanel.SetDock(gear, Dock.Right);
        head.Children.Add(gear);
        var refresh = QuickButton(QuickGlyph("\uE72C", 12, QuickInk), Loc.T("刷新", "Refresh"), () => _ = Host.RefreshCalendar());
        refresh.Width = refresh.Height = 28;
        refresh.IsEnabled = Host.Settings.CalendarSources.Count > 0 && !Host.CalendarLoading;
        refresh.Opacity = refresh.IsEnabled ? 0.8 : 0.35;
        DockPanel.SetDock(refresh, Dock.Right);
        head.Children.Add(refresh);
        head.Children.Add(QuickText(Loc.T("日历", "Calendar"), 15, FontWeights.SemiBold));
        return head;
    }

    // The age of the calendar, or the sources that failed.
    private FrameworkElement CalendarFoot()
    {
        var failed = Host.Settings.CalendarSources.Where(s => Host.CalendarErrors.ContainsKey(s.Id)).Select(s => $"{(s.Name.Length > 0 ? s.Name : s.Host)}: {Host.CalendarErrors[s.Id]}").ToList();
        string text = failed.Count > 0 ? string.Join(" · ", failed)
            : Host.CalendarLoading ? Loc.T("正在更新…", "Updating…")
            : Host.CalendarFetched is { } at ? Ago(DateTime.Now - at) : "";
        var line = QuickText(text, 10.5, opacity: 0.4, trim: true);
        line.ToolTip = failed.Count > 0 ? text : null;
        return line;
    }

    private static string Ago(TimeSpan span) => span < TimeSpan.FromMinutes(1) ? Loc.T("刚刚", "just now")
        : span < TimeSpan.FromHours(1) ? Loc.T($"{(int)span.TotalMinutes} 分钟前", $"{(int)span.TotalMinutes} min ago")
        : Loc.T($"{(int)span.TotalHours} 小时前", $"{(int)span.TotalHours} h ago");
}
