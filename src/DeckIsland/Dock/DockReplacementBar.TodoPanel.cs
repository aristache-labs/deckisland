using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DeckIsland.Core;
using DeckIsland.Core.Agenda;

namespace DeckIsland;

// The panel the next to-do widget opens over the bar, after Crest's To-Dos: the lists at the left (here Today and Anytime, the two
// DeckIsland keeps: it has no projects), and at the right the new-task field with how many are open, and the tasks, each with its ring
// (a click ticks it) and its due day. It reads and writes the same book as the planner (Host.Agenda.Book).
internal sealed partial class DockReplacementBar
{
    private const double TodoWidth = 640, TodoHeight = 300, TodoListWidth = 190;
    private bool _todoAnytime, _todoRefocus;

    public void ToggleTodos(FrameworkElement from)
    {
        double chrome = 2 * DockReplacementPanels.Pad + 2;
        Panel.Toggle("todo", from, (TodoWidth + chrome, TodoHeight + chrome), TodoView, focus: from.IsKeyboardFocused);
    }

    private FrameworkElement TodoView()
    {
        var host = new ContentControl { Width = TodoWidth, Height = TodoHeight, IsTabStop = false };
        void Build() => host.Content = TodoBody(PanelTheme.Main);
        void Changed() => host.Dispatcher.BeginInvoke(Build, DispatcherPriority.Background);
        host.Loaded += (_, _) => { Host.Agenda.Changed += Changed; _todoRebuild = Build; };
        host.Unloaded += (_, _) => { Host.Agenda.Changed -= Changed; _todoRebuild = null; };
        Build();
        return host;
    }

