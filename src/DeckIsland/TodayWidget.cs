using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Shapes;
using DeckIsland.Core;
using DeckIsland.Core.Agenda;

namespace DeckIsland;

public partial class MainWindow
{
    private Border TodayWidget(Border frame)
    {
        frame.CornerRadius = new CornerRadius(Corner(16));
        frame.Padding = new Thickness(12, 4, 12, 4);
        (DateOnly, int, AgendaWeekStart, IReadOnlyList<AgendaSubscription>)? drawn = null;
        IReadOnlyList<AgendaSegment> segments = [];
        ContentPresenter footer = null!;
        DateTime refreshAt = default, previous = default;
        _widgetUpdates.Add(() =>
        {
            var now = DateTime.Now;
            var today = DateOnly.FromDateTime(now);
            var book = _app.Agenda.Book;
            var first = AgendaCenter.Habits.AgendaWeekStart;
            var key = (today, book.Revision, first, PlannerSubscriptions);
            if (drawn != key)
            {
                drawn = key;
                var data = new AgendaData
                {
                    Events = [.. book.Events, .. PlannerSubscriptions.Select(s => s.Event)],
                    Todos = [.. book.Todos], Notes = new(book.Notes)
                };
                segments = AgendaQuery.Segments(data.Events, today);
                var marks = AgendaQuery.Marks(data, AgendaCalendar.WeekStart(today, first), 7);
                var body = TodayContent(today, marks);
                footer = new ContentPresenter();
                body.Children.Add(footer);
                frame.Child = body;
                refreshAt = default;
            }
            // Timed events take precedence over all-day entries. Update only the footer at a boundary.
            bool unchanged = now >= previous && now < refreshAt;
            previous = now;
            if (unchanged) return;
            var next = segments.FirstOrDefault(s => !s.AllDay && s.End > now) ?? segments.FirstOrDefault(s => s.AllDay);
            bool live = next is { AllDay: false } && now >= next.Start;
            refreshAt = next is { AllDay: false } ? live ? next.End : next.Start : now.Date.AddDays(1);
            footer.Content = TodaySummary(today, next, live);
        });
        return frame;
    }

    private FrameworkElement TodayLink(FrameworkElement content, string label, DateOnly day,
        AgendaView view = AgendaView.Events, string? id = null)
    {
        if (!DeckPages.Shown(Settings, DeckPage.Calendar))
        {
            AutomationProperties.SetName(content, label);
            content.ToolTip = label;
            return content;
        }
        var button = WidgetSurface(content, label, () => OpenPlanner(new AgendaReveal(day, view, id, this)));
        button.Padding = new Thickness(0);
        button.ToolTip = label;
        return button;
    }

