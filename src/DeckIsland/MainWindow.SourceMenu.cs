using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using DeckIsland.Core;
using DeckIsland.Native;

namespace DeckIsland;

public partial class MainWindow
{
    private PromptTimer _sourceMenuWatch = null!;
    private PointerPressObserver? _sourceMenuPress;
    private DateTimeOffset? _sourceMenuOutsideAt;
    private Rect _sourceMenuBounds = Rect.Empty;
    // The menu machinery below serves one open drop-down at a time: the music page's source menu, or a converter picker
    // (ShowAnchoredMenu). It keeps the panel open while the pointer is over the menu, a window of its own.
    private FrameworkElement? _anchorElement;
    private DeckPage _menuPage = DeckPage.Music;
    private FrameworkElement _menuAnchor { get => _anchorElement ?? MediaSourceButton; set => _anchorElement = value; }
    private ContextMenu? AnchorMenu { get => _menuAnchor.ContextMenu; set => _menuAnchor.ContextMenu = value; }

    // A classic drop-down under `anchor`, as wide as it, drawn over the panel and past its edge if it needs to.
    private void ShowAnchoredMenu(FrameworkElement anchor, IReadOnlyList<(string Label, bool Chosen)> items, Action<int> pick)
    {
        if (AnchorMenu is { IsOpen: true } && ReferenceEquals(_menuAnchor, anchor)) { CloseSourceMenu(); return; }
        CloseSourceMenu();
        var menu = new ContextMenu { Style = (Style)FindResource("MediaSourceMenu"), IsTextSearchEnabled = true };
        MenuItem? chosen = null;
        for (int i = 0; i < items.Count; i++)
        {
            int index = i;
            var (label, on) = items[i];
            var item = new MenuItem { Style = (Style)FindResource("MediaSourceMenuItem"), IsCheckable = true, IsChecked = on, Tag = "single",
                Header = new TextBlock { Text = label, FontSize = 12.5, Foreground = UI.Brush(Look.Primary), TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center } };
            TextSearch.SetText(item, label);
            System.Windows.Automation.AutomationProperties.SetName(item, label);
            item.Click += (_, _) => { CloseSourceMenu(); pick(index); };
            menu.Items.Add(item);
            if (on) chosen = item;
        }
        // An anchor in the taskbar's panel (DockConverterPage): the island is collapsed there, and its watch below would close the menu at once.
        if (Window.GetWindow(anchor) != this)
        {
            PopupMotion.Attach(menu, () => menu.Template?.FindName("Chrome", menu) as UIElement);
            menu.PlacementTarget = anchor; menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
            menu.Width = Math.Max(150, anchor.ActualWidth); menu.MaxHeight = 300;
            menu.Opened += (_, _) => chosen?.BringIntoView();
            anchor.Unloaded += (_, _) => menu.IsOpen = false;
            menu.IsOpen = true;
            return;
        }
        WatchSourceMenu(menu);
        _menuAnchor = anchor; _menuPage = CurrentPage; AnchorMenu = menu;
        menu.PlacementTarget = anchor; menu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
        UI.Scale(menu, _scale); menu.VerticalOffset = 4 * _scale;
        menu.Width = Math.Max(150, anchor.ActualWidth); menu.MaxHeight = 300;
        menu.Opened += (_, _) => chosen?.BringIntoView();
        menu.IsOpen = true;
    }

