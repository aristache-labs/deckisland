using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using DeckIsland.Core;
using DeckIsland.Core.Notices;

namespace DeckIsland;

// The General page's own layout, after the settings pages of Untitled UI: each section is a card with a title and a line about
// it, and inside it every row has the setting's name and a short description at the left and its control at the right, starting
// on the same column for every row. Only General uses these; the shared Row, Toggle, Group and SliderRow serve the other pages,
// so General's rows are built by them and reshaped here (Reflow).
public partial class SettingsWindow
{
    // The label column takes two parts of the row and at most 240; the control column the rest, about 290 at the narrowest window,
    // which the widest control (the window rules' three choices) fits.
    private const double LabelColumnMin = 180, LabelColumnMax = 240, SliderColumn = 280, GeneralCombo = 200, ThemeCardWidth = 88;

    // Marks a card part that follows the row above it without a line between them, such as the font preview.
    private const string NoDivider = "no-divider", StretchControl = "stretch-control", HalfTile = "half-tile", CenteredHalfTile = "centered-half-tile";

    // A row's short description: kept as the row's automation help text, which a screen reader announces as well, and drawn
    // under the setting's name when the card lays the row out.
    private static T Describe<T>(T row, string description) where T : FrameworkElement
    {
        AutomationProperties.SetHelpText(row, description);
        return row;
    }

    // The page's title gets a line about the page under it and a rule below, as the reference pages head theirs.
    private void PageHeader(DockPanel head, string line, params System.Windows.Documents.Inline[] more)
    {
        var title = head.Children[^1];
        head.Children.Remove(title);
        var about = TextLine(line, _referenceLayout ? 14 : 13, TextSecondary);
        about.Margin = new Thickness(0, _referenceLayout ? 6 : 4, 0, 0); about.TextWrapping = TextWrapping.Wrap;
        about.Inlines.AddRange(more);
        if (_referenceLayout) { about.MaxWidth = 940; about.HorizontalAlignment = HorizontalAlignment.Left; }
        head.Children.Add(new StackPanel { Children = { title, about } });
        head.Margin = new Thickness(0, 0, 0, _referenceLayout ? 20 : 18);
        _content.Children.Add(new Border { Height = 1, Background = UI.Brush(Divider), Margin = new Thickness(0, 0, 0, _referenceLayout ? 20 : 24) });
    }

    // What stands at the right of the page's header, level with its line.
    private static void HeaderAction(DockPanel head, FrameworkElement action)
    {
        action.VerticalAlignment = VerticalAlignment.Bottom; action.Margin = new Thickness(20, 0, 0, 0);
        DockPanel.SetDock(action, Dock.Right); head.Children.Insert(0, action);
    }

    // A section: its title and what it is for in a header, a line, then the rows with a thin line between them.
    private void GeneralCard(string title, string description, params FrameworkElement[] rows) => Card(title, description, null, null, rows);

    // The same card with an optional action at the right of its header (a reset link) and an info icon after its title; returns
    // the body, which later rows can join (CardRows). A card without a title has no header.
    // A card with nothing under its header (a player that needs no setup) ends with the header.
    private StackPanel Card(string title, string description, FrameworkElement? action, Func<string>? help, params FrameworkElement[] rows)
    {
        var body = CardFrame(title, description, action, help, rows.Length > 0);
        CardRows(body, rows);
        return body;
    }

    // The line under the title of the card built last, for a page that changes it while it is open.
    private TextBlock? _cardAbout;

