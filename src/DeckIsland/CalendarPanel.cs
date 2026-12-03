using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using DeckIsland.Core;
using DeckIsland.Core.Agenda;

namespace DeckIsland;

// Calendar opening and the compact alert for subscribed calendars.
public partial class MainWindow
{
    internal static string CalendarTitle => Loc.T("日程与待办", "Events and to-dos");

    private void CalendarPage_Click(object sender, RoutedEventArgs e) => OpenCalendarDay(DateOnly.FromDateTime(DateTime.Now));

    private void OpenCalendarDay(DateOnly day)
        => OpenPlanner(new AgendaReveal(day, AgendaView.Events, From: this));

    internal void CalendarChanged(bool page)
    {
        if (_expanded && CurrentPage == DeckPage.Calendar) { _agenda?.Show(force: true); RenderAgendaPage(); }
        if (!_expanded && Settings.ShowsNextEvent(EffectiveStyle)) RenderCompact();
        if (page) foreach (var update in _widgetUpdates.ToList()) update();
    }

    private static string CalendarClock(DateTime time, DeckSettings s) => time.ToString(s.Uses24HourClock ? "HH:mm" : "h:mm tt", CultureInfo.InvariantCulture);

    private FrameworkElement CalendarIcon(double size, string color) =>
        new Viewbox { Width = size, Height = size, Child = new Canvas { Width = 24, Height = 24, Children = { new Path {
            Data = Geometry.Parse("M 5,4 H 19 A 2,2 0 0 1 21,6 V 19 A 2,2 0 0 1 19,21 H 5 A 2,2 0 0 1 3,19 V 6 A 2,2 0 0 1 5,4 Z M 3,10 H 21 M 8,2 V 6 M 16,2 V 6"),
            Stroke = UI.Brush(color), StrokeThickness = 1.8, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round } } } };

    // The subscribed event alert takes the collapsed row until dismissed or the event starts.
    internal CalendarEvent? CalendarNoticeShown { get; private set; }
    // The next opening of the panel goes to the Calendar page: the notice was clicked (ApplyDefaultMusicPage).
    private bool _calendarNoticeOpens;
    private FrameworkElement? _calendarNoticeClose;

    // Whether the pointer is on the notice's ✕ (with a little room around it), where pointing does not open the island.
    private bool OverCalendarNoticeClose()
    {
        if (_expanded || _calendarNoticeClose is not { IsVisible: true } close || PresentationSource.FromVisual(close) is null) return false;
        var at = close.PointFromScreen(Native.WindowsHost.Cursor());
        return at.X >= -6 && at.X <= close.ActualWidth + 6 && at.Y >= -8 && at.Y <= close.ActualHeight + 8;
    }

    internal void ShowCalendarNotice(CalendarEvent? item)
    {
        if (CalendarNoticeShown?.Id == item?.Id) return;
        CalendarNoticeShown = item;
        if (!_expanded) RenderCompact();
    }

    private bool CalendarNoticeRow => CalendarNoticeShown is not null && _alert is null && !FocusCompactOnly && !CompactColumnMode && CanShowReminder;