    private void ResizeSourceMenu(ContextMenu menu)
    {
        var compact = MusicSizes.For(PanelSize.Compact);
        var standard = MusicSizes.For(PanelSize.Standard);
        var spacious = MusicSizes.For(PanelSize.Spacious);
        // The presets are interpolation anchors, not buckets. The narrower
        // dimension limits typography for wide/short and narrow/tall panels.
        // The compact and standard music presets share their width; a width up to it counts as standard.
        static double Step(double value, double small, double middle, double large) => Math.Clamp(
            value <= middle ? (middle > small ? (value - small) / (middle - small) : 1) : 1 + (value - middle) / (large - middle), 0, 3);
        double widthStep = Step(ContentCanvas.Width, compact.Width, standard.Width, spacious.Width);
        double heightStep = Step(ContentCanvas.Height, compact.Height, standard.Height, spacious.Height);
        double density = Math.Min(widthStep, heightStep), font = 10.5 + density, gap = 3 + 1.5 * density;
        double maxWidth = Math.Min(172 + 28 * Math.Min(1, widthStep) + 32 * Math.Max(0, widthStep - 1), Math.Max(120, ContentCanvas.Width - 40));
        menu.Padding = new Thickness(2 + Math.Min(1, density));
        double anchorTop = MediaSourceButton.TranslatePoint(new Point(0, 0), ExpandedContent).Y, anchorBottom = anchorTop + MediaSourceButton.ActualHeight;
        double gapBelow = Math.Abs(menu.VerticalOffset) / _scale, below = ContentCanvas.Height - anchorBottom - gapBelow - 8, above = anchorTop - gapBelow - 8;
        // A button near the panel's bottom (the music page's lower toolbar) opens its menu upward, where the room is.
        bool up = above > below;
        menu.Placement = up ? System.Windows.Controls.Primitives.PlacementMode.Top : System.Windows.Controls.Primitives.PlacementMode.Bottom;
        menu.VerticalOffset = (up ? -1 : 1) * gapBelow * _scale;
        menu.MaxHeight = Math.Clamp(up ? above : below, 18 + 2 * density + 2 * menu.Padding.Top + 2, 400);
        foreach (var separator in menu.Items.OfType<Separator>())
            separator.Margin = new Thickness(4 + density, 2 + density, 6 + density, 2 + density);
        foreach (var item in menu.Items.OfType<MenuItem>())
        {
            item.Height = 18 + 2 * density; item.Padding = new Thickness(4 + density, 0, 6 + density, 0);
            if (item.Header is TextBlock action) { action.FontSize = font; continue; }
            var row = (Grid)item.Header;
            var source = (TextBlock)row.Children[0]; var title = (MusicMarquee)row.Children[1]; var status = (TextBlock)row.Children[2];
            source.FontSize = font; source.MaxWidth = font * 8; source.Margin = new Thickness(0, 0, gap, 0);
            title.FontSize = font - .5; title.Height = item.Height; title.Margin = new Thickness(0, 0, gap * 2, 0); status.FontSize = font - 1.5;
        }
        menu.Width = maxWidth;
        menu.HorizontalOffset = MediaSourceButton.ActualWidth - menu.Width;
    }

    private void TickSourceMenu()
    {
        var now = DateTimeOffset.UtcNow;
        CheckSourceMenuPointer(WindowsHost.Cursor(), now: now);
        UpdateSourceMenuTitles(TextScrolls);
    }
    private void UpdateSourceMenuTitles(bool scrolls)
    {
        if (AnchorMenu is not { IsOpen: true } menu) return;
        foreach (var item in menu.Items.OfType<MenuItem>())
            if (item.Header is Grid { Children.Count: > 1 } row && row.Children[1] is MusicMarquee title) title.SetScrolling(scrolls);
    }