    private const double HeaderTitleMin = 200;
    // The card's frame, added where sections go (Outer), and its body, empty, for what goes under the header.
    private StackPanel CardFrame(string title, string description, FrameworkElement? action, Func<string>? help, bool body, FrameworkElement? badge = null)
    {
        var rows = new StackPanel { Margin = _referenceLayout ? new Thickness(20, 0, 20, 10) : new Thickness(20, 2, 20, 2) };
        var frame = new StackPanel { Margin = new Thickness(1) };
        bool empty = !body;
        if (title.Length > 0)
        {
            var about = TextLine(description, _referenceLayout ? 13 : 12.5, TextSecondary);
            about.TextWrapping = TextWrapping.Wrap; about.Margin = new Thickness(0, 3, 0, 0);
            var name = TextLine(title, _referenceLayout ? 18 : 15, TextPrimary, _referenceLayout ? FontWeights.Bold : FontWeights.SemiBold);
            FrameworkElement heading = help is null ? name : new HelpHeading(name, HelpIcon(title, help, 14)) { HorizontalAlignment = HorizontalAlignment.Left };
            if (badge is not null)
            {
                badge.Margin = new Thickness(10, 0, 0, 0); badge.VerticalAlignment = VerticalAlignment.Center;
                heading = new StackPanel { Orientation = Orientation.Horizontal, Children = { heading, badge } };
            }
            var text = new StackPanel { Children = { heading } };
            if (description.Length > 0) text.Children.Add(about);
            _cardAbout = about;
            var header = new DockPanel { Margin = _referenceLayout ? new Thickness(20) : new Thickness(20, 16, 20, 14) };
            if (action is not null) { DockPanel.SetDock(action, Dock.Right); action.VerticalAlignment = VerticalAlignment.Center; action.Margin = new Thickness(16, 0, 0, 0); header.Children.Add(action); }
            if (_referenceLayout && ReferenceSectionIcon(title) is { } icon)
            {
                DockPanel.SetDock(icon, Dock.Left);
                header.Children.Add(icon);
                text.VerticalAlignment = VerticalAlignment.Center;
            }
            header.Children.Add(text);
            // In a card too narrow for both, the buttons go under the title instead of cutting it short.
            if (action is not null)
                header.SizeChanged += (_, e) =>
                {
                    // Without its own margin, which this changes: counting it would move the buttons back and forth.
                    double buttons = action.DesiredSize.Width - action.Margin.Left;
                    bool under = e.NewSize.Width - 76 - buttons < HeaderTitleMin;
                    if (under == (DockPanel.GetDock(action) == Dock.Bottom)) return;
                    DockPanel.SetDock(action, under ? Dock.Bottom : Dock.Right);
                    action.Margin = under ? new Thickness(0, 14, 0, 0) : new Thickness(16, 0, 0, 0);
                    action.HorizontalAlignment = HorizontalAlignment.Right;
                };
            frame.Children.Add(header);
            if (!empty && !_referenceLayout) frame.Children.Add(new Border { Height = 1, Background = UI.Brush(Divider), Margin = new Thickness(0, 0, 0, 16) });
        }
        else if (_referenceLayout) rows.Margin = new Thickness(20, 20, 20, 10);
        if (!empty) frame.Children.Add(rows);
        // CornerRadius on a Border clips descendants, which hid the Agents flyout. The chrome draws the round card; the
        // outer Border stays square so an overlay can hang past the card.
        var chrome = new Border
        {
            Background = UI.Brush(_palette.Card), BorderBrush = UI.Brush(_palette.Border), BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(_referenceLayout ? 16 : 12)
        };
        var shell = new Grid();
        shell.Children.Add(chrome);
        shell.Children.Add(frame);
        Outer.Children.Add(new Border
        {
            Background = Brushes.Transparent, Child = shell,
            Margin = new Thickness(0, 0, 0, 20), Tag = _referenceLayout && ReferenceCardCanShareRow(title) ? ReferenceCardTag : null
        });
        return rows;
    }

