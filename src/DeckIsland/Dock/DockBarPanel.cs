using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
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
    // The press on the item it was open over closes it first (StaysOpen), before that item's click: the click must not open it again.
    private (string Key, DockPanelAnchor Anchor, DateTime At)? _justClosed;
    private static readonly TimeSpan ClickAfterClose = TimeSpan.FromMilliseconds(400);

    public bool IsOpen => _popup.IsOpen;
    public event Action? Closed;

    // The panel is the bar's own colour (black on the Island background, as Crest's), so the two read as one surface.
    public DockBarPanel(FrameworkElement bar, bool top, bool highContrast, Color tint, Action? keysBack = null)
    {
        _bar = bar; _top = top; _highContrast = highContrast; _keysBack = keysBack;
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
            Child = _surface, AllowsTransparency = true, StaysOpen = false, Placement = PlacementMode.Absolute, PopupAnimation = PopupAnimation.None,
        };
        _popup.Closed += (_, _) =>
        {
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
    public void Toggle(string key, FrameworkElement from, (double W, double H) size, Func<FrameworkElement> content, bool focus = false)
    {
        var anchor = Anchor(from);
        if (DockReplacementPanels.Closes(_open, key, anchor)) { Close(); return; }
        if (_justClosed is { } c && DateTime.UtcNow - c.At < ClickAfterClose && DockReplacementPanels.Closes((c.Key, c.Anchor), key, anchor)) { _justClosed = null; return; }
        Show(key, from, anchor, size, content(), focus);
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
        var fade = new DoubleAnimation(0, DockReplacementPanels.Close);
        fade.Completed += (_, _) => { if (_surface.Opacity == 0) _popup.IsOpen = false; };
        _surface.BeginAnimation(UIElement.OpacityProperty, fade);
    }

    // The item's span along the bar, in the bar's DIPs.
    private DockPanelAnchor Anchor(FrameworkElement from) =>
        from.IsLoaded ? new(from.TranslatePoint(new Point(0, 0), _bar).X, from.ActualWidth) : new(0, 0);

    private void Show(string key, FrameworkElement from, DockPanelAnchor anchor, (double W, double H) want, FrameworkElement content, bool focus, bool animate = true)
    {
        if (Window.GetWindow(_bar) is not { } window) return;
        _from = from;
        // The AI usage and Now Playing panels are solid; the others keep the bar's slight see-through.
        if (!_highContrast && _surface.Background is SolidColorBrush tint)
            _surface.Background = new SolidColorBrush(Color.FromArgb(key is "usage" or "nowplaying" or "hardware" ? (byte)0xFF : (byte)0xF2, tint.Color.R, tint.Color.G, tint.Color.B));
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

        _surface.Width = w; _surface.Height = h;
        _surface.Child = new ScrollViewer
        {
            Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
        };
        // Absolute placement is in screen DIPs; less the shadow's margin.
        _popup.HorizontalOffset = screenLeft + left - _surface.Margin.Left;
        _popup.VerticalOffset = screenTop + top - _surface.Margin.Top;
        _popup.PlacementTarget = _bar;
        bool moving = _popup.IsOpen;
        _open = (key, anchor);
        _popup.IsOpen = true;
        if (animate) Animate(moving);
        if (focus) Focus(window);
    }

    // It grows from the bar's side and fades in; one already open swaps its content with a short fade.
    private void Animate(bool moving)
    {
        if (DockReplacementBar.ReducedMotion) { _surface.BeginAnimation(UIElement.OpacityProperty, null); _surface.Opacity = 1; return; }
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
        var time = new Duration(DockReplacementPanels.Open);
        _surface.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(moving ? 0.6 : 0, 1, time) { EasingFunction = ease });
        if (moving) return;
        _grow.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, 1, time) { EasingFunction = ease });
        _grow.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, 1, time) { EasingFunction = ease });
        _nudge.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(_top ? -DockReplacementPanels.Nudge : DockReplacementPanels.Nudge, 0, time) { EasingFunction = ease });
    }

    // The keyboard goes into the panel (Win+B, Enter on an item): its first control that takes it.
    private void Focus(Window window)
    {
        window.Activate();
        _surface.Dispatcher.BeginInvoke(() => _surface.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)),
            System.Windows.Threading.DispatcherPriority.Input);
    }
}