    private void WatchSourceMenu(ContextMenu menu)
    {
        PopupMotion.Attach(menu, () => menu.Template?.FindName("Chrome", menu) as UIElement);
        SizeChangedEventHandler resized = (_, _) => { if (menu.IsOpen && ReferenceEquals(_menuAnchor, MediaSourceButton)) ResizeSourceMenu(menu); };
        menu.Opened += (_, _) =>
        {
            if (!ReferenceEquals(AnchorMenu, menu)) { menu.IsOpen = false; return; }
            _hover.Stop(); _leave.Stop(); _sourceMenuOutsideAt = null;
            UpdateSourceMenuTitles(TextScrolls);
            ContentCanvas.SizeChanged += resized;
            menu.UpdateLayout(); _sourceMenuBounds = ScreenBounds(menu);
            _sourceMenuPress?.Dispose();
            _sourceMenuPress = new PointerPressObserver(Dispatcher, point =>
            {
                if (!_app.Exiting && ReferenceEquals(AnchorMenu, menu)) CheckSourceMenuPointer(point, pressed: true);
            });
            _sourceMenuWatch.Start();
        };
        menu.AddHandler(Mouse.PreviewMouseDownOutsideCapturedElementEvent, new MouseButtonEventHandler((_, _) =>
            CheckSourceMenuPointer(WindowsHost.Cursor(), pressed: true)), true);
        menu.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { CloseSourceMenu(); SetExpanded(false, keyboard: true); e.Handled = true; }
        };
        menu.Closed += (_, _) =>
        {
            ContentCanvas.SizeChanged -= resized;
            if (!ReferenceEquals(AnchorMenu, menu)) return;
            _sourceMenuWatch.Stop(); _sourceMenuPress?.Dispose(); _sourceMenuPress = null; _sourceMenuOutsideAt = null;
            if (!_expanded || _app.Exiting) return;
            _pointerInside = ScreenBounds(Island).Contains(WindowsHost.Cursor());
            _leave.Stop();
            // After selecting a source, allow the pointer to return from the old
            // menu bounds to the panel even when the normal close delay is zero.
            if (!_pointerInside && !_preview)
            { _leave.Interval = TimeSpan.FromMilliseconds(Math.Max(250, Settings.CloseDelay)); _leave.Start(); }
        };
    }

    private static Rect ScreenBounds(FrameworkElement element)
    {
        if (!element.IsVisible || PresentationSource.FromVisual(element) is null || element.ActualWidth <= 0 || element.ActualHeight <= 0) return Rect.Empty;
        return new Rect(element.PointToScreen(new Point()), element.PointToScreen(new Point(element.ActualWidth, element.ActualHeight)));
    }

    internal void CheckSourceMenuPointer(Point screenPoint, bool pressed = false, DateTimeOffset? now = null)
    {
        if (AnchorMenu is not { } menu || !menu.IsOpen && !pressed) return;
        if (!_expanded || !IsVisible || CurrentPage != _menuPage) { CloseSourceMenu(); return; }
        var bounds = ScreenBounds(menu);
        if (!bounds.IsEmpty) _sourceMenuBounds = bounds;
        var anchor = ScreenBounds(_menuAnchor);
        bool inPanel = ScreenBounds(Island).Contains(screenPoint);
        bool inMenu = _sourceMenuBounds.Contains(screenPoint), inAnchor = anchor.Contains(screenPoint);
        if (pressed)
        {
            if (!inMenu && !inAnchor)
            {
                CloseSourceMenu();
                if (!inPanel) { _preview = false; _pointerInside = false; SetExpanded(false); }
            }
            return;
        }
        // The menu is a separate HWND. Use physical screen bounds instead of
        // MouseLeave, which also fires while crossing between these two windows.
        Rect bridge = Rect.Empty;
        if (!anchor.IsEmpty && !_sourceMenuBounds.IsEmpty)
        {
            double top = Math.Min(anchor.Bottom, _sourceMenuBounds.Top), bottom = Math.Max(anchor.Bottom, _sourceMenuBounds.Top);
            if (_sourceMenuBounds.Bottom <= anchor.Top) { top = _sourceMenuBounds.Bottom; bottom = anchor.Top; }
            bridge = new Rect(new Point(Math.Min(anchor.Left, _sourceMenuBounds.Left), top),
                new Point(Math.Max(anchor.Right, _sourceMenuBounds.Right), bottom));
            bridge.Inflate(4, 4);
        }
        if (inMenu || inAnchor || bridge.Contains(screenPoint))
        { _sourceMenuOutsideAt = null; _leave.Stop(); return; }
        var time = now ?? DateTimeOffset.UtcNow;
        _sourceMenuOutsideAt ??= time;
        if ((time - _sourceMenuOutsideAt.Value).TotalMilliseconds < Math.Max(250, Settings.CloseDelay)) return;
        CloseSourceMenu(); _pointerInside = inPanel;
        if (!inPanel && !_preview) SetExpanded(false);
    }

    private void CloseSourceMenu()
    {
        if (AnchorMenu is { IsOpen: true } menu) menu.IsOpen = false;
        _sourceMenuWatch.Stop(); _sourceMenuPress?.Dispose(); _sourceMenuPress = null; _sourceMenuOutsideAt = null;
    }
}