    private bool ReferenceCardCanShareRow(string title) => _page switch
    {
        0 => false,
        2 => title != Loc.T("显示的页面", "Pages shown"),
        ClipboardSyncSettingsPage => true,
        ThemePage => title != Loc.T("基础", "Basics") && title != Loc.T("更多主题", "More themes") && title != Loc.T("颜色", "Colors")
            && title != Loc.T("应用默认颜色", "Default app colors"),
        _ when ModuleDetailId(_page) is not null => title != Loc.T("小应用", "Mini apps") && !title.Contains(ModuleVersionMark, StringComparison.Ordinal),
        3 => title == Loc.T("提示", "Notifications") || title == Loc.T("配额预测", "Quota forecast")
            || title == Loc.T("数据来源", "Data sources") || title == Loc.T("同步", "Sync"),
        5 => title == Loc.T("通用", "General") || title == Loc.T("音乐卡片", "Music card"),
        HotkeysPage => title == Loc.T("展开与显示", "Expand and show") || title == Loc.T("位置与大小", "Position and size"),
        WidgetsSettingsPage => title == WidgetLayout.Name(WidgetKind.Monitor) || title == WidgetLayout.Name(WidgetKind.ScreenTime)
            || title == Loc.T("换算", "Converter") || title == Loc.T("终端", "Terminal"),
        1 => title == Loc.T("快捷操作", "Shortcuts") || title == Loc.T("通知", "Notices"),
        WeatherSettingsPage => title == Loc.T("位置", "Location") || title == Loc.T("显示", "Display")
            || title == Loc.T("收起时", "When collapsed") || title == Loc.T("提醒", "Alerts"),
        AgendaSettingsPage => title == Loc.T("月历", "Month") || title == Loc.T("日程", "Events")
            || title == Loc.T("待办", "To-dos") || title == Loc.T("通知", "Notices") || title == Loc.T("数据", "Data"),
        ClipboardSettingsPage => title != Loc.T("历史", "History"),
        DevicesSettingsPage => true,
        MailSettingsPage => title == Loc.T("已连接的邮箱", "Connected mailboxes") || title == Loc.T("验证码", "Verification codes"),
        InputMethodsPage => title == Loc.T("工作模式", "Mode") || title == Loc.T("快捷切换", "Quick switching"),
        NoticesSettingsPage => title == LevelTitle(NoticeLevel.Lively) || title == LevelTitle(NoticeLevel.Persistent)
            || title == Loc.T("提示音", "Sounds") || title == Loc.T("免打扰", "Quiet times"),
        _ => true
    };

    // The narrowest card body that holds two settings side by side (360 each and the gap between them).
    private const double TwoColumnsMin = 730, TileGap = 10;

    // Rows join a card's body: on the reference pages as tiles, two beside each other where they fit; elsewhere with a thin line
    // before each. A hidden row hides its tile or line too.
    private void CardRows(StackPanel body, IEnumerable<FrameworkElement> rows)
    {
        foreach (var row in rows.Select(Reflow))
        {
            if (_referenceLayout)
            {
                if (row.Tag as string == NoDivider) { body.Children.Add(row); continue; }
                TileRow(body).Children.Add(Tile(row));
                continue;
            }
            if (body.Children.Count > 0 && row.Tag as string != NoDivider)
            {
                var line = Divide();
                line.SetBinding(VisibilityProperty, new System.Windows.Data.Binding(nameof(Visibility)) { Source = row });
                body.Children.Add(line);
            }
            body.Children.Add(row);
        }
    }

    // A setting (a name and its control) shares its line; anything else (a list, a table, a preview) takes the card's whole width.
    private Grid Tile(FrameworkElement row)
    {
        bool setting = row is Grid { ColumnDefinitions.Count: 2 } || row.Tag as string == HalfTile;
        bool centered = row.Tag as string == CenteredHalfTile;
        if (row is Grid) row.Margin = new Thickness(0);
        // The round tile is chrome only, so a row overlay can paint over the rows below (see CardFrame).
        var tile = new Grid { Margin = new Thickness(0, 0, TileGap, TileGap), Tag = centered ? CenteredTile : setting ? SettingTile : null };
        tile.Children.Add(new Border { Background = UI.Brush(_palette.Tile), BorderBrush = UI.Brush(_palette.RowDivider), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(10) });
        tile.Children.Add(new Border { Child = row, Padding = new Thickness(14), Margin = new Thickness(1) });
        tile.SetBinding(VisibilityProperty, new System.Windows.Data.Binding(nameof(Visibility)) { Source = row });
        return tile;
    }
    private static readonly object SettingTile = new(), CenteredTile = new();

    // The card's tiles: the open panel at its end, or a new one after content that is not a tile.
    private TilePanel TileRow(StackPanel body)
    {
        if (body.Children.Count > 0 && body.Children[^1] is TilePanel open) return open;
        var tiles = new TilePanel { Margin = new Thickness(0, 0, -TileGap, 0), KeepsHalf = _page is DockItemsPage or DockOtherItemsPage };
        body.Children.Add(tiles);
        return tiles;
    }

