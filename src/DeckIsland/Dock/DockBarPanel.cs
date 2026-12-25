using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using DeckIsland.Core;
using DeckIsland.Native;

namespace DeckIsland;

// The bar's floating panel (Step 18), after Crest's BarPanel: one per bar, centred over the item that opened it, Gap past the bar,
// kept Edge inside the screen and lowered to the room there (its content scrolls past that). It grows from the bar's side, fades out,
// and closes on a click elsewhere, on Esc (the keyboard going back to the app it came from), and when the bar is drawn again. A click on
// the item it is open over closes it; on another item, that item's content takes its place at once.
internal sealed partial class DockBarPanel
{
    private readonly FrameworkElement _bar;
    private readonly bool _top, _highContrast;
    private readonly double _opacity;
    private readonly Action? _keysBack;
    private readonly Popup _popup;
    private readonly Border _surface;
    private readonly ScaleTransform _grow = new();
    private readonly TranslateTransform _nudge = new();
    private (string Key, DockPanelAnchor Anchor)? _open;
    private FrameworkElement? _from;
    // The fade of a close under way. Only this one may close the popup when it ends: WPF also ends a fade that was replaced.
    private DoubleAnimation? _closing;
    // Clicks during a glide wait for it to land: what they add up to (null: closed), and how to show it.
    private (string Key, DockPanelAnchor Anchor)? _wanted;
    private Action? _next;

