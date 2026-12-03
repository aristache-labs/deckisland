using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DeckIsland.Core;
using DeckIsland.Core.Notices;
using Path = System.Windows.Shapes.Path;

namespace DeckIsland;

// The notices page tool row, in its right pane under the title: sync, pause, the source filter and the magnifier at the far right,
// which opens the search box leftward over the filter (NoticeToolbarFit). The chosen family lasts as "未读" does, in memory; the
// search closes as the panel closes or the page is left. Choosing a family or typing builds the list again, never the focus
// column, and the box keeps the keyboard while the list follows it.
public partial class MainWindow
{
    private NoticeFamily _noticeFamily = NoticeFamily.All;
    // The family the filter was last drawn for: drawn for another, its fill glides from it.
    private NoticeFamily? _familyDrawn;
    private bool _noticeSearching, _noticeListQueued;
    // The box is shrinking back into the magnifier's place after the search closed (ShrinkNoticeSearch); each opening and closing
    // takes the next number, so that a shrink that was overtaken does not finish.
    private bool _noticeSearchClosing;
    private int _noticeSearchMotion;
    private string _noticeQuery = "";
    // The query's terms as the list was last built (Listed); the rows mark them.
    private IReadOnlyList<string> _searchTerms = [];
    private TextBox? _noticeSearchBox;
    private Grid? _noticeSearchHost;
    private TextBlock? _noticeSearchHint;
    private Border? _noticeSearchClear;
    private Border? _noticeFilter;
    private string _noticeFilterKey = "";

    // The query while the search is open; empty otherwise.
    private string NoticeQuery => _noticeSearching ? _noticeQuery : "";

    // What the list shows: the day (or all), unread or not, the family, and the query.
    private NoticeListFilter NoticeFilter => new(_noticeUnread, _noticeFamily, NoticeQuery, Settings.CodesHidden);

    // The families the filter offers now (none: no filter).
    private IReadOnlyList<NoticeFamily> ShownFamilies(NoticeCenter center)
        => NoticeFamilies.Shown(center.Hub.Notices, AgentHookPresence.Present || _app.Agents?.All.Count > 0, Settings.MailAccounts.Count > 0);

    // A family the filter no longer offers gives way to "全部".
    private void SettleFamily(NoticeCenter center) => _noticeFamily = NoticeFamilies.Settle(_noticeFamily, ShownFamilies(center));

    // ----- The rows -----

    // The first row (filter, "全部已读", "未读") and the second (title, count, sync, pause, magnifier) of the page's right pane,
    // built with each list column (NoticeFilterRow, NoticeTools). The filter, the magnifier and the search box are made once and
    // moved into each new row, so that the box keeps its text and the keyboard.
    private Grid? _noticeRow, _noticeHeadHost;
    private StackPanel? _noticeTools;
    private FrameworkElement? _noticeTitle, _noticeCount;
    // Reserve the same width for the read controls across all source tabs (NoticeToolbarFit.Fit).
    private double _noticeTrailing;
    private StackPanel? _noticeReadPills;
    private Button? _noticeSearchButton;

    // The inner width of the page's right pane, as the page shares its width between its two columns (RenderNotices); used before
    // the row has been laid out, after which its own width is.
    private double NoticeRowWidth()
    {
        double total = ContentCanvas.Width - PageMargin.Left - PageMargin.Right;
        double list = Math.Max(ListMinimum, Math.Min(total - FocusMinimum, total * 308 / 760));
        return list - 1 - 14;
    }

    // Puts a long-lived part into the current row, out of the one before.
    private static void Adopt(Panel to, FrameworkElement part, int index = -1)
    {
        if (ReferenceEquals(part.Parent, to)) return;
        (part.Parent as Panel)?.Children.Remove(part);
        if (index < 0) to.Children.Add(part); else to.Children.Insert(index, part);
    }