    // Gives every shown tile its width before the lines are filled: half for settings with a neighbour, the whole width otherwise.
    private sealed class TilePanel : WrapPanel
    {
        // Dock items keep their half width with nothing beside them.
        public bool KeepsHalf { get; init; }

        protected override Size MeasureOverride(Size constraint)
        {
            double width = constraint.Width;
            var shown = Children.OfType<FrameworkElement>().Where(tile => tile.Visibility != Visibility.Collapsed).ToList();
            bool Shares(int index) => index >= 0 && index < shown.Count && ReferenceEquals(shown[index].Tag, SettingTile);
            for (int i = 0; i < shown.Count && !double.IsInfinity(width); i++)
            {
                // The odd one out at the end of a run takes the whole line, so no half of it stands empty.
                int before = 0;
                while (Shares(i - before - 1)) before++;
                bool alone = !KeepsHalf && !Shares(i + 1) && before % 2 == 0;
                bool two = width - TileGap >= TwoColumnsMin && Shares(i) && !alone && (KeepsHalf || Shares(i - 1) || Shares(i + 1));
                // A centred tile is as wide as one of a pair, on a line of its own in the middle.
                bool centered = ReferenceEquals(shown[i].Tag, CenteredTile) && width - TileGap >= TwoColumnsMin;
                shown[i].Width = Math.Max(0, Math.Floor(two || centered ? width / 2 : width) - TileGap);
                if (ReferenceEquals(shown[i].Tag, CenteredTile))
                {
                    var margin = new Thickness(centered ? Math.Floor((width - TileGap - shown[i].Width) / 2) : 0, 0, TileGap, TileGap);
                    if (shown[i].Margin != margin) shown[i].Margin = margin;
                }
            }
            return base.MeasureOverride(constraint);
        }
    }

    private Border Divide() => new() { Height = 1, Background = UI.Brush(_palette.RowDivider) };