    // StaysOpen lets go of the mouse when something inside the panel captures it (the player's bars, its menu), and a click elsewhere then
    // no longer closes it: while it is open a press outside it is watched for here. A press on one of this app's other windows (a menu
    // of the panel, not Settings) does not count; a press on the bar does, and its item's own click then opens or closes as usual.
    private readonly DispatcherTimer _outside = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(40) };
    private bool _wasDown;
    // A press that opened (or switched to) the panel can be noticed by the watcher only after its click: it must not close what it opened.
    private DateTime _shownAt;
    private readonly DispatcherTimer _deferredClose = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
    [StructLayout(LayoutKind.Sequential)] private struct Pt { public int X, Y; }
    [DllImport("user32")] private static extern short GetAsyncKeyState(int key);
    [DllImport("user32")] private static extern bool GetCursorPos(out Pt point);
    [DllImport("user32")] private static extern nint WindowFromPoint(Pt point);
    [DllImport("user32")] private static extern nint GetAncestor(nint window, uint flags);
    [DllImport("user32")] private static extern uint GetWindowThreadProcessId(nint window, out uint process);

    private static bool ButtonDown => (GetAsyncKeyState(0x01) & 0x8000) != 0 || (GetAsyncKeyState(0x02) & 0x8000) != 0;

    private void WatchOutside(object? sender, EventArgs e)
    {
        // Esc during a drag: the panel seldom has the keyboard then (if it does, its own key handler sees it).
        if (_stopDrag is not null && !_surface.IsKeyboardFocusWithin && (GetAsyncKeyState(0x1B) & 0x8000) != 0) _stopDrag(false);
        bool down = ButtonDown;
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
        // Settings is a window of this app too, but a press on it is a press elsewhere.
        if (process == Environment.ProcessId && under != bar && System.Windows.Interop.HwndSource.FromHwnd(under)?.RootVisual is not SettingsWindow) return;
        // A press on the bar may be on another item with a panel: its click switches panels, so the close waits for it.
        if (under == bar) { _deferredClose.Stop(); _deferredClose.Start(); return; }
        Close();
    }

    public bool IsOpen => _popup.IsOpen;
    public event Action? Closed;

    // The panel is the bar's own colour (black on the Island background, as Crest's), so the two read as one surface.
    public DockBarPanel(FrameworkElement bar, bool top, bool highContrast, Color tint, double opacity, Action? keysBack = null, Func<bool>? glides = null)
    {
        _bar = bar; _top = top; _highContrast = highContrast; _opacity = highContrast ? 1 : opacity; _keysBack = keysBack; _glides = glides ?? (() => true);
        _surface = new Border
        {
            // Never quite 0: a click on a fully clear pixel would go to the window behind.
            Background = highContrast ? SystemColors.WindowBrush : new SolidColorBrush(Color.FromArgb((byte)Math.Max(1, Math.Round(255 * opacity)), tint.R, tint.G, tint.B)),
            BorderBrush = highContrast ? SystemColors.WindowTextBrush : new SolidColorBrush(tint.R + tint.G + tint.B > 382 ? Color.FromArgb(0x26, 0, 0, 0) : Color.FromArgb(0x33, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(DockReplacementPanels.Radius),
            Padding = new Thickness(DockReplacementPanels.Pad),
            // Room for the shadow round it. Seen through the surface it would only darken the page, so a see-through one has none.
            Margin = new Thickness(16),
            Effect = highContrast || opacity < 1 ? null : new DropShadowEffect { BlurRadius = 24, ShadowDepth = 4, Direction = 270, Opacity = 0.35 },
            RenderTransformOrigin = new Point(0.5, top ? 0 : 1),
            RenderTransform = new TransformGroup { Children = { _grow, _nudge } },
        };
        _stand.Children.Add(_surface); _room.Children.Add(_stand);
        _popup = new Popup
        {
            // Not closed by WPF at a press outside (it would vanish at once): WatchOutside closes it with its spring instead, and a press
            // on another item finds it still open, so the panel switches.
            // In a holder: WPF places a popup by its child without the child's margin, and an edge drag moves the panel inside the window.
            Child = _room, AllowsTransparency = true, StaysOpen = true, Placement = PlacementMode.Absolute, PopupAnimation = PopupAnimation.None,
            // Without it WPF reads the offsets at the main screen's scale: a panel on a screen scaled differently lands elsewhere.
            PlacementTarget = bar,
        };
        _outside.Tick += WatchOutside;
        // Not before the press is over and its click handled (the timer runs after input), nor in the middle of a glide.
        _deferredClose.Tick += (_, _) => { if (ButtonDown || _cancelMorph is not null) return; _deferredClose.Stop(); Close(); };
        _popup.Opened += (_, _) => { _wasDown = true; _outside.Start(); };
        _popup.Closed += (_, _) =>
        {
            _cancelMorph?.Invoke();
            _stopDrag?.Invoke(false);
            _outside.Stop();
            _deferredClose.Stop();
            _closing = null;
            _open = null;
            Closed?.Invoke();
        };
        _surface.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            if (_stopDrag is not null) { _stopDrag(false); e.Handled = true; return; }
            Close();
            _keysBack?.Invoke();
            e.Handled = true;
        };
    }

    /// <summary>Opens <paramref name="content"/> (<paramref name="size"/>: what it wants, DIPs) over <paramref name="from"/>; a second click there closes it.</summary>
    /// <param name="underlay">Drawn behind the content over the whole surface, clipped to its rounded outline (the music card's cover colours).</param>
    /// <param name="opened">Run once it shows, after any glide there; not when the click closes it.</param>
    public void Toggle(string key, FrameworkElement from, (double W, double H) size, Func<FrameworkElement> content, bool focus = false, FrameworkElement? underlay = null, Action? opened = null)
    {
        // The press on this item armed WatchOutside's close; the click decides instead.
        _deferredClose.Stop();
        var anchor = Anchor(from);
        if (_cancelMorph is not null)
        {
            _wanted = DockReplacementPanels.AfterClick(_wanted, key, anchor);
            _next = () => Open(key, from, anchor, size, content, focus, underlay, opened);
            return;
        }
        if (_closing is null && DockReplacementPanels.Closes(_open, key, anchor)) { Close(); return; }
        Open(key, from, anchor, size, content, focus, underlay, opened);
    }

    // Opens over `from`, or switches there from the item it is open over.
    private void Open(string key, FrameworkElement from, DockPanelAnchor anchor, (double W, double H) size, Func<FrameworkElement> content, bool focus, FrameworkElement? underlay, Action? opened)
    {
        if (Window.GetWindow(_bar) is not { } window) return;
        if (_popup.IsOpen)
        {
            if (_closing is null && _glides() && !DockReplacementBar.ReducedMotion && _surface.ActualWidth > 0)
            {
                Morph(window, key, from, anchor, size, content(), focus, underlay, opened);
                return;
            }
            // Without the animation, or already fading out: the open panel goes at once and the new one opens as from closed.
            _popup.IsOpen = false;
        }
        Show(key, from, anchor, size, content(), focus, underlay: underlay);
        opened?.Invoke();
    }

    // The glide has landed: what was clicked meanwhile, unless it is what shows now.
    private void AfterGlide()
    {
        if (_next is not { } next) return;
        _next = null;
        if (_wanted is not { } wanted) Close();
        else if (!DockReplacementPanels.Closes(_open, wanted.Key, wanted.Anchor)) next();
    }

    /// <summary>The press on the bar was a drag, not a click on it: the panel stays.</summary>
    public void KeepOpen() => _deferredClose.Stop();

    /// <summary>The open panel shows <paramref name="content"/> at <paramref name="size"/> instead, over the same item (a Quick Settings page).</summary>
    /// <param name="quiet">Without the fade: the same view with new values.</param>
    public void Swap((double W, double H) size, FrameworkElement content, bool quiet = false)
    {
        if (_stopDrag is not null || _cancelMorph is not null || _closing is not null || _open is not { } open || _from is null || !_popup.IsOpen) return;
        Show(open.Key, _from, open.Anchor, size, content, focus: false, animate: !quiet);
    }

    /// <summary>The key of what the panel shows, or null when closed.</summary>
    public string? OpenKey => _popup.IsOpen ? _open?.Key : null;

    public void CloseNow() => _popup.IsOpen = false;

    public void Close()
    {
        if (!_popup.IsOpen || _closing is not null) return;
        _stopDrag?.Invoke(false);
        _cancelMorph?.Invoke();
        if (DockReplacementBar.ReducedMotion) { _popup.IsOpen = false; return; }
        // As Crest's close (springs.close, 0.32 s, almost no bounce): it fades and shrinks back toward the bar.
        var time = new Duration(DockReplacementMotion.SpringTime(CloseVisual));
        var spring = new DockReplacementBar.SpringEase(CloseVisual, CloseBounce);
        var fade = new DoubleAnimation(0, time) { EasingFunction = spring };
        _closing = fade;
        fade.Completed += (_, _) => { if (_closing == fade) _popup.IsOpen = false; };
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
        _from = from;
        double text = TextFactor(window, want.W);
        var (x, y, w, h) = Placement(window, anchor, Outer(want, text));
        _surface.Width = w; _surface.Height = h; _surface.Padding = new Thickness(DockReplacementPanels.Pad * text);
        UI.Scale(content, text);
        var scroller = new ScrollViewer
        {
            Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
        };
        if (_resizable.TryGetValue(key, out var resize)) _surface.Child = WithGrips(key, resize, scroller, content);
        else if (underlay is null) _surface.Child = scroller;
        else
        {
            // Out to the border's inside edge, past the padding, and cut to the surface's rounded corners.
            double inset = _surface.BorderThickness.Left, radius = Math.Max(0, DockReplacementPanels.Radius - inset);
            underlay.Margin = new Thickness(-_surface.Padding.Left, -_surface.Padding.Top, -_surface.Padding.Right, -_surface.Padding.Bottom);
            underlay.Clip = new RectangleGeometry(new Rect(0, 0, w - 2 * inset, h - 2 * inset), radius, radius);
            underlay.IsHitTestVisible = false;
            underlay.Opacity *= _opacity;
            _surface.Child = new Grid { Children = { underlay, scroller } };
        }
        // Absolute placement is in screen DIPs.
        if (resize is null)
        {
            _room.Width = _room.Height = double.NaN; _stand.Margin = default;
            (_popup.HorizontalOffset, _popup.VerticalOffset) = (x - Aside - _surface.Margin.Left, y - Aside - _surface.Margin.Top);
        }
        else
        {
            var most = MostRoom(window, anchor);
            (_room.Width, _room.Height) = (most.Width, most.Height);
            Stand(window, anchor, (w, h), most);
            (_popup.HorizontalOffset, _popup.VerticalOffset) = (most.X, most.Y);
        }
        _popup.PlacementTarget = _bar;
        bool moving = _popup.IsOpen;
        _shownAt = DateTime.UtcNow;
        _open = (key, anchor);
        _popup.IsOpen = true;
        if (animate) Animate(moving);
        if (focus) Focus(window);
    }

    // It grows from the bar's side and fades in; one already open swaps its content with a short fade.
    internal const double OpenVisual = 0.42;
    private const double OpenBounce = 0.24, CloseVisual = 0.32, CloseBounce = 0.04, MorphVisual = 0.30, MorphBounce = 0.14;
    // Where the panel goes over an item: its top left on the screen and its size, in DIPs.
    // Panels stand this much further left and up than Placement says.
    private const double Aside = 16;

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

    // Windows' text size (TextScale): the page is drawn larger inside, as far as its width fits the screen. Sizes asked for and kept are
    // before it; the border stays as thin as it is.
    private double Rim => _surface.BorderThickness.Left + _surface.BorderThickness.Right;
    private double TextFactor(Window window, double width) =>
        TextScale.Factor == 1 ? 1 : TextScales.Within(TextScale.Factor, width - Rim, Placement(window, new(0, 0), (double.MaxValue, double.MaxValue)).W - Rim);
    private (double W, double H) Outer((double W, double H) size, double text) => ((size.W - Rim) * text + Rim, (size.H - Rim) * text + Rim);
    private (double W, double H) Inner((double W, double H) size, double text) => ((size.W - Rim) / text + Rim, (size.H - Rim) / text + Rim);

    // Another item's panel asked for while one is open, as Crest's morph: a box slides and takes the new size, its corners and border kept
    // as they are, and in it a picture of the open panel gives way to one of the new, each at its own size and still at the bar's side. The box moves inside a still window of its own (moving a visible popup
    // window shook): it takes over from the panel where the panel stands, and hands over to the new panel where it ends, each time
    // the two drawn alike in the same place.
    private readonly Func<bool> _glides;
    private Action? _cancelMorph;
    private static readonly TimeSpan ContentOut = TimeSpan.FromMilliseconds(80), ContentWait = TimeSpan.FromMilliseconds(60), ContentIn = TimeSpan.FromMilliseconds(120);

    private void Morph(Window window, string key, FrameworkElement from, DockPanelAnchor anchor, (double W, double H) want, FrameworkElement content, bool focus, FrameworkElement? underlay, Action? opened)
    {
        _wanted = (key, anchor);
        // An opening still springing in ends where it was going.
        _surface.BeginAnimation(UIElement.OpacityProperty, null); _surface.Opacity = 1;
        _grow.BeginAnimation(ScaleTransform.ScaleXProperty, null); _grow.BeginAnimation(ScaleTransform.ScaleYProperty, null); _grow.ScaleX = _grow.ScaleY = 1;
        _nudge.BeginAnimation(TranslateTransform.YProperty, null);
        double scale = VisualTreeHelper.GetDpi(_surface).DpiScaleX;
        var origin = _surface.PointToScreen(new Point());
        var start = (X: origin.X / scale, Y: origin.Y / scale, W: _surface.ActualWidth, H: _surface.ActualHeight);
        var end = Placement(window, anchor, Outer(want, TextFactor(window, want.W)));
        Slide(start, end, () =>
        {
            _open = null;
            Closed?.Invoke();
            if (_popup.IsOpen) Show(key, from, anchor, want, content, focus: false, animate: false, underlay);
        }, () => { if (focus) Focus(window); opened?.Invoke(); });
    }

    private void Slide((double X, double Y, double W, double H) start, (double X, double Y, double W, double H) end, Action prepare, Action focus)
    {
        double m = _surface.Margin.Left;
        double scale = VisualTreeHelper.GetDpi(_surface).DpiScaleX;
        double left = Math.Min(start.X, end.X) - m, top = Math.Min(start.Y, end.Y) - m;
        var move = new TranslateTransform();
        var box = new Border
        {
            RenderTransform = move, Background = _surface.Background, BorderBrush = _surface.BorderBrush, BorderThickness = _surface.BorderThickness, CornerRadius = _surface.CornerRadius,
        };
        // What the open panel shows, over the box in its place: nothing changes on screen until it moves.
        var (fill, line, effect) = (_surface.Background, _surface.BorderBrush, _surface.Effect);
        (_surface.Background, _surface.BorderBrush, _surface.Effect) = (null, null, null);
        _surface.UpdateLayout();
        var old = Picture(_surface, start.W + 2 * m, start.H + 2 * m);
        (_surface.Background, _surface.BorderBrush, _surface.Effect) = (fill, line, effect);
        Image? fresh = null;
        Image Picture(Visual of, double w, double h)
        {
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(w * scale), (int)Math.Ceiling(h * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bitmap.Render(of);
            bitmap.Freeze();
            return new Image { Source = bitmap, Width = bitmap.Width, Height = bitmap.Height };
        }
        // The panel and the box are two windows, and Windows may show a change to one a frame before the other: a plain swap can leave a
        // frame with neither. So a see-through background goes over in steps, the two together always as dense as one; a solid one simply
        // lies on both for a frame. The content and border cross over with it: drawn twice, they would flash brighter.
        bool solid = _opacity >= 1;
        int steps = solid ? 0 : 3;
        Canvas? pages = null;
        void HandOver(Border to, Border from, int step)
        {
            double t = (double)step / steps;
            to.Background = Dimmed(t);
            from.Background = Dimmed(step == steps ? 0 : (1 - t) / (1 - t * _opacity));
            Share(to == box ? t : 1 - t);
        }
        Brush Dimmed(double by) => Faded(fill, by);
        static Brush Faded(Brush of, double by) { var brush = of.CloneCurrentValue(); brush.Opacity = by; brush.Freeze(); return brush; }
        // How much of the content and border the box shows; the panel shows the rest.
        void Share(double boxed)
        {
            pages!.Opacity = boxed;
            box.BorderBrush = Faded(line, boxed);
            _surface.BorderBrush = boxed == 0 ? line : Faded(line, 1 - boxed);
            if (_surface.Child is { } shown) shown.Opacity = 1 - boxed;
        }
        var outline = new RectangleGeometry { RadiusX = DockReplacementPanels.Radius, RadiusY = DockReplacementPanels.Radius };
        pages = new Canvas { IsHitTestVisible = false, RenderTransform = move, Clip = outline, Children = { old } };
        var stage = new Canvas
        {
            Width = Math.Max(start.X + start.W, end.X + end.W) - left + m, Height = Math.Max(start.Y + start.H, end.Y + end.H) - top + m,
            Children = { box, pages },
        };
        // On whole pixels edge by edge, so the side at the bar stands still.
        double Snap(double v) => Math.Round(v * scale) / scale;
        void Put(double t)
        {
            double Between(double a, double b) => a + (b - a) * t;
            double l = Snap(Between(start.X, end.X) - left), u = Snap(Between(start.Y, end.Y) - top);
            double w = Snap(Between(start.X + start.W, end.X + end.W) - left) - l, h = Snap(Between(start.Y + start.H, end.Y + end.H) - top) - u;
            (move.X, move.Y, box.Width, box.Height) = (l, u, w, h);
            outline.Rect = new Rect(0, 0, w, h);
            Lay(old, start.W, start.H, m);
            if (fresh is not null) Lay(fresh, end.W, end.H, 0);
            void Lay(Image page, double pageW, double pageH, double margin)
            {
                Canvas.SetLeft(page, Snap((w - pageW) / 2) - margin);
                Canvas.SetTop(page, (_top ? 0 : Snap(h - pageH)) - margin);
            }
        }
        Put(0);
        var still = new Popup { Child = stage, AllowsTransparency = true, StaysOpen = true, Placement = PlacementMode.Absolute, PopupAnimation = PopupAnimation.None,
            HorizontalOffset = left, VerticalOffset = top, PlacementTarget = _bar };
        stage.Opacity = 0;
        still.IsOpen = true;
        var duration = TimeSpan.FromMilliseconds(200);
        // Keep the middle of a long glide from moving much faster than its ends.
        var curve = new KeySpline(0.15, 0.12, 0.85, 0.88);
        TimeSpan began = default;
        TimeSpan? previous = null;
        int setupFrames = 0, landedFrames = 0;
        bool measured = false;
        bool landed = false;
        void Stop()
        {
            CompositionTarget.Rendering -= Frame;
            still.IsOpen = false;
            Share(0);
            _surface.Opacity = 1;
            _surface.Background = fill;
            _cancelMorph = null;
            _next = null;
        }
        void Frame(object? sender, EventArgs e)
        {
            var now = ((RenderingEventArgs)e).RenderingTime;
            if (previous == now) return;
            if (landed)
            {
                previous = now;
                if (++landedFrames <= steps) { HandOver(_surface, box, landedFrames); return; }
                _surface.Background = fill;
                if (!solid) Share(0);
                CompositionTarget.Rendering -= Frame;
                still.IsOpen = false;
                _cancelMorph = null;
                focus();
                AfterGlide();
                return;
            }
            if (setupFrames < steps + 4)
            {
                previous = now;
                setupFrames++;
                if (setupFrames == 1)
                {
                    var stageOrigin = stage.PointToScreen(new Point());
                    (left, top) = (stageOrigin.X / scale, stageOrigin.Y / scale);
                    Put(0);
                }
                else if (setupFrames == 2)
                {
                    if (!solid) { box.Background = Dimmed(0); Share(0); }
                    stage.Opacity = 1;
                }
                else if (setupFrames <= steps + 2) HandOver(box, _surface, setupFrames - 2);
                else if (setupFrames == steps + 3) _surface.Opacity = 0;
                else prepare();
                return;
            }
            previous = now;
            if (!measured)
            {
                var destination = _surface.PointToScreen(new Point());
                end = (destination.X / scale, destination.Y / scale, _surface.ActualWidth, _surface.ActualHeight);
                if (_surface.Child is FrameworkElement { ActualWidth: > 0, ActualHeight: > 0 } child)
                {
                    // A picture keeps its element's place in its parent, so it is taken at the whole panel's size.
                    fresh = Picture(child, end.W, end.H);
                    fresh.Opacity = 0;
                    pages.Children.Add(fresh);
                }
                began = now;
                measured = true;
            }
            var elapsed = now - began;
            Put(elapsed < duration ? curve.GetSplineProgress(elapsed / duration) : 1);
            old.Opacity = Math.Clamp(1 - elapsed / ContentOut, 0, 1);
            if (fresh is not null) fresh.Opacity = Math.Clamp((elapsed - ContentWait) / ContentIn, 0, 1);
            if (elapsed < duration) return;
            if (!solid) { _surface.Background = Dimmed(0); Share(1); }
            _surface.Opacity = 1;
            landed = true;
        }
        _cancelMorph = Stop;
        CompositionTarget.Rendering += Frame;
    }

    private void Animate(bool moving)
    {
        if (DockReplacementBar.ReducedMotion) { _surface.BeginAnimation(UIElement.OpacityProperty, null); _surface.Opacity = 1; return; }
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var time = new Duration(DockReplacementPanels.Open);
        // A switch from another panel springs in with the panel switch timing; an opening fades in quickly.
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
