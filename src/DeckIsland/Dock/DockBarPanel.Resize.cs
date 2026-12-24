using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DeckIsland.Core;
using DeckIsland.Native;

namespace DeckIsland;

// Panels resized by their edges. While an edge is dragged the popup's window stands still at the largest size the panel can take and the
// panel changes inside it: a popup window moved at every step shakes.
internal sealed partial class DockBarPanel
{
    private readonly Dictionary<string, DockPanelResize> _resizable = [];
    // Ends the drag under way: true keeps the size, false goes back to the one before.
    private Action<bool>? _stopDrag;
    private Func<(int X, int Y)?> _pointer = () => GetCursorPos(out var at) ? (at.X, at.Y) : null;

    // A resizable panel's window has room for every size its edges can give from the start, and the panel moves inside it: a window that
    // is moved or resized shows its old picture in the new place for a frame, so the panel would jump at a press and at the release.
    // What is clear in it lets clicks through to the windows behind.
    private readonly Grid _room = new();
    private readonly Grid _stand = new() { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };

    // Where the panel shows at a size, its shadow's room included: not past the screen's left and top.
    private Rect Shown(Window window, DockPanelAnchor anchor, (double W, double H) size)
    {
        var (_, bounds, _, scale) = WindowsHost.WindowScreen(window);
        var (x, y, w, h) = Placement(window, anchor, size);
        var m = _surface.Margin;
        return new(Math.Max(x - Aside - m.Left, bounds.Left / scale), Math.Max(y - Aside - m.Top, bounds.Top / scale), w + m.Left + m.Right, h + m.Top + m.Bottom);
    }

    // The window for every size. No wider than the screen: WPF would move it.
    private Rect MostRoom(Window window, DockPanelAnchor anchor)
    {
        var (_, bounds, _, scale) = WindowsHost.WindowScreen(window);
        var most = Shown(window, anchor, LargestSize(window));
        return new(most.X, most.Y, Math.Min(most.Width, bounds.Right / scale - most.X), most.Height);
    }

    private void Stand(Window window, DockPanelAnchor anchor, (double W, double H) size, Rect most)
    {
        var at = Shown(window, anchor, size);
        (_surface.Width, _surface.Height) = (at.Width - _surface.Margin.Left - _surface.Margin.Right, at.Height - _surface.Margin.Top - _surface.Margin.Bottom);
        _stand.Margin = new Thickness(at.X - most.X, at.Y - most.Y, 0, 0);
    }

    /// <summary>The size kept for a panel, and what keeps one (null: the panel's own size again).</summary>
    public Func<string, DockPanelSize?>? SavedSize { get; init; }
    public Action<string, DockPanelSize?>? KeepSize { get; init; }

    /// <summary><see cref="Toggle"/> for a panel whose edges can be dragged.</summary>
    public void ToggleSized(string key, FrameworkElement from, DockPanelResize resize, bool focus = false)
    {
        _resizable[key] = resize;
        var size = SizeOf(key, resize);
        Toggle(key, from, size, () => Build(resize, size), focus);
    }

    /// <summary><see cref="Refresh()"/> after the page's own size changed.</summary>
    public void Refresh(string key, DockPanelResize resize) { if (OpenKey == key) { _resizable[key] = resize; Refresh(); } }

    /// <summary>Builds the open resizable panel's page again at its size.</summary>
    public void Refresh()
    {
        if (OpenKey is not { } key || !_resizable.TryGetValue(key, out var resize) || _stopDrag is not null || _cancelMorph is not null) return;
        var size = SizeOf(key, resize);
        Swap(size, Build(resize, size), quiet: true);
    }

    private static FrameworkElement Build(DockPanelResize resize, (double W, double H) size) => resize.Build((size.W - DockPanelResize.Chrome, size.H - DockPanelResize.Chrome));

    private (double W, double H) SizeOf(string key, DockPanelResize resize)
    {
        if (SavedSize?.Invoke(key) is not { } saved || Window.GetWindow(_bar) is not { } window) return resize.Own;
        return DockReplacementPanels.Sized((saved.W, resize.Taller ? saved.H : resize.Own.H), resize.Least, Inner(LargestSize(window), TextFactor(window, resize.Least.W)));
    }

