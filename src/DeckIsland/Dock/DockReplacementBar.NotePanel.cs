using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using DeckIsland.Core;
using DeckIsland.Core.Agenda;

namespace DeckIsland;

// The panel the note widget opens over the bar: today's note, as the island's planner holds it (the same book, a blank note removed): a
// box saved a moment after typing stops and when it loses the keyboard, under the day's name.
internal sealed partial class DockReplacementBar
{
    private const double NoteWidth = 440, NoteHeight = 260;

    public void ToggleNote(FrameworkElement from) =>
        Panel.ToggleSized("note", from, DockPanelResize.Inside((NoteWidth, NoteHeight), (260, 150), NoteView, stretches: true), focus: true);

    private FrameworkElement NoteView((double W, double H) size)
    {
        var look = PanelTheme.Main;
        var today = DateOnly.FromDateTime(DateTime.Today);
        var book = Host.Agenda.Book;
        var root = new Grid { Width = size.W, Height = size.H };
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(30) });
        root.RowDefinitions.Add(new RowDefinition());
        var head = new Grid();
        var title = UI.Centered(Loc.T("便签", "Note"), 15, look.Primary, FontWeights.SemiBold); title.HorizontalAlignment = HorizontalAlignment.Left; title.Margin = new Thickness(2, 0, 0, 0);
        var date = UI.Centered(AgendaText.DayTitle(today, today), 12, look.Secondary); date.HorizontalAlignment = HorizontalAlignment.Right; date.Margin = new Thickness(0, 0, 34, 0);
        head.Children.Add(title); head.Children.Add(date);
        root.Children.Add(head);

        var box = new TextBox
        {
            Text = book.Note(today) ?? "", AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, VerticalContentAlignment = VerticalAlignment.Top,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Background = Brushes.Transparent, BorderThickness = new Thickness(0), FontSize = 14,
            Foreground = UI.Brush(look.Primary), CaretBrush = UI.Brush(look.Primary), Padding = new Thickness(2, 4, 2, 2),
        };
        TextBlock.SetLineHeight(box, 21); TextBlock.SetLineStackingStrategy(box, LineStackingStrategy.BlockLineHeight);
        System.Windows.Automation.AutomationProperties.SetName(box, Loc.T("便签", "Note"));
        NoteEditor.Attach(box);
        var list = AgendaDraw.IconButton(look, NoteEditor.Icon, NoteEditor.ChecklistName, () => { box.Focus(); NoteEditor.Toggle(box); }, 26, 24, 15);
        list.HorizontalAlignment = HorizontalAlignment.Right; list.VerticalAlignment = VerticalAlignment.Center;
        head.Children.Add(list);
        var hint = UI.Centered(Loc.T("写点什么", "Write something"), 14, look.Tertiary);
        hint.HorizontalAlignment = HorizontalAlignment.Left; hint.VerticalAlignment = VerticalAlignment.Top; hint.Margin = new Thickness(4, 6, 0, 0); hint.IsHitTestVisible = false;
        hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var body = new Grid { Children = { box, hint } };
        Grid.SetRow(body, 1); root.Children.Add(body);

        bool dirty = false;
        var save = new DispatcherTimer { Interval = TimeSpan.FromSeconds(.8) };
        void Save() { save.Stop(); if (!dirty) return; dirty = false; book.SetNote(today, box.Text); }
        save.Tick += (_, _) => Save();
        box.TextChanged += (_, _) => { hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; dirty = true; save.Stop(); save.Start(); };
        box.LostKeyboardFocus += (_, _) => Save();
        // Closing the panel keeps what was typed.
        root.Unloaded += (_, _) => Save();
        root.Loaded += (_, _) => { box.Focus(); box.CaretIndex = box.Text.Length; };
        return root;
    }
}
