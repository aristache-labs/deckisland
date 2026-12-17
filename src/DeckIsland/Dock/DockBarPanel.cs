using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using DeckIsland.Core;
using DeckIsland.Native;

namespace DeckIsland;

// The bar's floating panel (Step 18), after Crest's BarPanel: one per bar, centred over the item that opened it, Gap past the bar,
// kept Edge inside the screen and lowered to the room there (its content scrolls past that). It grows from the bar's side, fades out,
// and closes on a click elsewhere, on Esc (the keyboard going back to the app it came from), and when the bar is drawn again. A click on
// the item it is open over closes it; on another item, that item's content takes its place at once.
internal sealed class DockBarPanel
{
    private readonly FrameworkElement _bar;
    private readonly bool _top, _highContrast;
    private readonly Action? _keysBack;
    private readonly Popup _popup;
    private readonly Border _surface;
    private readonly ScaleTransform _grow = new();
    private readonly TranslateTransform _nudge = new();
    private (string Key, DockPanelAnchor Anchor)? _open;
    private FrameworkElement? _from;
    // A press on the item it was open over starts closing it (WatchOutside) before that item's click: the click must not open it again.
    private (string Key, DockPanelAnchor Anchor, DateTime At)? _justClosed;
    private static readonly TimeSpan ClickAfterClose = TimeSpan.FromMilliseconds(400);

