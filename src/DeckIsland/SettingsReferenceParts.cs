using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using DeckIsland.Core;

namespace DeckIsland;

// The parts the reference pages share beside cards and tiles: a page's banner with its main switch, a colored status box, a
// caption over a set of choices, a preview's stage, and the lines and links that go with them.
public sealed partial class SettingsWindow
{
    private enum BoxTone { Neutral, Good, Caution, Problem }

    private const string CheckIcon = "M5 13l4 4L19 7", WarnIcon = "M12 3l10 18H2zM12 10v5M12 18h.01",
        InfoIcon = "M12 3a9 9 0 1 0 0 18a9 9 0 1 0 0-18zM12 11v5M12 8h.01", SunIcon = "M12 8a4 4 0 1 0 0 8a4 4 0 1 0 0-8zM12 2v3M12 19v3M2 12h3M19 12h3M5 5l2 2M17 17l2 2M19 5l-2 2M7 17l-2 2",
        LockIcon = "M5 11h14v10H5zM8 11V7a4 4 0 0 1 8 0v4", PlayIcon = "M7 5l11 7-11 7z", UpIcon = "M6 15l6-6 6 6", DownIcon = "M6 9l6 6 6-6",
        CrossIcon = "M6 6l12 12M18 6L6 18", RefreshIcon = "M20 12a8 8 0 1 1-2.5-5.8L20 8.5M20 4v4.5h-4.5", ResetIcon = "M4 12a8 8 0 1 0 2.5-5.8L4 8.5M4 4v4.5h4.5";