    // The rows' parts for the page as it is now: the filter drawn again only when what it shows changed, the box only moved and
    // sized. A box that had the keyboard when it was moved takes it back, with its caret and selection.
    private void RenderNoticeToolbar(bool opening = false)
    {
        var center = _app.Notices;
        if (_noticeRow is not { } row || _noticeHeadHost is not { } headHost || _noticeTools is not { } tools || center is null || CurrentPage != DeckPage.Notifications)
        {
            if ((_noticeSearching || _noticeSearchClosing) && CurrentPage == DeckPage.Notifications) ResetNoticeSearch();
            return;
        }
        var families = ShownFamilies(center);
        _noticeFamily = NoticeFamilies.Settle(_noticeFamily, families);
        double width = row.ActualWidth > 0 ? row.ActualWidth : NoticeRowWidth();
        var plan = NoticeToolbarFit.Fit(width, _noticeTrailing, families.Select(family => AgendaDraw.Width(NoticeFamilies.Label(family), FamilyFont)).ToList());
        if (_noticeReadPills is { } pills)
        {
            bool wrap = plan.WrapTrailing && pills.Visibility == Visibility.Visible;
            Grid.SetRow(pills, wrap ? 1 : 0);
            Grid.SetColumn(pills, wrap ? 0 : 2);
            Grid.SetColumnSpan(pills, wrap ? 3 : 1);
            row.RowDefinitions[1].Height = wrap ? new GridLength(UnreadHeight + 4) : new GridLength(0);
        }
        var button = NoticeSearchGlyph();
        var host = NoticeSearchHost();
        var box = _noticeSearchBox!;
        bool typing = box.IsKeyboardFocusWithin;
        int caret = box.CaretIndex, selected = box.SelectionStart, length = box.SelectionLength;
        // A shrink whose box is gone (the page's parts were released) is over.
        if (_noticeSearchClosing && host.Visibility != Visibility.Visible) _noticeSearchClosing = false;
        string key = string.Join('|', plan.Form, string.Join(',', families), _noticeFamily, _header.ButtonHeight, PanelTheme.Generation, Loc.Language);
        if (plan.Form == NoticeFilterForm.None)
        {
            if (_noticeFilter is not null) _noticeFilter.Visibility = Visibility.Collapsed;
        }
        else
        {
            if (_noticeFilter is null || key != _noticeFilterKey)
            {
                if (_noticeFilter is not null) (_noticeFilter.Parent as Panel)?.Children.Remove(_noticeFilter);
                _noticeFilter = FamilyFilter(families, plan.Form);
                _noticeFilter.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(_noticeFilter, 0);
                row.Children.Insert(0, _noticeFilter);
            }
            else Adopt(row, _noticeFilter, 0);
            _noticeFilter.Visibility = Visibility.Visible;
        }
        _noticeFilterKey = key;
        Adopt(tools, button);
        Adopt(headHost, host);
        string searchName = Loc.T("搜索通知", "Search notices");
        button.ToolTip = searchName;
        AutomationProperties.SetName(button, searchName);
        button.Height = NoticeLines.HeadLine;

        if (_noticeSearching)
        {
            button.Visibility = Visibility.Collapsed;
            bool wasShown = host.Visibility == Visibility.Visible;
            host.Visibility = Visibility.Visible;
            host.Height = Math.Max(NoticeLines.HeadLine, _header.SwitchHeight);
            _noticeSearchClear!.Visibility = Visibility.Visible;
            string hint = SearchHint();
            _noticeSearchHint!.Text = hint;
            AutomationProperties.SetName(_noticeSearchBox!, hint);
            // The box grows leftward from the magnifier's place, or from where a shrink had brought it; it stops short of the
            // title and its count. Drawn again for another reason (a notice arrived, the minute), a box on its way keeps going.
            double most = NoticeToolbarFit.Box(width, HeadTextWidth());
            if (opening && !wasShown) { host.BeginAnimation(WidthProperty, null); host.Width = NoticeToolbarFit.SearchButton; }
            if (opening || (double)host.GetAnimationBaseValue(WidthProperty) != most)
                Soft.Glide(host, WidthProperty, most, opening && Animates && !_preview, SearchGrow);
        }
        else if (_noticeSearchClosing) button.Visibility = Visibility.Collapsed;
        else { host.Visibility = Visibility.Collapsed; button.Visibility = Visibility.Visible; }
        ClipNoticeCount();
        if (typing && _noticeSearching && !box.IsKeyboardFocusWithin)
        {
            box.Focus(); Keyboard.Focus(box);
            box.Select(selected, length);
            if (length == 0) box.CaretIndex = caret;
        }
    }