    // The screen's room, and no more than WPF gives a popup: three quarters of the screen's area.
    private (double W, double H) LargestSize(Window window)
    {
        var (_, bounds, _, scale) = WindowsHost.WindowScreen(window);
        var room = Placement(window, new(0, 0), (double.MaxValue, double.MaxValue));
        return (room.W, Math.Min(room.H, Math.Floor(bounds.Height / scale * .75 - _surface.Margin.Top - _surface.Margin.Bottom)));
    }

    private Grid WithGrips(string key, DockPanelResize resize, FrameworkElement scroller, FrameworkElement page)
    {
        var grid = new Grid { Children = { scroller } };
        foreach (var grip in DockPanelGrips.Make(_top, resize.Taller, _highContrast ? SystemColors.WindowTextBrush : UI.Brush(PanelTheme.Main.Secondary), (side, e, grip) =>
        {
            e.Handled = true;
            if (_stopDrag is not null || _cancelMorph is not null || _closing is not null) return;
            if (e.ClickCount == 2) { KeepSize?.Invoke(key, null); Refresh(); }
            else if (e.ClickCount == 1) Drag(key, resize, page, side, grip);
        })) grid.Children.Add(grip);
        return grid;
    }

    private void Drag(string key, DockPanelResize resize, FrameworkElement page, DockPanelGrip side, FrameworkElement grip)
    {
        if (Window.GetWindow(_bar) is not { } window || _open is not { } open || _pointer() is not { } first) return;
        var (_, bounds, _, scale) = WindowsHost.WindowScreen(window);
        double viewW = bounds.Width / scale, centre = _bar.PointToScreen(new Point()).X / scale - bounds.Left / scale + open.Anchor.X + open.Anchor.W / 2;
        (double W, double H) before = (_surface.Width, _surface.Height), now = before, room = LargestSize(window);
        double text = UI.GetScale(page);
        var least = Outer(resize.Least, text);
        var (pageW, pageH) = (page.Width, page.Height);
        var most = MostRoom(window, open.Anchor);
        double At(int x) => DockReplacementPanels.WidthAt(x / scale - bounds.Left / scale, side == DockPanelGrip.Right, centre, viewW);

        void Put((double W, double H) size)
        {
            now = size;
            Stand(window, open.Anchor, size, most);
            var (w, h) = (_surface.Width, _surface.Height);
            if (!double.IsNaN(pageW)) page.Width = Math.Max(0, pageW + (w - before.W) / text);
            if (!double.IsNaN(pageH)) page.Height = Math.Max(0, pageH + (h - before.H) / text);
        }
        void Moved(object sender, MouseEventArgs e)
        {
            if (_pointer() is not { } at) return;
            var size = side == DockPanelGrip.Far
                ? (before.W, before.H + (_top ? at.Y - first.Y : first.Y - at.Y) / scale)
                : (before.W + At(at.X) - At(first.X), before.H);
            // Whole and even, as the panel stands on whole units round its middle: the edge that stays would shake by a pixel.
            size = (Math.Round(size.Item1 / 2) * 2, Math.Round(size.Item2));
            size = DockReplacementPanels.Sized(size, (Math.Min(least.W, room.W), Math.Min(least.H, room.H)), room);
            if (size != now) Put(size);
        }
        void Released(object sender, MouseButtonEventArgs e) => _stopDrag?.Invoke(true);
        void Lost(object sender, MouseEventArgs e) => _stopDrag?.Invoke(false);

        if (!grip.CaptureMouse()) return;
        _stopDrag = keep =>
        {
            _stopDrag = null;
            grip.MouseMove -= Moved; grip.MouseLeftButtonUp -= Released; grip.LostMouseCapture -= Lost;
            grip.ReleaseMouseCapture();
            var end = keep ? now : before;
            Put(end);
            if (!keep || end == before) return;
            // The height is kept as it was set, not as a smaller screen cut it.
            var kept = Inner(end, text);
            KeepSize?.Invoke(key, new(kept.W, side == DockPanelGrip.Far ? kept.H : SavedSize?.Invoke(key)?.H ?? resize.Own.H));
            if (!resize.Stretches) Refresh();
        };
        grip.MouseMove += Moved; grip.MouseLeftButtonUp += Released; grip.LostMouseCapture += Lost;
    }
}