    private StackPanel TodayContent(DateOnly today, IReadOnlyList<AgendaDayMark> marks)
    {
        var culture = Loc.Culture;
        string coral = Look.Readable("#FF758C");
        int week = ISOWeek.GetWeekOfYear(today.ToDateTime(TimeOnly.MinValue));
        var weekLabel = WeatherText(Loc.T($"第 {week} 周", $"Week {week}"), 11.5);
        weekLabel.Foreground = UI.Brush(Look.Secondary);
        DockPanel.SetDock(weekLabel, System.Windows.Controls.Dock.Right);
        var title = WeatherText(AgendaText.DayTitle(today, today), 14);
        title.FontWeight = FontWeights.SemiBold;
        title.Margin = new Thickness(6, 0, 3, 0);
        var top = new DockPanel { Height = 21, Margin = new Thickness(3, 0, 3, 0),
            Children = { weekLabel, CalendarIcon(16, coral), title } };
        var days = new UniformGrid { Columns = 7, Margin = new Thickness(0, 3, 0, 3) };
        foreach (var mark in marks)
        {
            var date = mark.Day;
            bool current = date == today;
            var letter = WeatherText(culture.DateTimeFormat.GetShortestDayName(date.DayOfWeek), 10.5);
            letter.Foreground = UI.Brush(current ? coral : Look.Secondary);
            var number = WeatherText(date.Day.ToString(culture), 13);
            number.Foreground = UI.Brush(current ? coral : Look.Primary);
            number.FontWeight = current ? FontWeights.Bold : FontWeights.Normal;
            letter.TextAlignment = number.TextAlignment = TextAlignment.Center;
            var dots = new StackPanel { Orientation = Orientation.Horizontal, Height = 5,
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) };
            var labels = new List<string> { date.ToString("D", culture) };
            if (current) labels.Add(Loc.T("今天", "Today"));
            if (mark.Events)
            {
                labels.Add(Loc.T("日程", "Events"));
                dots.Children.Add(new Ellipse { Width = 4, Height = 4, Fill = UI.Brush(coral) });
            }
            if (mark.OpenTodos)
            {
                labels.Add(Loc.T("待办", "To-dos"));
                dots.Children.Add(new Ellipse { Width = 5, Height = 5, Margin = new Thickness(2, 0, 2, 0),
                    StrokeThickness = 1.3, Stroke = UI.Brush(Look.Readable("#3AD6A0")) });
            }
            if (mark.Note)
            {
                labels.Add(Loc.T("便签", "Note"));
                dots.Children.Add(new Border { Width = 5, Height = 2, Margin = new Thickness(1, 0, 0, 0),
                    CornerRadius = new CornerRadius(1), Background = UI.Brush(Look.Readable("#FFB866")) });
            }
            var cell = new Border
            {
                CornerRadius = new CornerRadius(Corner(9)), Height = 44, Margin = new Thickness(1, 0, 1, 0),
                Background = current ? UI.Brush(AgendaDraw.Tint(coral, .16)) : null,
                Child = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { letter, number, dots } }
            };
            var view = mark.Events ? AgendaView.Events : mark.OpenTodos ? AgendaView.Todos : mark.Note ? AgendaView.Note : AgendaView.Events;
            days.Children.Add(TodayLink(cell, string.Join(" · ", labels), date, view));
        }
        return new StackPanel { VerticalAlignment = VerticalAlignment.Center,
            Children = { TodayLink(top, $"{title.Text} · {weekLabel.Text}", today), days } };
    }

    private FrameworkElement TodaySummary(DateOnly day, AgendaSegment? next, bool live)
    {
        var book = _app.Agenda.Book;
        var view = AgendaView.Events;
        string? id = null;
        string tag = "", title, color = Look.Readable("#FF758C");
        if (next is not null)
        {
            tag = next.AllDay ? Loc.T("全天", "All day") : live ? Loc.T("进行中", "Now") : next.Start.ToString(Settings.TimePattern, Loc.Culture);
            title = next.Event.Title;
            id = next.Event.Id;
        }
        else if (book.TodosOf(day, day).Main.FirstOrDefault(t => !t.Done) is { } todo)
        {
            tag = WidgetLayout.Name(WidgetKind.Todo);
            title = todo.Text;
            id = todo.Id;
            view = AgendaView.Todos;
            color = Look.Readable("#3AD6A0");
        }
        else if (book.Note(day) is { } note)
        {
            tag = WidgetLayout.Name(WidgetKind.Note);
            title = note.Trim();
            view = AgendaView.Note;
            color = Look.Readable("#FFB866");
        }
        else title = Loc.T("今天没有更多日程", "No more events today");

        var row = new DockPanel { Height = 21, Margin = new Thickness(3, 1, 3, 0) };
        if (tag.Length > 0)
        {
            var label = WeatherText(tag, 11.5);
            label.Foreground = UI.Brush(color);
            label.FontWeight = FontWeights.SemiBold;
            label.Margin = new Thickness(0, 0, 7, 0);
            row.Children.Add(label);
        }
        var text = WeatherText(title.ReplaceLineEndings(" "), 12);
        if (tag.Length == 0) text.Foreground = UI.Brush(Look.Secondary);
        row.Children.Add(text);
        return TodayLink(row, $"{tag} {text.Text}".Trim(), day, view, id);
    }
}