    // The width of the title word: the box stops short of it (NoticeToolbarFit.Box), and covers the count and the buttons.
    private double HeadTextWidth()
    {
        if (_noticeTitle is not { } title) return 0;
        title.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return title.DesiredSize.Width;
    }

    // The count shows only left of the box: its part under the box is cut off as the box grows and uncovered as it shrinks (the
    // box's and the count's SizeChanged). A count under the title (a narrow column) is not under the box.
    private void ClipNoticeCount()
    {
        ClipNoticeTools();
        if (_noticeCount is not { } count) return;
        if (!_noticeSearching && !_noticeSearchClosing || _noticeSearchHost is not { Visibility: Visibility.Visible } host || _noticeHeadHost is not { } headHost
            || !headHost.IsAncestorOf(count)) { count.Clip = null; return; }
        var at = count.TranslatePoint(new Point(0, 0), headHost);
        if (at.Y > NoticeLines.HeadLine / 2) { count.Clip = null; return; }
        double shown = Math.Clamp(headHost.ActualWidth - host.ActualWidth - at.X - 4, 0, count.ActualWidth);
        count.Clip = new RectangleGeometry(new Rect(0, 0, shown, Math.Max(1, count.ActualHeight)));
    }

    // The box is see-through, so the sync and pause buttons under it are cut off by as much as the box reaches over them, as the
    // count is (ClipNoticeCount), and uncovered as it shrinks.
    private void ClipNoticeTools()
    {
        if (_noticeTools is not { } tools) return;
        if (!_noticeSearching && !_noticeSearchClosing || _noticeSearchHost is not { Visibility: Visibility.Visible } host || _noticeHeadHost is not { } headHost
            || !headHost.IsAncestorOf(tools)) { tools.Clip = null; return; }
        var at = tools.TranslatePoint(new Point(0, 0), headHost);
        double shown = Math.Clamp(headHost.ActualWidth - host.ActualWidth - at.X - 4, 0, tools.ActualWidth);
        tools.Clip = new RectangleGeometry(new Rect(0, 0, shown, Math.Max(1, tools.ActualHeight)));
    }

    // The magnifier, drawn as the header's glyph buttons are; made once.
    private Button NoticeSearchGlyph()
    {
        if (_noticeSearchButton is not null) return _noticeSearchButton;
        var path = new Path { Data = Geometry.Parse("M 10.5,3.5 A 7,7 0 1 1 10.5,17.5 A 7,7 0 1 1 10.5,3.5 Z M 15.6,15.6 L 21,21"), StrokeThickness = 2,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        path.SetBinding(System.Windows.Shapes.Shape.StrokeProperty, new System.Windows.Data.Binding("Foreground") { RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.FindAncestor, typeof(Button), 1) });
        var button = new Button { Style = (Style)FindResource("PanelGlyphButton"), Width = NoticeToolbarFit.SearchButton, VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right, Content = new Viewbox { Width = 15, Height = 15, Child = new Canvas { Width = 24, Height = 24, Children = { path } } } };
        button.Click += NoticeSearch_Click;
        return _noticeSearchButton = button;
    }

    // How long the box takes to grow out of the magnifier and to shrink back into it, in milliseconds; the way back is quicker.
    private const int SearchGrow = 200, SearchShrink = Soft.Quick;

    private const double FamilyFont = 11.5;

