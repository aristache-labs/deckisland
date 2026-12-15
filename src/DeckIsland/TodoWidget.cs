using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using DeckIsland.Core;
using DeckIsland.Core.Agenda;

namespace DeckIsland;

public partial class MainWindow
{
    private const int TodoRows = 2;

    private Border TodoWidget(Border frame)
    {
        frame.CornerRadius = new CornerRadius(Corner(16));
        frame.Padding = new Thickness(15, 5, 15, 5);
        (DateOnly, int, AgendaDoneTodos)? drawn = null;
        void Refresh()
        {
            var today = DateOnly.FromDateTime(DateTime.Today);
            var book = _app.Agenda.Book;
            var order = AgendaCenter.Habits.AgendaDoneTodos;
            var key = (today, book.Revision, order);
            if (drawn == key) return;
            drawn = key;
            var day = book.TodosOf(today, today);
            var visible = AgendaQuery.Arranged(day, order);
            // Count hidden completions too, so checking the last task fills the meter.
            bool anytime = day.Main.Count == 0 && day.LongTerm.Count > 0;
            frame.Child = TodoContent(today, anytime ? visible.LongTerm : visible.Main,
                anytime ? day.LongTerm : day.Main, anytime, day.CarryOver, Refresh);
        }
        _widgetUpdates.Add(Refresh);
        return frame;
    }

    private FrameworkElement TodoContent(DateOnly today, IReadOnlyList<AgendaTodo> items,
        IReadOnlyList<AgendaTodo> all, bool anytime, AgendaCarryOver? carry, Action refresh)
    {
        string mint = Look.Readable("#3AD6A0");
        int done = all.Count(item => item.Done);
        string title = anytime ? Loc.T("长期", "Anytime") : WidgetLayout.Name(WidgetKind.Todo);
        var heading = WeatherText(title, 14);
        heading.FontWeight = FontWeights.SemiBold;
        var summary = new DockPanel();
        if (all.Count > 0)
        {
            var count = WeatherText(Loc.T($"已完成 {done}/{all.Count}", $"{done}/{all.Count} done"), 11.5);
            count.Foreground = UI.Brush(mint);
            count.Margin = new Thickness(6, 0, 6, 0);
            DockPanel.SetDock(count, System.Windows.Controls.Dock.Right);
            summary.Children.Add(count);
        }
        summary.Children.Add(heading);
        var open = WidgetSurface(summary, Loc.T("打开今天的待办", "Open today's to-dos"), () => OpenTodos());
        open.Padding = new Thickness(0);
        var plus = WidgetSurface(AgendaDraw.CentredIcon(AgendaDraw.Plus, 14, mint),
            Loc.T("添加待办", "Add to-do"), () => OpenTodos(add: true));
        plus.Height = plus.Width = 24;
        plus.Background = UI.Brush(Look.Hex("fillSelected"));
        plus.Padding = new Thickness(0);
        DockPanel.SetDock(plus, System.Windows.Controls.Dock.Right);
        var header = new DockPanel { Children = { plus, open } };
        var body = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { header } };
        if (all.Count > 0)
        {
            var track = new Grid();
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(done, GridUnitType.Star) });
            track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(all.Count - done, GridUnitType.Star) });
            if (done > 0) track.Children.Add(new Border { Background = UI.Brush(mint), CornerRadius = new CornerRadius(2) });
            body.Children.Add(new Border { Background = UI.Brush(Look.Hex("track")), CornerRadius = new CornerRadius(2),
                Child = track, Height = 4, Margin = new Thickness(0, 5, 0, 5) });
        }
        foreach (var item in items.Take(TodoRows))
            body.Children.Add(TodoRow(item, today, mint, refresh));
        if (items.Count == 0)
        {
            string hint = carry is not null ? Loc.T($"查看之前的 {carry.Count} 项待办", $"Review {carry.Count} earlier to-dos")
                : done > 0 ? Loc.T("全部完成", "All caught up")
                : Loc.T("添加今天的第一项待办", "Add your first to-do today");
            var message = WeatherText(hint, 12);
            message.Foreground = UI.Brush(done > 0 ? mint : Look.Secondary);
            var empty = WidgetSurface(message, hint, () => OpenTodos(add: carry is null && done == 0));
            empty.Height = 36;
            empty.Padding = new Thickness(0);
            body.Children.Add(empty);
        }
        AutomationProperties.SetName(body, Loc.T($"{title}，共 {all.Count} 项，已完成 {done} 项", $"{title}, {done} of {all.Count} complete"));
        return body;
    }

    private FrameworkElement TodoRow(AgendaTodo item, DateOnly today, string mint, Action refresh)
    {
        var mark = WidgetSurface(TodoMark(item.Done, mint, Look.Secondary, Look.Hex("surface"), 15),
            (item.Done ? Loc.T("标为未完成：", "Reopen: ") : Loc.T("标为完成：", "Complete: ")) + item.Text,
            () => { _app.Agenda.Book.SetDone(item.Id, !item.Done, DateTime.Now); refresh(); });
        mark.Width = 26;
        mark.Margin = new Thickness(-5, 0, 0, 0);
        mark.Padding = new Thickness(0);
        var details = new DockPanel();
        string tooltip = item.Text;
        if (!item.Done && item.Due is { } due)
        {
            bool late = AgendaQuery.Overdue(item, today);
            var badge = WeatherText(late ? Loc.T("已逾期", "Overdue") : due == today ? Loc.T("今天", "Today") : AgendaText.Date(due), 11);
            badge.Foreground = UI.Brush(late ? Look.Hex("danger") : Look.Readable("#FFB866"));
            badge.Margin = new Thickness(6, 0, 0, 0);
            DockPanel.SetDock(badge, System.Windows.Controls.Dock.Right);
            details.Children.Add(badge);
            tooltip += " · " + AgendaText.Due(due, today);
        }
        var text = WeatherText(item.Text, 12.5);
        if (item.Done) { text.Foreground = UI.Brush(Look.Secondary); text.TextDecorations = TextDecorations.Strikethrough; }
        details.Children.Add(text);
        var link = WidgetSurface(details, tooltip, () => OpenTodos(item.Id));
        link.ToolTip = tooltip;
        link.Padding = new Thickness(2, 0, 0, 0);
        return new DockPanel { Height = 26, Children = { mark, link } };
    }

    // An empty ring while open; a filled disc with a check once done.
    internal static FrameworkElement TodoMark(bool done, string accent, string ring, string check, double size)
    {
        var grid = new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        grid.Children.Add(new Ellipse { Stroke = done ? null : UI.Brush(ring), StrokeThickness = 1.5, Fill = done ? UI.Brush(accent) : Brushes.Transparent });
        if (done)
            grid.Children.Add(new Path { Data = Geometry.Parse("M 0,3 L 2.6,5.6 L 7.5,0.5"), Stroke = UI.Brush(check), StrokeThickness = 1.5, Width = size * .5, Height = size * .4,
                Stretch = Stretch.Uniform, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        return grid;
    }

    private void OpenTodos(string? id = null, bool add = false)
    {
        if (!DeckPages.Shown(Settings, DeckPage.Calendar))
        {
            _app.OpenSettingsPage(2); // Expanded view contains Show Events and to-dos.
            return;
        }
        OpenPlanner(new AgendaReveal(DateOnly.FromDateTime(DateTime.Today), AgendaView.Todos, id, this));
        if (add) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
        {
            if (_expanded && CurrentPage == DeckPage.Calendar) _agenda?.FocusTodoInput();
        });
    }
}