    private FrameworkElement TodoBody(PanelLook look)
    {
        var today = DateOnly.FromDateTime(DateTime.Today);
        var book = Host.Agenda.Book;
        var order = AgendaCenter.Habits.AgendaDoneTodos;
        var day = book.TodosOf(today, today);
        var shown = AgendaQuery.Arranged(day, order);
        var lists = new[] { (Name: Loc.T("今天", "Today"), Open: day.Main.Where(t => !t.Done).ToList()), (Name: Loc.T("长期", "Anytime"), Open: day.LongTerm.Where(t => !t.Done).ToList()) };
        var items = _todoAnytime ? shown.LongTerm : shown.Main;

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });
        root.RowDefinitions.Add(new RowDefinition());
        var title = UI.Centered(Loc.T("待办", "To-Dos"), 15, look.Primary, FontWeights.SemiBold);
        title.HorizontalAlignment = HorizontalAlignment.Left; title.Margin = new Thickness(2, 0, 0, 0);
        root.Children.Add(title);

        var body = new Grid();
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(TodoListWidth) });
        body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
        body.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetRow(body, 1); root.Children.Add(body);

        // The lists.
        var left = new StackPanel();
        for (int i = 0; i < lists.Length; i++)
        {
            bool on = (i == 1) == _todoAnytime;
            var (name, open) = lists[i];
            int at = i;
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var label = UI.Centered(name, 13.5, on ? look.Primary : look.Secondary, FontWeights.SemiBold); label.HorizontalAlignment = HorizontalAlignment.Left;
            var count = UI.Centered(open.Count.ToString(CultureInfo.CurrentCulture), 11.5, look.Tertiary);
            Grid.SetColumn(count, 1);
            var stack = new StackPanel { Children = { label } };
            var first = open.Count > 0 ? UI.Centered(open[0].Text, 11.5, look.Tertiary) : null;
            if (first is not null) { first.HorizontalAlignment = HorizontalAlignment.Left; first.TextTrimming = TextTrimming.CharacterEllipsis; first.Margin = new Thickness(0, 2, 0, 0); stack.Children.Add(first); }
            row.Children.Add(stack); row.Children.Add(count);
            var card = new Border { Child = row, Padding = new Thickness(10, 8, 10, 8), CornerRadius = new CornerRadius(8), Cursor = System.Windows.Input.Cursors.Hand, Margin = new Thickness(0, 0, 0, 2),
                Background = on ? UI.Brush("#26FFFFFF") : Brushes.Transparent };
            card.MouseLeftButtonUp += (_, _) => { _todoAnytime = at == 1; _todoRefocus = false; TodoRebuild(); };
            left.Children.Add(card);
        }
        body.Children.Add(left);

        // The field and the tasks.
        var right = new Grid();
        right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(40) });
        right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(10) });
        right.RowDefinitions.Add(new RowDefinition());
        Grid.SetColumn(right, 2); body.Children.Add(right);
        right.Children.Add(TodoField(look, today, lists[_todoAnytime ? 1 : 0].Open.Count));

        var list = new StackPanel();
        foreach (var todo in items) list.Children.Add(TodoRow(todo, look));
        if (items.Count == 0)
        {
            var none = UI.Centered(Loc.T("没有待办", "Nothing to do"), 13, look.Tertiary); none.Margin = new Thickness(0, 24, 0, 0);
            list.Children.Add(none);
        }
        var scroll = new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
        Grid.SetRow(scroll, 2); right.Children.Add(scroll);
        return root;
    }

    private Action? _todoRebuild;
    private void TodoRebuild() => _todoRebuild?.Invoke();

    private FrameworkElement TodoField(PanelLook look, DateOnly today, int open)
    {
        var field = new Grid();
        field.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(32) });
        field.ColumnDefinitions.Add(new ColumnDefinition());
        field.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var plus = UI.Centered("+", 18, look.Tertiary);
        var hint = UI.Centered(Loc.T("新任务", "New task"), 14, look.Tertiary); hint.HorizontalAlignment = HorizontalAlignment.Left; hint.IsHitTestVisible = false;
        var box = new TextBox
        {
            Background = Brushes.Transparent, BorderThickness = new Thickness(0), Foreground = UI.Brush(look.Primary), CaretBrush = UI.Brush(look.Primary),
            FontSize = 14, VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 200,
        };
        box.TextChanged += (_, _) => hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        box.KeyDown += (_, e) =>
        {
            if (e.Key != System.Windows.Input.Key.Enter || box.Text.Trim().Length == 0) return;
            _todoRefocus = true;
            Host.Agenda.Book.AddTodo(box.Text, _todoAnytime ? null : today, DateTime.Now);
            e.Handled = true;
        };
        if (_todoRefocus) { _todoRefocus = false; box.Loaded += (_, _) => box.Focus(); }
        var count = UI.Centered(Loc.T($"{open} 个未完成", $"{open} open"), 12, look.Tertiary); count.Margin = new Thickness(8, 0, 12, 0);
        Grid.SetColumn(box, 1); Grid.SetColumn(hint, 1); Grid.SetColumn(count, 2);
        field.Children.Add(plus); field.Children.Add(box); field.Children.Add(hint); field.Children.Add(count);
        return new Border { Child = field, CornerRadius = new CornerRadius(10), Background = UI.Brush("#14FFFFFF"), Padding = new Thickness(6, 0, 0, 0) };
    }

    private FrameworkElement TodoRow(AgendaTodo todo, PanelLook look)
    {
        var row = new Grid { Height = 34, Background = Brushes.Transparent };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(34) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var ring = AgendaFields.Check(look, todo.Done, Loc.T("完成：", "Done: ") + todo.Text);
        ring.VerticalAlignment = VerticalAlignment.Center; ring.HorizontalAlignment = HorizontalAlignment.Center;
        ring.Checked += (_, _) => Host.Agenda.Book.SetDone(todo.Id, true, DateTime.Now);
        ring.Unchecked += (_, _) => Host.Agenda.Book.SetDone(todo.Id, false, DateTime.Now);
        var text = UI.Centered(todo.Text, 14, todo.Done ? look.Tertiary : look.Primary);
        text.HorizontalAlignment = HorizontalAlignment.Left; text.TextTrimming = TextTrimming.CharacterEllipsis;
        if (todo.Done) text.TextDecorations = TextDecorations.Strikethrough;
        Grid.SetColumn(text, 1);
        row.Children.Add(ring); row.Children.Add(text);
        if (todo.Due is { } due)
        {
            bool late = due < DateOnly.FromDateTime(DateTime.Today) && !todo.Done;
            var when = UI.Centered(due.ToDateTime(TimeOnly.MinValue).ToString("ddd d MMM", CultureInfo.CurrentCulture), 12, late ? "#E5484D" : look.Tertiary);
            when.Margin = new Thickness(8, 0, 6, 0);
            Grid.SetColumn(when, 2); row.Children.Add(when);
        }

        // Edit and delete, shown while the pointer is on the row; a double click on the text edits as well.
        void Edit()
        {
            var box = new TextBox
            {
                Text = todo.Text, Background = UI.Brush("#14FFFFFF"), BorderThickness = new Thickness(0), Foreground = UI.Brush(look.Primary), CaretBrush = UI.Brush(look.Primary),
                FontSize = 14, VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 200, Padding = new Thickness(6, 0, 6, 0), Margin = new Thickness(0, 4, 8, 4),
            };
            Grid.SetColumn(box, 1); Grid.SetColumnSpan(box, 3);
            bool done = false;
            void Finish(bool save)
            {
                if (done) return;
                done = true;
                if (save && box.Text.Trim().Length > 0 && box.Text.Trim() != todo.Text) Host.Agenda.Book.SetTodoText(todo.Id, box.Text);
                else TodoRebuild();
            }
            box.KeyDown += (_, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Enter) { Finish(true); e.Handled = true; }
                else if (e.Key == System.Windows.Input.Key.Escape) { Finish(false); e.Handled = true; }
            };
            box.LostKeyboardFocus += (_, _) => Finish(true);
            foreach (var other in row.Children.OfType<UIElement>().Where(c => c != ring).ToList()) row.Children.Remove(other);
            row.Children.Add(box);
            box.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        }
        text.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) { Edit(); e.Handled = true; } };
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Visibility = Visibility.Collapsed, VerticalAlignment = VerticalAlignment.Center };
        tools.Children.Add(GithubKey("\uE70F", Loc.T("编辑", "Edit"), look, Edit));
        tools.Children.Add(GithubKey("\uE74D", Loc.T("删除", "Delete"), look, () => Host.Agenda.Book.RemoveTodo(todo.Id)));
        Grid.SetColumn(tools, 3); row.Children.Add(tools);
        row.MouseEnter += (_, _) => { if (row.Children.OfType<TextBox>().Any()) return; tools.Visibility = Visibility.Visible; };
        row.MouseLeave += (_, _) => tools.Visibility = Visibility.Collapsed;
        return row;
    }
}