    // The icons of the filter's icon form, each a 24 unit drawing with a 2 unit round stroke: Tabler's "apps" (MIT) for the
    // applications, Lucide's "bot" and "mail" (ISC) for the coding agents and the mail; their rectangles written as paths.
    private static string FamilyIcon(NoticeFamily family) => family switch
    {
        NoticeFamily.Agents => "M12 8V4H8 M6 8h12a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2v-8a2 2 0 0 1 2-2z M2 14h2 M20 14h2 M15 13v2 M9 13v2",
        NoticeFamily.Mail => "M4 4h16a2 2 0 0 1 2 2v12a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2z M22 7l-8.97 5.7a1.94 1.94 0 0 1-2.06 0L2 7",
        _ => "M4 4m0 1a1 1 0 0 1 1 -1h4a1 1 0 0 1 1 1v4a1 1 0 0 1 -1 1h-4a1 1 0 0 1 -1 -1z M4 14m0 1a1 1 0 0 1 1 -1h4a1 1 0 0 1 1 1v4a1 1 0 0 1 -1 1h-4a1 1 0 0 1 -1 -1z M14 14m0 1a1 1 0 0 1 1 -1h4a1 1 0 0 1 1 1v4a1 1 0 0 1 -1 1h-4a1 1 0 0 1 -1 -1z M14 7l6 0 M17 4l0 6"
    };

    // The source filter: the panel's segmented switch (AgendaDraw.Segments) on a track as tall as the page switch, each choice as
    // wide as its words; in the icon form "全部" stays a word and the others are icons with their names as tool tips.
    private Border FamilyFilter(IReadOnlyList<NoticeFamily> families, NoticeFilterForm form)
    {
        double height = _header.ButtonHeight;
        var segments = new List<Button>();
        foreach (var family in families)
        {
            bool on = family == _noticeFamily;
            string name = NoticeFamilies.Label(family);
            Button button;
            if (form == NoticeFilterForm.Text || family == NoticeFamily.All)
            {
                var words = AgendaDraw.Label(name, FamilyFont, on ? Look.Primary : Look.Secondary);
                double pad = (form == NoticeFilterForm.Text ? NoticeToolbarFit.WordPadding : NoticeToolbarFit.AllPadding) / 2;
                button = AgendaDraw.Segment(Look, words, name, on, () => ChooseFamily(family), bright => words.Text.Foreground = UI.Brush(bright ? Look.Primary : Look.Secondary),
                    height, new Thickness(pad, 0, pad, 0));
                AgendaDraw.Fit(button, words, height, name);
            }
            else
            {
                // Drawn about the middle of its 24 unit box, not by its own bounds, and not moved to a whole pixel.
                var icon = AgendaDraw.Icon(FamilyIcon(family), 15, on ? Look.Primary : Look.Secondary, stroke: 2);
                icon.HorizontalAlignment = HorizontalAlignment.Center; icon.VerticalAlignment = VerticalAlignment.Center; icon.UseLayoutRounding = false;
                var box = new Grid { Width = NoticeToolbarFit.IconWidth, Children = { icon } };
                button = AgendaDraw.Segment(Look, box, name, on, () => ChooseFamily(family), bright => ((Path)((Canvas)icon.Child).Children[0]).Stroke = UI.Brush(bright ? Look.Primary : Look.Secondary),
                    height, new Thickness(0));
                button.ToolTip = name;
            }
            if (on) AutomationProperties.SetItemStatus(button, Loc.T("已选中", "Selected"));
            segments.Add(button);
        }
        int chosen = families.ToList().IndexOf(_noticeFamily);
        int? from = _familyDrawn is { } drawn && drawn != _noticeFamily && families.Contains(drawn) ? families.ToList().IndexOf(drawn) : null;
        _familyDrawn = _noticeFamily;
        var group = AgendaDraw.Segments(Look, segments, chosen, from, Animates && !_preview, fit: true, gap: form == NoticeFilterForm.Icons ? NoticeToolbarFit.IconGap : 0);
        group.HorizontalAlignment = HorizontalAlignment.Left;
        AutomationProperties.SetName(group, Loc.T("通知来源", "Notice source"));
        return group;
    }

    private void ChooseFamily(NoticeFamily family)
    {
        if (_noticeFamily == family) return;
        ChangeNoticeList(() => _noticeFamily = family);
        RenderNoticeToolbar();
    }

