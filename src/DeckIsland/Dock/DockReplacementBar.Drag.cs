using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DeckIsland.Core;

namespace DeckIsland;

// Dragging an item along the bar, after Crest's ItemDrop: its icon follows the pointer, a line shows the gap it goes in, and a trash
// over its own place (past the bar, on the screen's side) takes it off the bar once the pointer rests on it. Released on the line it
// moves there; anywhere else, on its own place or after Esc nothing changes. The apps never drag: they are the apps' own buttons.
internal sealed partial class DockReplacementBar
{
    private static readonly Brush Accent = new SolidColorBrush(Color.FromRgb(0x0A, 0x84, 0xFF));
    // Crest arms the trash once the pointer has rested on it, so a drag that only passes over it takes nothing.
    private static readonly TimeSpan TrashArmDelay = TimeSpan.FromMilliseconds(300);
    private const double TrashSize = 40, TrashGap = 12;

    private readonly Action<DockZones>? _edit;

    // What the live bar does with its items and its empty space (DockReplacementWindow); the preview leaves them unset.
    public event Action<string, FrameworkElement>? ItemClicked;
    public event Action<string, FrameworkElement>? ItemMenu;
    public event Action? EmptyMenu;
    public event Action? EmptyDoubleClick;

    // A right or double click beside the buttons: not on one of them.
    private void WatchEmptySpace()
    {
        MouseRightButtonUp += (_, e) => { if (_dragging || OnButton(e.OriginalSource)) return; EmptyMenu?.Invoke(); e.Handled = true; };
        MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2 && !OnButton(e.OriginalSource)) { EmptyDoubleClick?.Invoke(); e.Handled = true; } };
    }

    private static bool OnButton(object source)
    {
        for (var node = source as DependencyObject; node is not null; node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
            if (node is System.Windows.Controls.Primitives.ButtonBase) return true;
        return false;
    }
    private readonly List<(string Id, FrameworkElement Element)> _placed = [];
    private string? _pressed;
    private Point _pressedAt;
    private bool _dragging, _cancelled;
    private Canvas? _overlay;
    private Border? _line, _trash;
    private FrameworkElement? _ghost;
    private DateTime? _onTrashSince;

    private void Place(string id, FrameworkElement element)
    {
        _placed.Add((id, element));
        if (_edit is null || id is "apps" or "more") return;
        // Enter and Space on a focused item (Win+B, the arrows) click it; a mouse click comes through the preview events below.
        if (id != "tray" && (element as Button ?? (element as Panel)?.Children.OfType<Button>().FirstOrDefault()) is { } keyed)
            keyed.Click += (_, _) => { if (!_dragging) ItemClicked?.Invoke(id, element); };
        element.Focusable = true;
        element.FocusVisualStyle = null;
        // Preview: the button handles the press itself, so the plain events never reach here.
        element.PreviewMouseLeftButtonDown += (_, e) =>
        {
            if (id == "tray" && OnTrayIcon(e.OriginalSource)) return;
            _pressed = id;
            _pressedAt = e.GetPosition(_desktop);
            _cancelled = false;
            element.CaptureMouse();
            e.Handled = true;
        };
        element.PreviewMouseMove += (_, e) =>
        {
            if (_pressed != id || !element.IsMouseCaptured || _cancelled) return;
            var at = e.GetPosition(_desktop);
            if (!_dragging)
            {
                if (Math.Abs(at.X - _pressedAt.X) < SystemParameters.MinimumHorizontalDragDistance &&
                    Math.Abs(at.Y - _pressedAt.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                // Locked: the move is neither a drag nor a click.
                if (!_settings.DragWithoutSettings && !Application.Current.Windows.OfType<SettingsWindow>().Any(w => w.IsVisible && w.WindowState != WindowState.Minimized))
                {
                    _cancelled = true;
                    return;
                }
                BeginDrag(id, element);
            }
            Track(id, at);
        };
        element.PreviewMouseLeftButtonUp += (_, e) =>
        {
            if (_pressed != id) return;
            var at = e.GetPosition(_desktop);
            bool drop = _dragging && !_cancelled;
            if (drop) CommitDrop(id, at);
            bool click = !_dragging && !_cancelled;
            if (!click) _panel?.KeepOpen();
            EndDrag();
            element.ReleaseMouseCapture();
            if (click) ItemClicked?.Invoke(id, element);
            e.Handled = true;
        };
        element.MouseRightButtonUp += (_, e) => { if (_dragging || OnTrayIcon(e.OriginalSource)) return; ItemMenu?.Invoke(id, element); e.Handled = true; };
        element.LostMouseCapture += (_, _) => { if (_pressed == id && !element.IsMouseCaptured) EndDrag(); };
        element.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape || !_dragging) return;
            _cancelled = true;
            element.ReleaseMouseCapture();
            EndDrag();
            e.Handled = true;
        };
    }

    private void BeginDrag(string id, FrameworkElement element)
    {
        _dragging = true;
        _onTrashSince = null;
        element.Focus();
        element.Opacity = 0.4;
        _overlay = new Canvas { IsHitTestVisible = false };
        _desktop.Children.Add(_overlay);
        _line = new Border { Width = 2, Height = _icon, CornerRadius = new CornerRadius(1), Background = Accent, Visibility = Visibility.Collapsed };
        _ghost = new TextBlock { Text = DockItemInfo.Glyph(id), FontFamily = Symbols, FontSize = _icon, Foreground = _ink };
        _overlay.Children.Add(_line);
        if (DockReplacementItems.IsRemovable(id) && id != "tray")
        {
            // Over the item's own place, past the bar on the screen's side, as Crest's trashBox.
            var own = Bounds(element);
            bool top = _settings.Edge == DockEdge.Top;
            _trash = new Border
            {
                Width = TrashSize, Height = TrashSize, CornerRadius = new CornerRadius(TrashSize / 2),
                Background = new SolidColorBrush(Color.FromArgb(0xE6, 0x2C, 0x2C, 0x30)), BorderBrush = Brushes.Transparent, BorderThickness = new Thickness(2),
                Child = new TextBlock { Text = "", FontFamily = Symbols, FontSize = 16, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
            };
            var bar = Bounds(this);
            Canvas.SetLeft(_trash, own.Left + own.Width / 2 - TrashSize / 2);
            Canvas.SetTop(_trash, top ? bar.Bottom + TrashGap : bar.Top - TrashGap - TrashSize);
            _overlay.Children.Add(_trash);
        }
        _overlay.Children.Add(_ghost);
    }

    private void Track(string id, Point at)
    {
        if (_ghost is null || _line is null) return;
        Canvas.SetLeft(_ghost, at.X - _icon / 2.0);
        Canvas.SetTop(_ghost, at.Y - _icon / 2.0);
        bool onTrash = OnTrash(at);
        if (onTrash && _onTrashSince is null)
        {
            _onTrashSince = DateTime.UtcNow;
            // The pointer may rest without moving: the trash shows it is armed when the wait is over.
            var arm = new System.Windows.Threading.DispatcherTimer { Interval = TrashArmDelay };
            arm.Tick += (_, _) =>
            {
                arm.Stop();
                if (_trash is not null && TrashArmed()) _trash.BorderBrush = Brushes.IndianRed;
            };
            arm.Start();
        }
        else if (!onTrash) _onTrashSince = null;
        if (_trash is not null) _trash.BorderBrush = TrashArmed() ? Brushes.IndianRed : Brushes.Transparent;
        var place = onTrash ? null : PlaceAt(id, at);
        _line.Visibility = place is null ? Visibility.Collapsed : Visibility.Visible;
        if (place is not { } p) return;
        var bar = Bounds(this);
        Canvas.SetLeft(_line, p.LineX - 1);
        Canvas.SetTop(_line, bar.Top + (bar.Height - _icon) / 2);
    }

    private void CommitDrop(string id, Point at)
    {
        if (_edit is not { } edit) return;
        var zones = _settings.Zones;
        DockZones next;
        if (OnTrash(at)) next = TrashArmed() ? DockReplacementItems.Remove(zones, id) : zones;
        else next = PlaceAt(id, at) is { } p ? DockReplacementItems.MoveBefore(zones, id, p.Zone, p.Before) : zones;
        // After the release: the edit draws the bar again, which would take the pressed item away under its own handler.
        if (!ReferenceEquals(next, zones)) Dispatcher.BeginInvoke(() => edit(next));
    }

    private void EndDrag()
    {
        foreach (var (_, element) in _placed) element.Opacity = 1;
        if (_overlay is not null) _desktop.Children.Remove(_overlay);
        _overlay = null; _line = null; _trash = null; _ghost = null;
        _dragging = false;
        _pressed = null;
        _onTrashSince = null;
    }

    private bool OnTrash(Point at) => _trash is not null && new Rect(Canvas.GetLeft(_trash), Canvas.GetTop(_trash), TrashSize, TrashSize).Contains(at);
    private bool TrashArmed() => _onTrashSince is { } since && DateTime.UtcNow - since >= TrashArmDelay;

    // Where `id` released at `at` lands: the zone under the pointer (the nearest one beside it), before the first item there whose
    // middle is right of the pointer (the zone's end past them all), with the line in that gap. Null off the bar, or on its own place.
    private (DockZone Zone, string? Before, double LineX)? PlaceAt(string id, Point at)
    {
        var bar = Bounds(this);
        if (at.X < bar.Left || at.X > bar.Right || at.Y < bar.Top - bar.Height || at.Y > bar.Bottom + bar.Height) return null;
        var zones = _settings.Zones;
        var items = _placed
            .Select(p => (p.Id, Box: Bounds(p.Element), Zone: DockReplacementItems.ZoneOf(zones, p.Id)))
            .Where(p => p.Zone is not null && p.Box.Width > 0)
            .ToList();
        if (items.Count == 0) return null;
        // The zone of the item nearest the pointer; across a zone's gap the nearer side decides.
        var nearest = items.MinBy(p => p.Box.Left > at.X ? p.Box.Left - at.X : at.X > p.Box.Right ? at.X - p.Box.Right : 0);
        var zone = nearest.Zone!.Value;
        var inZone = items.Where(p => p.Zone == zone && p.Id != id).ToList();
        var before = inZone.FirstOrDefault(p => p.Box.Left + p.Box.Width / 2 > at.X);
        double gap = _settings.WidgetSpacing / 2.0;
        double line = before.Id is not null ? before.Box.Left - gap : inZone.Count > 0 ? inZone[^1].Box.Right + gap : nearest.Box.Left - gap;
        if (ReferenceEquals(DockReplacementItems.MoveBefore(zones, id, zone, before.Id), zones)) return null;
        return (zone, before.Id, line);
    }

    private Rect Bounds(FrameworkElement element) =>
        element.IsVisible ? element.TransformToAncestor(_desktop).TransformBounds(new Rect(element.RenderSize)) : Rect.Empty;
}