    // The row: built into CompactAlert, which the quota notice uses too (only one shows at a time).
    private void BuildCalendarNoticeRow()
    {
        var item = CalendarNoticeShown!;
        CompactAlert.Children.Clear();
        double scale = CompactMusicLayout.SafeScale(Collapsed.Scale);
        double width = Math.Max(40, CompactContentWidth(Collapsed));
        string color = _app.Settings.CalendarSources.FirstOrDefault(source => source.Id == item.Source)?.Color ?? Look.Accent;
        double font = CompactMusicLayout.CollapsedTextSize(Settings.QuotaRingStyle, scale, 11.5);

        var icon = CalendarIcon(Math.Round(14 * scale), color);
        icon.VerticalAlignment = VerticalAlignment.Center; icon.Margin = new Thickness(0, 0, 7 * scale, 0);
        var title = new TextBlock { Text = item.Title.Length > 0 ? item.Title : Loc.T("（无标题）", "(No title)"), FontSize = font, FontWeight = FontWeights.SemiBold,
            Foreground = UI.Brush(Look.Primary), TextWrapping = TextWrapping.NoWrap, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var time = new TextBlock { Text = CalendarClock(item.Start, _app.Settings), FontSize = font, Foreground = UI.Brush(Look.Secondary), TextWrapping = TextWrapping.NoWrap,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(7 * scale, 0, 0, 0) };
        var close = new Border { Width = Math.Round(18 * scale), Height = Math.Round(18 * scale), CornerRadius = new CornerRadius(Math.Round(9 * scale)), Background = UI.Brush(Look.FillSelected),
            Margin = new Thickness(7 * scale, 0, 0, 0), Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, ToolTip = Loc.T("关闭", "Close"),
            Child = new Path { Data = Geometry.Parse("M 6,6 L 18,18 M 18,6 L 6,18"), Stroke = UI.Brush(Look.Primary), StrokeThickness = 2.4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                Width = Math.Round(8 * scale), Height = Math.Round(8 * scale), Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        AutomationProperties.SetName(close, Loc.T("关闭日程提醒", "Close the event notice"));
        close.MouseLeftButtonDown += (_, e) => e.Handled = true;
        _calendarNoticeClose = close;
        close.MouseLeftButtonUp += (_, e) => { e.Handled = true; _app.DismissCalendarNotice(item.Id); };

        var line = new DockPanel { VerticalAlignment = VerticalAlignment.Center, LastChildFill = true };
        DockPanel.SetDock(icon, System.Windows.Controls.Dock.Left); DockPanel.SetDock(close, System.Windows.Controls.Dock.Right); DockPanel.SetDock(time, System.Windows.Controls.Dock.Right);
        line.Children.Add(icon); line.Children.Add(close); line.Children.Add(time); line.Children.Add(title);

        // The time left before the start, out of the notice's lead, as a bar that empties under the row.
        double lead = Math.Max(1, _app.Settings.CalendarNoticeMinutes * 60);
        double left = Math.Clamp((item.Start - DateTime.Now).TotalSeconds, 0, lead);
        var fill = new Border { CornerRadius = new CornerRadius(1), Background = UI.Brush(color), RenderTransformOrigin = new Point(0, .5), RenderTransform = new ScaleTransform(left / lead, 1) };
        var track = new Grid { Height = Math.Max(1.5, 2 * scale), Margin = new Thickness(0, 3 * scale, 0, 0), Children = { new Border { CornerRadius = new CornerRadius(1), Background = UI.Brush(Look.Track) }, fill } };
        if (left > 0) ((ScaleTransform)fill.RenderTransform).BeginAnimation(ScaleTransform.ScaleXProperty,
            new System.Windows.Media.Animation.DoubleAnimation(left / lead, 0, TimeSpan.FromSeconds(left)));

        var notice = new StackPanel { Width = width, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent,
            Cursor = Cursors.Hand, Children = { line, track } };
        AutomationProperties.SetName(notice, $"{Loc.T("即将开始", "Starting soon")} · {time.Text} · {title.Text}");
        AutomationProperties.SetLiveSetting(notice, AutomationLiveSetting.Polite);
        // A click opens the panel on the Calendar page; pointing at it opens the panel as always.
        notice.MouseLeftButtonDown += (_, e) =>
        {
            if (!DeckPages.Shown(Settings, DeckPage.Calendar)) return;
            e.Handled = true;
            _calendarNoticeOpens = true;
            if (_expanded) OpenCalendarDay(DateOnly.FromDateTime(DateTime.Now)); else SetExpanded(true);
        };
        CompactAlert.Children.Add(notice);
    }

    // Asked by ApplyDefaultMusicPage as the panel opens.
    private bool OpensOnCalendarNotice()
    {
        if (!_calendarNoticeOpens) return false;
        _calendarNoticeOpens = false;
        _app.Agenda.Reveal(DateOnly.FromDateTime(DateTime.Today), AgendaView.Events, from: this);
        return true;
    }
}