    // The words of a label inside a Chinese sentence: a Latin name ("Agent") stands apart by a space on each side.
    private static string Inline(string label) => label.All(char.IsAscii) ? " " + label + " " : label;

    private string SearchHint() => _noticeFamily == NoticeFamily.All ? Loc.T("搜索通知", "Search notices")
        : Loc.T("在" + Inline(NoticeFamilies.Label(_noticeFamily)) + "中搜索", "Search in " + NoticeFamilies.Label(_noticeFamily));

    // ----- The search box -----

    // The box, its magnifier, its hint and its "×", made once (as the clipboard page's: ShelfTextBox at 12.5, an accent outline
    // while it has the keyboard).
    private Grid NoticeSearchHost()
    {
        if (_noticeSearchHost is not null) return _noticeSearchHost;
        var box = new TextBox { Style = (Style)FindResource("ShelfTextBox"), FontSize = 12.5, Padding = new Thickness(26, 0, 28, 0), VerticalContentAlignment = VerticalAlignment.Center };
        TakeKeyboardOnClick(box);
        var host = new Grid { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Collapsed };
        host.Children.Add(box);
        // The text starts 28 in (the box's padding 26 and the text box's own 2), where the caret blinks; the hint just after it.
        var hint = Label("", 12.5, Look.Tertiary, HorizontalAlignment.Left, left: 30);
        hint.IsHitTestVisible = false;
        host.Children.Add(hint);
        host.Children.Add(new Path { Data = Geometry.Parse("M 10.5,3.5 A 7,7 0 1 1 10.5,17.5 A 7,7 0 1 1 10.5,3.5 Z M 15.6,15.6 L 21,21"), Stroke = UI.Brush(Look.Tertiary), StrokeThickness = 2,
            Stretch = Stretch.Uniform, Width = 12, Height = 12, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 0, 0), IsHitTestVisible = false });
        // "×": empties the box, or closes the search when the box is already empty. A cross drawn in a 20 DIP square about its middle.
        var cross = new Path { Data = Geometry.Parse("M 6.5,6.5 L 13.5,13.5 M 13.5,6.5 L 6.5,13.5"), Stroke = UI.Brush(Look.Tertiary), StrokeThickness = 1.4,
            StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        var clear = new Border { Width = 20, Height = 20, Background = Brushes.Transparent, Child = cross, Cursor = Cursors.Hand,
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) };
        AutomationProperties.SetName(clear, Loc.T("清空搜索", "Clear search"));
        clear.MouseEnter += (_, _) => cross.Stroke = UI.Brush(Look.Primary);
        clear.MouseLeave += (_, _) => cross.Stroke = UI.Brush(Look.Tertiary);
        clear.MouseLeftButtonDown += (_, e) => e.Handled = true;
        clear.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (box.Text.Length == 0) { CloseNoticeSearch(); return; }
            box.Text = ""; box.Focus();
        };
        host.Children.Add(clear);
        box.TextChanged += (_, _) =>
        {
            hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (!_noticeSearching || _noticeQuery == box.Text) return;
            _noticeQuery = box.Text;
            QueueNoticeList();
        };
        // Enter puts the first result in front.
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || _app.Notices is not { } center) return;
            e.Handled = true;
            if (_noticeListQueued) { _noticeListQueued = false; ChangeNoticeList(() => { }); }
            if (Listed(center).FirstOrDefault() is { } first) PickNotice(first);
        };
        // A press on the box while it shrinks opens it again from where it is.
        host.SizeChanged += (_, _) => ClipNoticeCount();
        host.PreviewMouseLeftButtonDown += (_, _) => { if (_noticeSearchClosing) OpenNoticeSearch(); };
        _noticeSearchBox = box; _noticeSearchHint = hint; _noticeSearchHost = host; _noticeSearchClear = clear;
        WatchNoticeSearchPress();
        return host;
    }

    // A press anywhere else on the panel, or the user going to another window: an empty box closes, so that the filter it covers
    // shows again. A box with words stays, with what it found (a press on a result must not lose the results), and only lets go
    // of the keyboard, as the clipboard page's does. Watched once; the box may be made again (MainWindow.Release.cs).
    private void WatchNoticeSearchPress()
    {
        if (_noticeSearchPressWatched) return;
        _noticeSearchPressWatched = true;
        PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (!_noticeSearching || _noticeSearchHost is not { } host || _noticeSearchBox is not { } box) return;
            if (e.OriginalSource is Visual pressed && (host == pressed || host.IsAncestorOf(pressed))) return;
            if (string.IsNullOrWhiteSpace(box.Text)) { CloseNoticeSearch(); return; }
            if (PanelKeys.Holding || !box.IsKeyboardFocusWithin) return;
            EndTyping(); Keyboard.ClearFocus();
        };
        Deactivated += (_, _) => { if (_noticeSearching && string.IsNullOrWhiteSpace(_noticeSearchBox?.Text)) CloseNoticeSearch(); };
    }
    private bool _noticeSearchPressWatched;

    private void NoticeSearch_Click(object sender, RoutedEventArgs e) => OpenNoticeSearch();

    // The magnifier, or a press on the box while it shrinks: the box opens, from the magnifier's place or from where it is.
    private void OpenNoticeSearch()
    {
        if (_noticeSearching) return;
        _noticeSearchMotion++;
        _noticeSearching = true; _noticeSearchClosing = false; _noticeQuery = "";
        RenderNoticeToolbar(opening: true);
        if (_noticeSearchBox is { } box) { box.Text = ""; BeginTyping(box); }
    }

    // "×" on an empty box, Escape, or a press elsewhere on an empty box: the filter shows again, and the list as it was.
    private void CloseNoticeSearch()
    {
        if (!_noticeSearching) return;
        bool searched = NoticeQuery.Trim().Length > 0;
        _noticeSearching = false; _noticeQuery = ""; _noticeListQueued = false;
        if (_noticeSearchBox is { } box) box.Text = "";
        EndTyping();
        ShrinkNoticeSearch();
        RenderNoticeToolbar();
        if (searched) ChangeNoticeList(() => { });
    }

    // The box shrinks back into the magnifier's place, as it grew out of it, uncovering the filter on the way, and gives way to
    // the magnifier once it is there. It starts from the width it has now, so a box closed while still growing turns round
    // without a jump; opened again on the way (OpenNoticeSearch), it grows from where it is.
    private void ShrinkNoticeSearch()
    {
        int motion = ++_noticeSearchMotion;
        _noticeSearchClosing = false;
        if (_noticeSearchHost is not { Visibility: Visibility.Visible } host || !Animates || _preview || !_expanded) return;
        double from = host.ActualWidth, to = NoticeToolbarFit.SearchButton;
        if (!(from > to + .5)) return;
        _noticeSearchClosing = true;
        // "×" would stand on the magnifier as the box gets narrow.
        if (_noticeSearchClear is { } clear) clear.Visibility = Visibility.Hidden;
        host.BeginAnimation(WidthProperty, null);
        host.Width = to;
        var shrink = Soft.Fade(from, to, SearchShrink, Soft.Follow);
        shrink.FillBehavior = System.Windows.Media.Animation.FillBehavior.Stop;
        shrink.Completed += (_, _) =>
        {
            if (motion != _noticeSearchMotion || !_noticeSearchClosing) return;
            _noticeSearchClosing = false;
            RenderNoticeToolbar();
        };
        host.BeginAnimation(WidthProperty, shrink);
    }

    // Escape closes the search before it closes the panel.
    private bool NoticeSearchEscape()
    {
        if (!_expanded || CurrentPage != DeckPage.Notifications || !_noticeSearching) return false;
        CloseNoticeSearch();
        return true;
    }

    // The panel closes or the page is left: the search ends, without building anything (the page is built again for the next
    // opening; a query that changed the list changes what that build lists).
    private void ResetNoticeSearch()
    {
        if (!_noticeSearching && !_noticeSearchClosing && _noticeQuery.Length == 0) return;
        bool typing = _noticeSearchBox?.IsKeyboardFocusWithin == true;
        // Nothing is animated: the panel is closing, or another page shows.
        _noticeSearchMotion++; _noticeSearchClosing = false;
        _noticeSearchHost?.BeginAnimation(WidthProperty, null);
        _noticeSearching = false; _noticeQuery = ""; _noticeListQueued = false;
        if (_noticeSearchBox is { } box) box.Text = "";
        if (typing) EndTyping();
        RenderNoticeToolbar();
    }

    // Keys typed in a burst build the list once.
    private void QueueNoticeList()
    {
        if (_noticeListQueued) return;
        _noticeListQueued = true;
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, () =>
        {
            if (!_noticeListQueued) return;
            _noticeListQueued = false;
            if (_expanded && CurrentPage == DeckPage.Notifications) ChangeNoticeList(() => { });
        });
    }

    // Applies a change of what the list shows (the family, the query) and builds the list column again in place, as PickNotice
    // builds only the focus: the focus column stays as it is. A page that cannot be changed in place is built whole.
    private void ChangeNoticeList(Action change)
    {
        var center = _app.Notices;
        bool inPlace = center is not null && NotificationsContent.Visibility == Visibility.Visible && _pageScroll is not null && NotificationsContent.Children.Count == 2
            && _rowsFocus is not null && _pageKey == NoticePageKey(center) && FitNoticeLayout();
        change();
        if (center is null || CurrentPage != DeckPage.Notifications || !_expanded && !_preview) return;
        if (!inPlace) { RenderNotices(); return; }
        var old = NotificationsContent.Children[1];
        foreach (var reference in _waitingPlates.Keys.ToList())
        {
            var plates = _waitingPlates[reference];
            plates.RemoveAll(p => p.Plate.IsDescendantOf(old));
            if (plates.Count == 0) _waitingPlates.Remove(reference);
        }
        _pageRows.Clear(); _noticeBatches?.Cancel(); _noticeBatches = null; _scrollToFocusPending = false;
        _noticesPrebuilt = false;
        var list = ListColumn(center, _rowsFocus!, DateTimeOffset.UtcNow, null, restoreScroll: false);
        Grid.SetColumn(list, 1);
        NotificationsContent.Children.RemoveAt(1);
        NotificationsContent.Children.Insert(1, list);
        _pageKey = NoticePageKey(center);
        WatchPageLive();
    }

    // ----- What the search found -----

    // The fill behind what a search found, for the theme in use (NoticeSearch.MarkFill).
    private (int Generation, Brush Fill)? _markFill;
    private Brush MarkFill
    {
        get
        {
            if (_markFill is { } kept && kept.Generation == PanelTheme.Generation) return kept.Fill;
            var fill = UI.Brush(NoticeSearch.MarkFill(PanelTheme.Current).ToString());
            _markFill = (PanelTheme.Generation, fill);
            return fill;
        }
    }

    // The width a row's preview has, from the panel's width as the page shares it between its columns (RenderNotices): the list's
    // width less its border and padding, a row's padding, its icon and the scroll bar.
    private double PreviewRoom()
    {
        double total = ContentCanvas.Width - PageMargin.Left - PageMargin.Right;
        double list = Math.Max(ListMinimum, Math.Min(total - FocusMinimum, total * 308 / 760));
        return list - 1 - 14 + 8 - 16 - 34 - 8;
    }

    // The text with the runs found marked: the mark's fill and the primary text.
    private void AddMarked(System.Windows.Documents.InlineCollection inlines, string text, IReadOnlyList<TextMark> marks)
    {
        int at = 0;
        foreach (var mark in marks)
        {
            if (mark.Start < at || mark.Start + mark.Length > text.Length) continue;
            if (mark.Start > at) inlines.Add(new System.Windows.Documents.Run(text[at..mark.Start]));
            inlines.Add(new System.Windows.Documents.Run(text.Substring(mark.Start, mark.Length)) { Background = MarkFill, Foreground = UI.Brush(UI.Primary) });
            at = mark.Start + mark.Length;
        }
        if (at < text.Length) inlines.Add(new System.Windows.Documents.Run(text[at..]));
    }
}