    // Reshapes a row built by the shared helpers into General's two columns. A Row grid keeps its children and gets the columns,
    // the description and the spacing; a switch without help (a Border around a CheckBox that carries its own label) becomes a
    // row with the same CheckBox, so its handlers and any reference to it stay; a panel of rows is reshaped row by row. Anything
    // else (the font preview, the app rules list) is left as it is.
    private FrameworkElement Reflow(FrameworkElement row)
    {
        switch (row)
        {
            case Grid { ColumnDefinitions.Count: 2 } grid when grid.Children.OfType<FrameworkElement>().Any(child => Grid.GetColumn(child) == 0):
                Columns(grid);
                foreach (var child in grid.Children.OfType<FrameworkElement>())
                {
                    if (Grid.GetColumn(child) == 1)
                    {
                        // A control marked to fill its column (a hotkey box with its message after it) keeps the column's width.
                        if (child.Tag as string != StretchControl)
                            child.HorizontalAlignment = _referenceLayout || child is CheckBox || child.Tag as string == "right-control" ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                        // A wide control (the double-click choices) narrows its row's label column instead of being cut off at the
                        // narrowest window.
                        child.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                        grid.ColumnDefinitions[1].MinWidth = child.DesiredSize.Width;
                        continue;
                    }
                    child.Margin = new Thickness(0, 0, 20, 0);
                    Wrap(child);
                    if (_referenceLayout && child is StackPanel lines) foreach (var about in lines.Children.OfType<TextBlock>().Skip(lines.Children[0] is TextBlock ? 1 : 0)) { about.FontSize = 12.5; about.TextWrapping = TextWrapping.Wrap; }
                    if (child is StackPanel labels && AutomationProperties.GetHelpText(grid) is { Length: > 0 } text) labels.Children.Add(Description(text));
                }
                FitReferenceRow(grid);
                return grid;
            // A size slider (SizeRow): its slider and number chip move into the control column together, and its note stays under them.
            case Grid { ColumnDefinitions.Count: 3, RowDefinitions.Count: 2 } size when size.Children.OfType<Slider>().FirstOrDefault() is { } slider:
                var chip = size.Children.OfType<FrameworkElement>().First(child => Grid.GetColumn(child) == 2);
                var label = size.Children.OfType<FrameworkElement>().First(child => Grid.GetColumn(child) == 0);
                size.Children.Remove(slider); size.Children.Remove(chip);
                var controls = new Grid { ColumnDefinitions = { new ColumnDefinition(), new ColumnDefinition { Width = GridLength.Auto } } };
                Grid.SetColumn(slider, 0); Grid.SetColumn(chip, 1);
                controls.Children.Add(slider); controls.Children.Add(chip);
                Grid.SetColumn(controls, 1); size.Children.Add(controls);
                Wrap(label);
                if (AutomationProperties.GetHelpText(size) is { Length: > 0 } note)
                {
                    size.Children.Remove(label);
                    var named = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { label, Description(note) } };
                    size.Children.Add(named); label = named;
                }
                label.Margin = new Thickness(0, 0, 20, 0);
                if (_referenceLayout) { controls.Width = SliderColumn; controls.HorizontalAlignment = HorizontalAlignment.Right; }
                size.RowDefinitions[0].Height = GridLength.Auto; size.RowDefinitions[0].MinHeight = 24;
                Columns(size);
                return size;
            case Border { Child: CheckBox toggle } frame when toggle.Content is TextBlock:
                frame.Child = null;
                toggle.Content = null; toggle.Padding = new Thickness(0);
                var reshaped = new Grid();
                var labelStack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 20, 0), Children = { SettingLabel(AutomationProperties.GetName(toggle)) } };
                Wrap(labelStack);
                if (AutomationProperties.GetHelpText(frame) is { Length: > 0 } help) labelStack.Children.Add(Description(help));
                toggle.HorizontalAlignment = HorizontalAlignment.Right; toggle.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(toggle, 1);
                reshaped.Children.Add(labelStack); reshaped.Children.Add(toggle);
                Columns(reshaped);
                FitReferenceRow(reshaped);
                reshaped.Visibility = frame.Visibility;
                return reshaped;
            case StackPanel panel:
                for (int i = 0; i < panel.Children.Count; i++)
                    if (panel.Children[i] is FrameworkElement child && child is not Border { Child: null })
                    {
                        var replaced = Reflow(child);
                        if (!ReferenceEquals(replaced, child)) { panel.Children.RemoveAt(i); panel.Children.Insert(i, replaced); }
                    }
                return panel;
            default:
                return row;
        }
    }

    // General's row geometry: the label in two parts of the width (at most LabelColumnMax), the control in three.
    private void Columns(Grid row)
    {
        row.ColumnDefinitions.Clear();
        if (_referenceLayout)
        {
            // In a tile the name takes what the control at the right edge leaves.
            row.ColumnDefinitions.Add(new ColumnDefinition { MinWidth = LabelColumnMin });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.MinHeight = 24; row.Height = double.NaN; row.Margin = new Thickness(0);
            return;
        }
        bool hasSwitch = row.Children.OfType<CheckBox>().Any(child => Grid.GetColumn(child) == 1);
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star), MaxWidth = hasSwitch ? double.PositiveInfinity : LabelColumnMax });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = hasSwitch ? GridLength.Auto : new GridLength(3, GridUnitType.Star) });
        row.MinHeight = 48; row.Height = double.NaN; row.Margin = new Thickness(0, 12, 0, 12);
    }

    // HTML tiles keep the label at least 180px and wrap the control under it when the row is narrower.
    private void FitReferenceRow(Grid grid)
    {
        if (!_referenceLayout) return;
        var label = grid.Children.OfType<FrameworkElement>().FirstOrDefault(child => Grid.GetColumn(child) == 0);
        var control = grid.Children.OfType<FrameworkElement>().FirstOrDefault(child => Grid.GetColumn(child) == 1);
        if (label is null || control is null or CheckBox) return;
        control.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double need = LabelColumnMin + 16 + control.DesiredSize.Width;
        bool stacked = false, ready = false;
        void Fit()
        {
            if (grid.ActualWidth <= 0) return;
            bool stack = grid.ActualWidth < need;
            if (ready && stack == stacked) return;
            ready = true;
            stacked = stack;
            if (stack)
            {
                grid.ColumnDefinitions.Clear();
                grid.RowDefinitions.Clear();
                grid.ColumnDefinitions.Add(new ColumnDefinition());
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetColumn(label, 0); Grid.SetRow(label, 0);
                Grid.SetColumn(control, 0); Grid.SetRow(control, 1);
                label.Margin = new Thickness(0, 0, 0, 8);
                control.Margin = new Thickness(0);
            }
            else
            {
                grid.RowDefinitions.Clear();
                Columns(grid);
                Grid.SetRow(label, 0); Grid.SetColumn(label, 0);
                Grid.SetRow(control, 0); Grid.SetColumn(control, 1);
                label.Margin = new Thickness(0, 0, 20, 0);
                control.Margin = new Thickness(0);
                grid.Margin = new Thickness(0);
            }
        }
        grid.Loaded += (_, _) => Fit();
        grid.SizeChanged += (_, _) => Fit();
    }

    // A long setting name breaks onto a second line in the label column instead of ending in an ellipsis.
    private static void Wrap(DependencyObject labels)
    {
        if (labels is TextBlock name) { name.TextWrapping = TextWrapping.Wrap; name.TextTrimming = TextTrimming.None; return; }
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(labels); i++) Wrap(VisualTreeHelper.GetChild(labels, i));
        if (labels is Panel panel) foreach (UIElement child in panel.Children) if (child is TextBlock text) Wrap(text);
    }

    private TextBlock Description(string text)
    {
        var line = TextLine(text, 12.5, _referenceLayout ? TextSecondary : TextTertiary);
        line.TextWrapping = TextWrapping.Wrap; line.Margin = new Thickness(0, 2, 0, 0);
        return line;
    }

    // A control too wide for the control column, under its name across the whole card.
    private StackPanel Stacked(string title, FrameworkElement control)
    {
        control.Margin = new Thickness(0, 8, 0, 0);
        return new StackPanel { Margin = new Thickness(0, 14, 0, 12), Children = { SettingLabel(title), control } };
    }

    // A slider and its number box together, the same length on every slider row.
    private Grid InlineSlider(string title, double value, double min, double max, double tick, string unit, Action<double> changed, string? help = null, bool keepPreview = false, double[]? steps = null)
        => InlineSlider(title, value, min, max, tick, unit, changed, out _, help, keepPreview, steps);

    // refresh: shows a value set elsewhere, without saving it again.
    private Grid InlineSlider(string title, double value, double min, double max, double tick, string unit, Action<double> changed, out Action<double> refresh, string? help = null, bool keepPreview = false, double[]? steps = null)
    {
        var controls = NumericControls(title, value, min, max, tick, unit, changed, steps);
        refresh = controls.Refresh;
        if (keepPreview) { KeepPreview(controls.Slider); KeepPreview(controls.Number); }
        var panel = new Grid { Width = SliderColumn };
        panel.ColumnDefinitions.Add(new ColumnDefinition());
        panel.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        controls.Slider.Margin = new Thickness(0, 0, 12, 0);
        controls.Number.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(controls.Number, 1);
        panel.Children.Add(controls.Slider); panel.Children.Add(controls.Number);
        return Row(title, panel, help: help is null ? null : () => help);
    }

    // A slider row that does not apply reads as off as a whole (SW-12): its name and number box fade as the slider does.
    private static void EnableRow(Grid row, bool enabled)
    {
        foreach (var part in row.Children.OfType<FrameworkElement>())
        {
            if (Grid.GetColumn(part) == 0) { part.Opacity = enabled ? 1 : .4; continue; }
            part.IsEnabled = enabled;
            if (part is Panel panel)
                foreach (var inner in panel.Children.OfType<FrameworkElement>().Where(inner => inner is not Slider)) inner.Opacity = enabled ? 1 : .4;
        }
    }

    // A sample of the chosen interface font in a quiet inset under the font rows.
    private FrameworkElement FontPreview(TextBlock sample)
    {
        var caption = TextLine(Loc.T("预览", "Preview"), 12, TextTertiary);
        caption.Margin = new Thickness(0, 0, 0, 4);
        sample.MaxWidth = double.PositiveInfinity;
        sample.TextTrimming = TextTrimming.None;
        sample.TextWrapping = TextWrapping.Wrap;
        return new Border
        {
            Tag = NoDivider, Background = UI.Brush(_palette.Tile), CornerRadius = new CornerRadius(10), Padding = new Thickness(14, 10, 14, 10),
            Margin = new Thickness(0, 0, 0, 10), Child = new StackPanel { Children = { caption, sample } }
        };
    }

    // System, Light and Dark as three small pictures of a window, the chosen one ringed and ticked (SettingsChoice).
    private FrameworkElement ThemeCards()
    {
        var cards = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Tag = NoDivider, Margin = new Thickness(0, 0, 0, 10) };
        foreach (var theme in Enum.GetValues<SettingsTheme>())
        {
            string name = theme switch { SettingsTheme.System => Loc.T("跟随系统", "System"), SettingsTheme.Light => Loc.T("浅色", "Light"), _ => Loc.T("深色", "Dark") };
            var card = new RadioButton
            {
                Style = (Style)FindResource("SettingsChoice"), Content = PictureStage(ThemePreview(theme)), Tag = name, GroupName = "Theme", IsChecked = S.Theme == theme,
                Width = _page == 0 ? double.NaN : ThemeCardWidth,
                Margin = new Thickness(0, 0, cards.Children.Count < 2 ? 12 : 0, 0)
            };
            AutomationProperties.SetName(card, name);
            card.Checked += (_, _) => { Change(s => s.Theme = theme); RebuildTheme(); };
            cards.Children.Add(card);
        }
        return cards;
    }

    // The dark (in the light theme, pale) stage a picture choice shows its picture on.
    private Border PictureStage(FrameworkElement picture, double height = 88) => new()
    {
        Height = height, CornerRadius = new CornerRadius(9), Background = UI.Brush(_palette.Dark ? "#0D0D10" : "#ECEEF4"),
        BorderBrush = UI.Brush(_palette.RowDivider), BorderThickness = new Thickness(1), Child = picture
    };

    // A window in the theme's own colors: a sidebar, two lines of text, a card and an accent bar. System shows Light on the left
    // half and Dark on the right.
    private static FrameworkElement ThemePreview(SettingsTheme theme)
    {
        const double width = 78, height = 50;
        FrameworkElement Window(bool dark)
        {
            var palette = new SettingsPalette(dark);
            var canvas = new Canvas { Width = width, Height = height, Background = UI.Brush(palette.Surface) };
            void Add(UIElement part, double left, double top) { Canvas.SetLeft(part, left); Canvas.SetTop(part, top); canvas.Children.Add(part); }
            Add(new Rectangle { Width = 20, Height = height, Fill = UI.Brush(palette.Sidebar) }, 0, 0);
            Add(new Rectangle { Width = 12, Height = 3, RadiusX = 1.5, RadiusY = 1.5, Fill = UI.Brush(palette.Tertiary) }, 4, 7);
            Add(new Rectangle { Width = 10, Height = 3, RadiusX = 1.5, RadiusY = 1.5, Fill = UI.Brush(palette.Divider) }, 4, 14);
            Add(new Rectangle { Width = 26, Height = 4, RadiusX = 2, RadiusY = 2, Fill = UI.Brush(palette.Primary) }, 27, 7);
            Add(new Rectangle { Width = 40, Height = 3, RadiusX = 1.5, RadiusY = 1.5, Fill = UI.Brush(palette.Tertiary) }, 27, 15);
            Add(new Rectangle { Width = 44, Height = 18, RadiusX = 3, RadiusY = 3, Fill = UI.Brush(palette.Inset) }, 27, 24);
            Add(new Rectangle { Width = 14, Height = 4, RadiusX = 2, RadiusY = 2, Fill = UI.Brush(palette.Accent) }, 31, 31);
            return canvas;
        }
        var picture = new Grid { Width = width, Height = height, Clip = new RectangleGeometry(new Rect(0, 0, width, height), 7, 7) };
        if (theme != SettingsTheme.Dark) picture.Children.Add(Window(false));
        if (theme != SettingsTheme.Light)
        {
            var dark = Window(true);
            if (theme == SettingsTheme.System) dark.Clip = new RectangleGeometry(new Rect(width / 2, 0, width / 2, height));
            picture.Children.Add(dark);
        }
        picture.HorizontalAlignment = HorizontalAlignment.Center;
        return picture;
    }
}