    // StaysOpen lets go of the mouse when something inside the panel captures it (the player's bars, its menu), and a click elsewhere then
    // no longer closes it: while it is open a press outside it is watched for here. A press on one of this app's other windows (a menu
    // of the panel) does not count; a press on the bar does, and its item's own click then opens or closes as usual.
    private readonly DispatcherTimer _outside = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(40) };
    private bool _wasDown;
    // A press that opened (or switched to) the panel can be noticed by the watcher only after its click: it must not close what it opened.
    private DateTime _shownAt;
    private readonly DispatcherTimer _deferredClose = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(250) };
    [StructLayout(LayoutKind.Sequential)] private struct Pt { public int X, Y; }
    [DllImport("user32")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32")] private static extern bool GetCursorPos(out Pt point);
    [DllImport("user32")] private static extern nint WindowFromPoint(Pt point);
    [DllImport("user32")] private static extern nint GetAncestor(nint window, uint flags);
    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);

    private void WatchOutside(object? sender, EventArgs e)
    {
        bool down = (GetAsyncKeyState(0x01) & 0x8000) != 0 || (GetAsyncKeyState(0x02) & 0x8000) != 0;
        bool pressed = down && !_wasDown;
        _wasDown = down;
        if (!pressed || !_popup.IsOpen || DateTime.UtcNow - _shownAt < TimeSpan.FromMilliseconds(150)
            || PresentationSource.FromVisual(_surface) is null || !GetCursorPos(out var at)) return;
        var origin = _surface.PointToScreen(new Point(0, 0));
        var scale = PresentationSource.FromVisual(_surface)?.CompositionTarget?.TransformToDevice.M11 ?? 1;
        double w = _surface.ActualWidth * scale, h = _surface.ActualHeight * scale;
        if (at.X >= origin.X && at.X < origin.X + w && at.Y >= origin.Y && at.Y < origin.Y + h) return;
        var under = GetAncestor(WindowFromPoint(at), 2);
        GetWindowThreadProcessId(under, out uint process);
        var bar = Window.GetWindow(_bar) is { } window ? new System.Windows.Interop.WindowInteropHelper(window).Handle : 0;
        if (process == Environment.ProcessId && under != bar) return;
        // A press on the bar may be on another item with a panel: its click switches panels, so the close waits for it.
        if (under == bar) { _deferredClose.Stop(); _deferredClose.Start(); return; }
        Close();
    }

    public bool IsOpen => _popup.IsOpen;
    public event Action? Closed;

    // The panel is the bar's own colour (black on the Island background, as Crest's), so the two read as one surface.
    public DockBarPanel(FrameworkElement bar, bool top, bool highContrast, Color tint, Action? keysBack = null, Func<bool>? glides = null)
    {
        _bar = bar; _top = top; _highContrast = highContrast; _keysBack = keysBack; _glides = glides ?? (() => true);
        _surface = new Border
        {
            Background = highContrast ? SystemColors.WindowBrush : new SolidColorBrush(Color.FromArgb(0xF2, tint.R, tint.G, tint.B)),
            BorderBrush = highContrast ? SystemColors.WindowTextBrush : new SolidColorBrush(Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(DockReplacementPanels.Radius),
            Padding = new Thickness(DockReplacementPanels.Pad),
            // Room for the shadow round it.
            Margin = new Thickness(16),
            Effect = highContrast ? null : new DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Direction = 270, Opacity = 0.35 },
            RenderTransformOrigin = new Point(0.5, top ? 0 : 1),
            RenderTransform = new TransformGroup { Children = { _grow, _nudge } },
        };
        _popup = new Popup
        {
            // Not closed by WPF at a press outside (it would vanish at once): WatchOutside closes it with its spring instead, and a press
            // on another item finds it still open, so the panel switches.
            Child = _surface, AllowsTransparency = true, StaysOpen = true, Placement = PlacementMode.Absolute, PopupAnimation = PopupAnimation.None,
        };
        _outside.Tick += WatchOutside;
        _deferredClose.Tick += (_, _) => { _deferredClose.Stop(); Close(); };
        _popup.Opened += (_, _) => { _wasDown = true; _outside.Start(); };
        _popup.Closed += (_, _) =>
        {
            _outside.Stop();
            if (_open is { } was) _justClosed = (was.Key, was.Anchor, DateTime.UtcNow);
            _open = null;
            Closed?.Invoke();
        };
        _surface.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            Close();
            _keysBack?.Invoke();
            e.Handled = true;
        };
    }

    /// <summary>Opens <paramref name="content"/> (<paramref name="size"/>: what it wants, DIPs) over <paramref name="from"/>; a second click there closes it.</summary>
    /// <param name="underlay">Drawn behind the content over the whole surface, clipped to its rounded outline (the music card's cover colours).</param>
    public void Toggle(string key, FrameworkElement from, (double W, double H) size, Func<FrameworkElement> content, bool focus = false, FrameworkElement? underlay = null)
    {
        var anchor = Anchor(from);
        if (DockReplacementPanels.Closes(_open, key, anchor)) { Close(); return; }
        if (_justClosed is { } c && DateTime.UtcNow - c.At < ClickAfterClose && DockReplacementPanels.Closes((c.Key, c.Anchor), key, anchor)) { _justClosed = null; return; }
        Show(key, from, anchor, size, content(), focus, underlay: underlay);
    }

    /// <summary>The open panel shows <paramref name="content"/> at <paramref name="size"/> instead, over the same item (a Quick Settings page).</summary>
    /// <param name="quiet">Without the fade: the same view with new values.</param>
    public void Swap((double W, double H) size, FrameworkElement content, bool quiet = false)
    {
        if (_open is not { } open || _from is null || !_popup.IsOpen) return;
        Show(open.Key, _from, open.Anchor, size, content, focus: false, animate: !quiet);
    }

    /// <summary>The key of what the panel shows, or null when closed.</summary>
    public string? OpenKey => _popup.IsOpen ? _open?.Key : null;

    public void CloseNow() => _popup.IsOpen = false;

    public void Close()
    {
        if (!_popup.IsOpen) return;
        if (DockReplacementBar.ReducedMotion) { _popup.IsOpen = false; return; }
        // As Crest's close (springs.close, 0.32 s, almost no bounce): it fades and shrinks back toward the bar.
        var time = new Duration(DockReplacementMotion.SpringTime(CloseVisual));
        var spring = new DockReplacementBar.SpringEase(CloseVisual, CloseBounce);
        var fade = new DoubleAnimation(0, time) { EasingFunction = spring };
        fade.Completed += (_, _) => { if (_surface.Opacity == 0) _popup.IsOpen = false; };
        _surface.BeginAnimation(UIElement.OpacityProperty, fade);
        _grow.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, time) { EasingFunction = spring });
        _grow.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, time) { EasingFunction = spring });
    }

    // The item's span along the bar, in the bar's DIPs.
    private DockPanelAnchor Anchor(FrameworkElement from) =>
        from.IsLoaded ? new(from.TranslatePoint(new Point(0, 0), _bar).X, from.ActualWidth) : new(0, 0);

    private void Show(string key, FrameworkElement from, DockPanelAnchor anchor, (double W, double H) want, FrameworkElement content, bool focus, bool animate = true, FrameworkElement? underlay = null)
    {
        if (Window.GetWindow(_bar) is not { } window) return;
        if (_morphing) return;
        if (_popup.IsOpen && animate && _open is { } current && current.Key != key)
        {
            _deferredClose.Stop();
            if (_glides() && !DockReplacementBar.ReducedMotion && _surface.ActualWidth > 0) { Morph(window, key, from, anchor, want, content, focus, underlay); return; }
            // Without the animation: the open panel goes at once and the new one opens as from closed.
            _popup.IsOpen = false;
        }
        _from = from;
        // The AI usage and Now Playing panels are solid; the others keep the bar's slight see-through.
        if (!_highContrast && _surface.Background is SolidColorBrush tint)
            _surface.Background = new SolidColorBrush(Color.FromArgb(key is "usage" or "nowplaying" or "hardware" or "shelf" or "github" or "todo" or "note" or "world" or "converter" or "devices" or "screentime" or "wallpapers" ? (byte)0xFF : (byte)0xF2, tint.Color.R, tint.Color.G, tint.Color.B));
        var (x, y, w, h) = Placement(window, anchor, want);
        _surface.Width = w; _surface.Height = h;
        var scroller = new ScrollViewer
        {
            Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
        };
        if (underlay is null) _surface.Child = scroller;
        else
        {
            // Out to the border's inside edge, past the padding, and cut to the surface's rounded corners.
            double inset = _surface.BorderThickness.Left, radius = Math.Max(0, DockReplacementPanels.Radius - inset);
            underlay.Margin = new Thickness(-_surface.Padding.Left, -_surface.Padding.Top, -_surface.Padding.Right, -_surface.Padding.Bottom);
            underlay.Clip = new RectangleGeometry(new Rect(0, 0, w - 2 * inset, h - 2 * inset), radius, radius);
            underlay.IsHitTestVisible = false;
            _surface.Child = new Grid { Children = { underlay, scroller } };
        }
        // Absolute placement is in screen DIPs; less the shadow's margin.
        _popup.HorizontalOffset = x - _surface.Margin.Left;
        _popup.VerticalOffset = y - _surface.Margin.Top;
        _popup.PlacementTarget = _bar;
        bool moving = _popup.IsOpen;
        _shownAt = DateTime.UtcNow;
        _open = (key, anchor);
        _popup.IsOpen = true;
        if (animate) Animate(moving);
        if (focus) Focus(window);
    }

    // It grows from the bar's side and fades in; one already open swaps its content with a short fade.
    private const double OpenVisual = 0.42, OpenBounce = 0.24, CloseVisual = 0.32, CloseBounce = 0.04, MorphVisual = 0.36, MorphBounce = 0.14;
    // Where the panel goes over an item: its top left on the screen and its size, in DIPs.
    private (double X, double Y, double W, double H) Placement(Window window, DockPanelAnchor anchor, (double W, double H) want)
    {
        var (_, bounds, _, scale) = WindowsHost.WindowScreen(window);
        // The screen and the bar in DIPs on the screen.
        double screenLeft = bounds.Left / scale, screenTop = bounds.Top / scale, screenW = bounds.Width / scale, screenH = bounds.Height / scale;
        var barAt = _bar.PointToScreen(new Point(0, 0));
        double barTop = barAt.Y / scale - screenTop, barBottom = barTop + _bar.ActualHeight;
        double band = _top ? barBottom : screenH - barTop;
        var (w, h) = DockReplacementPanels.Fit(want, DockReplacementPanels.Room((screenW, screenH), band));
        double anchorX = barAt.X / scale - screenLeft + anchor.X;
        double left = Math.Round(DockReplacementPanels.Left(anchorX, anchor.W, w, screenW));
        double top = Math.Round(DockReplacementPanels.Top(_top, band + DockReplacementPanels.Gap, h, screenH));
        return (screenLeft + left, screenTop + top, w, h);
    }

    // Another item's panel asked for while one is open, as Crest's morph: the open panel's content fades out, its empty box slides and
    // takes the new size, and the new content fades in there. The box moves inside a still window of its own (moving a visible popup
    // window shook): it takes over from the panel where the panel stands, and hands over to the new panel where it ends, each time
    // the two drawn alike in the same place.
    private readonly Func<bool> _glides;
    private bool _morphing;
    private static readonly TimeSpan ContentOut = TimeSpan.FromMilliseconds(90), ContentIn = TimeSpan.FromMilliseconds(120);

    private void Morph(Window window, string key, FrameworkElement from, DockPanelAnchor anchor, (double W, double H) want, FrameworkElement content, bool focus, FrameworkElement? underlay)
    {
        _morphing = true;
        // A close already begun by the press is called off.
        _surface.BeginAnimation(UIElement.OpacityProperty, null); _surface.Opacity = 1;
        _grow.BeginAnimation(ScaleTransform.ScaleXProperty, null); _grow.BeginAnimation(ScaleTransform.ScaleYProperty, null); _grow.ScaleX = _grow.ScaleY = 1;
        double m = _surface.Margin.Left;
        var start = (X: _popup.HorizontalOffset + m, Y: _popup.VerticalOffset + m, W: _surface.ActualWidth, H: _surface.ActualHeight);
        var end = Placement(window, anchor, want);
        var old = _surface.Child;
        var fade = new DoubleAnimation(0, ContentOut);
        fade.Completed += (_, _) => Slide(start, end, () =>
        {
            _morphing = false;
            Show(key, from, anchor, want, content, focus, animate: false, underlay);
            // Faded in as the box lands, not after it: the overlay goes on the next frame.
            content.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, ContentIn));
        }, null);
        if (old is null) Slide(start, end, () => { _morphing = false; Show(key, from, anchor, want, content, focus, animate: false, underlay); }, null);
        else old.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    // The empty box from start to end in a still window over both; land opens the panel at the end, after runs once the box is gone.
    private void Slide((double X, double Y, double W, double H) start, (double X, double Y, double W, double H) end, Action land, Action? after)
    {
        double m = _surface.Margin.Left;
        double left = Math.Min(start.X, end.X) - m, top = Math.Min(start.Y, end.Y) - m;
        var box = new Border
        {
            Background = _surface.Background, BorderBrush = _surface.BorderBrush, BorderThickness = _surface.BorderThickness,
            CornerRadius = _surface.CornerRadius, Effect = _surface.Effect?.Clone(),
        };
        var stage = new Canvas
        {
            Width = Math.Max(start.X + start.W, end.X + end.W) - left + m, Height = Math.Max(start.Y + start.H, end.Y + end.H) - top + m,
            Children = { box },
        };
        void Put((double X, double Y, double W, double H) at)
        {
            Canvas.SetLeft(box, at.X - left); Canvas.SetTop(box, at.Y - top);
            box.Width = at.W; box.Height = at.H;
        }
        Put(start);
        var still = new Popup { Child = stage, AllowsTransparency = true, StaysOpen = true, Placement = PlacementMode.Absolute, PopupAnimation = PopupAnimation.None,
            HorizontalOffset = left, VerticalOffset = top, PlacementTarget = _bar };
        still.IsOpen = true;
        DateTime began = DateTime.MinValue;
        int frames = 0;
        void Frame(object? sender, EventArgs e)
        {
            // The box is drawn over the panel first, then the panel goes under it.
            if (++frames == 2) { _popup.IsOpen = false; began = DateTime.UtcNow; return; }
            if (frames < 2) return;
            double t = (DateTime.UtcNow - began).TotalSeconds;
            double p = Math.Clamp(DockReplacementMotion.Spring(t, MorphVisual, MorphBounce), 0, 1);
            double L(double a, double b) => a + (b - a) * p;
            Put((L(start.X, end.X), L(start.Y, end.Y), L(start.W, end.W), L(start.H, end.H)));
            if (t < DockReplacementMotion.SpringTime(MorphVisual).TotalSeconds) return;
            CompositionTarget.Rendering -= Frame;
            Put(end);
            land();
            // The panel is drawn at the end under the box, then the box goes.
            int wait = 0;
            void Gone(object? s2, EventArgs e2)
            {
                if (++wait < 1) return;
                CompositionTarget.Rendering -= Gone;
                still.IsOpen = false;
                after?.Invoke();
            }
            CompositionTarget.Rendering += Gone;
        }
        CompositionTarget.Rendering += Frame;
    }

    private void Animate(bool moving)
    {
        if (DockReplacementBar.ReducedMotion) { _surface.BeginAnimation(UIElement.OpacityProperty, null); _surface.Opacity = 1; return; }
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var time = new Duration(DockReplacementPanels.Open);
        // A switch from another panel springs in as Crest's morph (0.36 s, bounce 0.14); an opening fades in quickly.
        _surface.BeginAnimation(UIElement.OpacityProperty, moving
            ? new DoubleAnimation(0.6, 1, new Duration(DockReplacementMotion.SpringTime(MorphVisual))) { EasingFunction = new DockReplacementBar.SpringEase(MorphVisual, MorphBounce) }
            : new DoubleAnimation(0, 1, time) { EasingFunction = ease });
        if (moving)
        {
            // Caught while closing, it grows back to its size.
            _grow.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(1, time) { EasingFunction = ease });
            _grow.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(1, time) { EasingFunction = ease });
            return;
        }
        // The growth springs, as Crest's springs.open (0.42 s, bounce 0.24); the fade stays short.
        var spring = new DockReplacementBar.SpringEase(OpenVisual, OpenBounce);
        var springTime = new Duration(DockReplacementMotion.SpringTime(OpenVisual));
        _grow.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, 1, springTime) { EasingFunction = spring });
        _grow.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, 1, springTime) { EasingFunction = spring });
        _nudge.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(_top ? -DockReplacementPanels.Nudge : DockReplacementPanels.Nudge, 0, springTime) { EasingFunction = spring });
    }

    // The keyboard goes into the panel (Win+B, Enter on an item): its first control that takes it.
    private void Focus(Window window)
    {
        window.Activate();
        _surface.Dispatcher.BeginInvoke(() => _surface.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)),
            System.Windows.Threading.DispatcherPriority.Input);
    }
}