    private static SolidColorBrush Faded(string color, double opacity)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(color)) { Opacity = opacity };
        brush.Freeze();
        return brush;
    }

    private string ToneInk(BoxTone tone) => tone switch
    {
        BoxTone.Good => _palette.Positive,
        BoxTone.Caution => CautionColor,
        BoxTone.Problem => _palette.Negative,
        _ => TextPrimary
    };

    // How something stands, across the card: an icon, a title in the state's color, a line about it, and what can be done.
    private Border StatusBox(BoxTone tone, string title, string text, params UIElement[] actions) => StatusBox(tone, title, text.Length > 0 ? Description(text) : null, actions);

    // The same with its line given, for words that change while the box is shown.
    private Border StatusBox(BoxTone tone, string title, TextBlock? about, params UIElement[] actions)
    {
        string ink = ToneInk(tone);
        var line = new DockPanel { MinHeight = 40 };
        if (actions.Length > 0)
        {
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
            foreach (var action in actions)
            {
                if (buttons.Children.Count > 0 && action is FrameworkElement next) next.Margin = new Thickness(8, 0, 0, 0);
                buttons.Children.Add(action);
            }
            DockPanel.SetDock(buttons, Dock.Right); line.Children.Add(buttons);
        }
        if (tone != BoxTone.Neutral)
        {
            var icon = LineIcon(tone == BoxTone.Good ? CheckIcon : WarnIcon, 18, ink);
            icon.Margin = new Thickness(2, 0, 16, 0); icon.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(icon, Dock.Left); line.Children.Add(icon);
        }
        var name = TextLine(title, 13, ink, FontWeights.SemiBold); name.TextWrapping = TextWrapping.Wrap;
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name } };
        if (about is not null) words.Children.Add(about);
        line.Children.Add(words);
        return new Border
        {
            Child = line, Padding = new Thickness(14, 10, 14, 10), Margin = new Thickness(0, 0, 0, TileGap), CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1),
            Background = tone == BoxTone.Neutral ? UI.Brush(_palette.Tile) : Faded(ink, .1), BorderBrush = tone == BoxTone.Neutral ? UI.Brush(_palette.RowDivider) : Faded(ink, .35), Tag = NoDivider
        };
    }

    // The page's main switch across its top, tinted: a large icon, the name with an optional badge, lines about it, the control.
    private Border Banner(string icon, string tone, string title, UIElement? badge, FrameworkElement control, params UIElement[] lines)
    {
        var row = new DockPanel { Margin = new Thickness(24, 20, 24, 20) };
        var tile = new Border
        {
            Width = 52, Height = 52, CornerRadius = new CornerRadius(13), Margin = new Thickness(0, 0, 22, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false,
            Background = Faded(tone, .16), BorderBrush = Faded(tone, .4), BorderThickness = new Thickness(1), Child = Stroke(icon, 24, 24, _palette.Dark ? tone : TextSecondary)
        };
        DockPanel.SetDock(tile, Dock.Left); row.Children.Add(tile);
        control.VerticalAlignment = VerticalAlignment.Center; control.Margin = new Thickness(20, 0, 0, 0);
        DockPanel.SetDock(control, Dock.Right); row.Children.Add(control);
        var name = TextLine(title, 18, TextPrimary, FontWeights.Bold);
        var heading = new StackPanel { Orientation = Orientation.Horizontal, Children = { name } };
        if (badge is not null) heading.Children.Add(badge);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { heading } };
        foreach (var line in lines) words.Children.Add(line);
        row.Children.Add(words);
        var wash = new Border { CornerRadius = new CornerRadius(15), Child = row };
        var top = (Color)ColorConverter.ConvertFromString(tone); top.A = 34;
        var bottom = top; bottom.A = 8;
        wash.Background = new LinearGradientBrush(top, bottom, 90);
        return new Border
        {
            Child = wash, Margin = new Thickness(0, 0, 0, 20), CornerRadius = new CornerRadius(16), Background = UI.Brush(_palette.Card),
            BorderBrush = Faded(tone, .3), BorderThickness = new Thickness(1)
        };
    }

    // An icon drawn on the reference icons' 24-unit grid, at any size.
    private static Viewbox LineIcon(string data, double size, string color) => new() { Width = size, Height = size, Child = Stroke(data, 24, 24, color) };

    // A small word on a tinted ground: "On" beside a name.
    private Border Badge(string text, BoxTone tone)
    {
        string ink = tone == BoxTone.Neutral ? TextSecondary : ToneInk(tone);
        var word = TextLine(text, 11.5, ink, FontWeights.SemiBold);
        return new Border { Child = word, Padding = new Thickness(8, 2, 8, 3), Margin = new Thickness(10, 0, 0, 0), CornerRadius = new CornerRadius(6), Background = Faded(ink, .15), VerticalAlignment = VerticalAlignment.Center };
    }

    // Words with keys among them, each key drawn as a cap: "{Win + A}" in the text is a key.
    private WrapPanel KeyLine(string text)
    {
        var line = new WrapPanel();
        foreach (var part in text.Split('{', '}').Select((words, index) => (Words: words, Key: index % 2 == 1)))
        {
            if (part.Words.Trim().Length == 0) continue;
            var word = TextLine(part.Words.Trim(), part.Key ? 11.5 : 12.5, part.Key ? TextPrimary : TextSecondary, part.Key ? FontWeights.SemiBold : null);
            word.VerticalAlignment = VerticalAlignment.Center;
            if (!part.Key) { word.Margin = new Thickness(0, 0, 6, 0); line.Children.Add(word); continue; }
            line.Children.Add(new Border { Child = word, Padding = new Thickness(7, 2, 7, 3), Margin = new Thickness(0, 0, 6, 0), CornerRadius = new CornerRadius(5), Background = UI.Brush(_palette.Tile), BorderBrush = UI.Brush(_palette.ButtonBorder), BorderThickness = new Thickness(1) });
        }
        return line;
    }

    // The line across a card above its footer.
    private Border FooterRule() => new() { Height = 1, Background = UI.Brush(_palette.RowDivider), Margin = new Thickness(-20, 10, -20, 16), Tag = NoDivider };

    // A choice shown as pictures: a card per option with its picture, its name and a radio mark.
    private WrapPanel PictureChoices<T>(string title, IEnumerable<T> options, T selected, Func<T, string> name, Func<T, FrameworkElement> picture, double width, Action<T> chosen)
    {
        var cards = new WrapPanel { Margin = new Thickness(0, 0, -12, 0), Tag = NoDivider };
        AutomationProperties.SetName(cards, title);
        foreach (var option in options)
        {
            var card = new RadioButton
            {
                Style = (Style)FindResource("DockVersionTile"), GroupName = title, IsChecked = EqualityComparer<T>.Default.Equals(option, selected),
                Width = width, Margin = new Thickness(0, 0, 12, 12), Tag = name(option), Content = picture(option)
            };
            AutomationProperties.SetName(card, title + ", " + name(option));
            card.Checked += (_, _) => chosen(option);
            cards.Children.Add(card);
        }
        return cards;
    }

    // Plain words inside a card, between its tiles.
    private TextBlock CardNote(string text)
    {
        var note = TextLine(text, 12.5, TextSecondary); note.TextWrapping = TextWrapping.Wrap; note.Margin = new Thickness(0, 2, 0, 12); note.Tag = NoDivider;
        return note;
    }

    // Plain words on the page, under the cards.
    private void PageNote(string text, string? icon = null)
    {
        var note = TextLine(text, 12.5, TextTertiary); note.TextWrapping = TextWrapping.Wrap;
        var line = new DockPanel { Margin = new Thickness(4, 4, 4, 14) };
        if (icon is not null)
        {
            var mark = LineIcon(icon, 14, TextTertiary); mark.Margin = new Thickness(0, 0, 8, 0); mark.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(mark, Dock.Left); line.Children.Add(mark);
        }
        line.Children.Add(note);
        _content.Children.Add(line);
    }

    // What a list says while it is empty, in a dashed frame.
    private Grid EmptyBox(string text)
    {
        var words = TextLine(text, 12.5, TextTertiary); words.HorizontalAlignment = HorizontalAlignment.Center; words.TextAlignment = TextAlignment.Center;
        words.TextWrapping = TextWrapping.Wrap; words.Margin = new Thickness(16, 30, 16, 30);
        return new Grid
        {
            Tag = NoDivider, Margin = new Thickness(0, 0, 0, TileGap),
            Children = { new Rectangle { RadiusX = 10, RadiusY = 10, Stroke = UI.Brush(_palette.ButtonBorder), StrokeThickness = 1, StrokeDashArray = [4, 3] }, words }
        };
    }

    // A name with what it stands for under it, across the card: a fact that is only read.
    private StackPanel Fact(string title, UIElement value) => new() { Children = { SettingLabel(title), value } };

    // The small capitals over a set of choices that needs no tile.
    private TextBlock Caption(string text)
    {
        var caption = TextLine(text.ToUpperInvariant(), 11, TextTertiary, FontWeights.SemiBold); caption.Margin = new Thickness(0, 4, 0, 8); caption.Tag = NoDivider;
        AutomationProperties.SetName(caption, text);
        return caption;
    }

    // The dark (in the light theme, pale) stage a collapsed island's preview stands on.
    private Border PreviewStage(string name)
    {
        var stage = new Border
        {
            Height = 76, CornerRadius = new CornerRadius(12), Background = UI.Brush(_palette.Dark ? "#0D0D10" : "#ECEEF4"), BorderBrush = UI.Brush(_palette.RowDivider), BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 0, 12), IsHitTestVisible = false, Tag = NoDivider
        };
        AutomationProperties.SetName(stage, name);
        return stage;
    }

    // The collapsed island in a preview: the theme's own surface, outlined so that a black one shows on the dark stage.
    private Border PreviewIsland(string surface, UIElement content) => new()
    {
        Background = UI.Brush(surface), CornerRadius = new CornerRadius(17), Height = 34, Padding = new Thickness(14, 0, 14, 0), BorderBrush = UI.Brush(_palette.ButtonBorder), BorderThickness = new Thickness(1),
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Child = content
    };

    // A page of DeckIsland's own that a card points at: blue text with an arrow.
    private Button PageLink(string text, int page)
    {
        var link = ActionButton(text + " ›", () => ShowPage(page));
        link.Style = (Style)FindResource("SettingsLink"); link.Foreground = UI.Brush(_palette.Link); link.FontWeight = FontWeights.SemiBold; link.FontSize = 13;
        AutomationProperties.SetName(link, text);
        return link;
    }

    // A stroked icon that takes its button's color, so that it follows the button's hover.
    private static Viewbox ButtonIcon(string data, double size)
    {
        var icon = LineIcon(data, size, "#FFFFFF");
        ((Path)icon.Child).SetBinding(Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground")
        { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1) });
        return icon;
    }

    // An outlined square button with only an icon.
    private Button IconButton(string icon, string name, Action action, double size = 34)
    {
        var button = Outline(ActionButton("", action)); button.Content = ButtonIcon(icon, 13); button.ToolTip = name;
        button.Width = size; button.Height = size; button.MinHeight = size; button.Padding = new Thickness(0);
        AutomationProperties.SetName(button, name);
        return button;
    }

    // Up and down beside a row that can also be dragged.
    private Button ArrowButton(bool up, string name, Action action)
    {
        var button = new Button { Style = (Style)FindResource("SettingsGlyphButton"), Content = ButtonIcon(up ? UpIcon : DownIcon, 14), Width = 30, Height = 30, Padding = new Thickness(0), ToolTip = up ? Loc.T("上移", "Move up") : Loc.T("下移", "Move down") };
        AutomationProperties.SetName(button, (up ? Loc.T("上移：", "Move up: ") : Loc.T("下移：", "Move down: ")) + name);
        button.Click += (_, _) => action();
        button.IsEnabledChanged += (_, _) => button.Opacity = button.IsEnabled ? 1 : .35;
        return button;
    }

    // The square at the start of a list's row, with the row's number, letters or color in it.
    private Border Mark(UIElement content, double size = 34) => new()
    {
        Width = size, Height = size, CornerRadius = new CornerRadius(9), Background = UI.Brush(_palette.Dark ? "#26262D" : "#E8EAF1"), Child = content, VerticalAlignment = VerticalAlignment.Center
    };

    private Border Mark(string text, double size = 34)
    {
        var word = TextLine(text, 13, TextPrimary, FontWeights.Bold); word.HorizontalAlignment = HorizontalAlignment.Center; word.VerticalAlignment = VerticalAlignment.Center;
        return Mark(word, size);
    }

    // The letters a name without an icon shows: two of a Latin name, the first character of any other.
    private static string Initials(string name, int count = 2)
    {
        string trimmed = name.Trim();
        if (trimmed.Length == 0) return "?";
        return trimmed[0] < 0x250 ? trimmed[..Math.Min(count, trimmed.Length)].ToUpperInvariant() : trimmed[..(char.IsHighSurrogate(trimmed[0]) && trimmed.Length > 1 ? 2 : 1)];
    }

    // A list's row drawn as a tile of its own; the pitch AttachDrag needs is its height and the gap under it.
    private Border ListTile(Grid row, double height, object tag) => new RowTile
    {
        Child = row, Height = height, Tag = tag, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(0, 0, 0, ListGap), CornerRadius = new CornerRadius(10), RenderTransform = new TranslateTransform(),
        Background = UI.Brush(_palette.Tile), BorderBrush = UI.Brush(_palette.RowDivider), BorderThickness = new Thickness(1)
    };
    private const double ListGap = 8;
    // Told from a plain row by its type, so that a drag gives it back its own ground.
    private sealed class RowTile : Border;

    // The main action of a card, at the right of its header: a plus and what it adds.
    private Button AddButton(string text, Action action)
    {
        var button = ActionButton("+ " + text, action, primary: true);
        AutomationProperties.SetName(button, text);
        return button;
    }

    // Moves a numbered row one place; the rows are renumbered and saved by save.
    private Button RowArrow(int delta, string name, Func<Border> tile, Panel rows, Action<Panel> save)
    {
        Button arrow = null!;
        arrow = ArrowButton(delta < 0, name, () =>
        {
            var row = tile();
            int to = rows.Children.IndexOf(row) + delta;
            if (to < 0 || to >= rows.Children.Count) return;
            rows.Children.Remove(row); rows.Children.Insert(to, row);
            save(rows);
            // At the end of the list this arrow is off; the other one keeps the keyboard in the row.
            (arrow.IsEnabled ? arrow : ((Panel)arrow.Parent).Children.OfType<Button>().First(other => other.Tag is int && other != arrow)).Focus();
        });
        arrow.Tag = delta;
        return arrow;
    }

    // The number at the start of such a row, by which it is also dragged (RefreshRowNumbers).
    private GripHandle NumberHandle() => new() { Background = Brushes.Transparent, Cursor = System.Windows.Input.Cursors.SizeAll, VerticalAlignment = VerticalAlignment.Center,
        Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { DragGlyph(), Mark("") } } };

    private static Border HandleNumber(GripHandle handle) => (Border)((Panel)handle.Child).Children[1];

    // The mark that says a row can be dragged.
    private TextBlock DragGlyph() => new()
    {
        Text = "\uE76F", FontFamily = DockSymbols, FontSize = 18, Foreground = UI.Brush(TextSecondary),
        VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0)
    };
}
