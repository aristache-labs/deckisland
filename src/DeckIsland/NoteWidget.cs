using System.Windows;
using System.Windows.Controls;
using DeckIsland.Core;
using DeckIsland.Core.Agenda;

namespace DeckIsland;

public partial class MainWindow
{
    private Border NoteWidget(Border frame)
    {
        frame.CornerRadius = new CornerRadius(Corner(16));
        frame.Padding = new Thickness(0);
        (DateOnly, string)? drawn = null;
        _widgetUpdates.Add(() =>
        {
            var day = DateOnly.FromDateTime(DateTime.Today);
            string text = _app.Agenda.Book.Note(day) ?? "";
            if (drawn == (day, text)) return;
            drawn = (day, text);
            frame.Child = NoteContent(day, text.Trim());
        });
        return frame;
    }

    private Button NoteContent(DateOnly day, string text)
    {
        string amber = Look.Readable("#FFB866");
        var title = WeatherText(WidgetLayout.Name(WidgetKind.Note), 14);
        title.FontWeight = FontWeights.SemiBold;
        var date = WeatherText(AgendaText.DayTitle(day, day), 11.5);
        date.Foreground = UI.Brush(Look.Secondary);
        date.HorizontalAlignment = HorizontalAlignment.Right;
        date.Margin = new Thickness(6, 0, 9, 0);
        var edit = new Border
        {
            Width = 24, Height = 24, CornerRadius = new CornerRadius(12),
            Background = UI.Brush(Look.Hex("fillSelected")),
            Child = AgendaDraw.CentredIcon("M3 21L4 16.5L16.5 4A2.1 2.1 0 0 1 20 7.5L7.5 20Z M14 6.5L17.5 10", 14, amber)
        };
        DockPanel.SetDock(edit, System.Windows.Controls.Dock.Right);
        var header = new DockPanel { Children = { edit, title, date } };

        bool empty = text.Length == 0;
        var preview = WeatherText(empty ? Loc.T("写下今天的想法", "Write a note for today") : text, 12.5);
        preview.Foreground = UI.Brush(empty ? Look.Secondary : Look.Primary);
        preview.TextWrapping = TextWrapping.Wrap;
        preview.LineHeight = 18;
        preview.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        preview.VerticalAlignment = VerticalAlignment.Top;
        var excerpt = new Border
        {
            BorderBrush = UI.Brush(amber), BorderThickness = new Thickness(2, 0, 0, 0),
            Padding = new Thickness(9, 0, 0, 0), Margin = new Thickness(0, 10, 0, 2),
            Height = 54, Child = preview
        };
        var body = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { header, excerpt } };
        string action = empty ? Loc.T("添加今天的便签", "Add today's note") : Loc.T("编辑今天的便签", "Edit today's note");
        var button = WidgetSurface(body, empty ? action : $"{action} · {text}", OpenNote, new CornerRadius(Corner(16)));
        button.Padding = new Thickness(15, 5, 15, 5);
        return button;
    }

    private void OpenNote()
    {
        if (!_app.Agenda.Ready) return;
        if (!DeckPages.Shown(Settings, DeckPage.Calendar))
        {
            new NoteDialog(_app, Settings.Theme, Look.Current).ShowDialog();
            return;
        }
        OpenPlanner(new AgendaReveal(DateOnly.FromDateTime(DateTime.Today), AgendaView.Note, From: this));
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, () =>
        {
            if (_expanded && CurrentPage == DeckPage.Calendar) _agenda?.FocusNoteInput();
        });
    }
}
