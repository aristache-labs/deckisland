using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using DeckIsland.Core;

namespace DeckIsland;

// The bar's motion (Step 17), after Crest's: the app icons near the pointer grow as a dock's (Magnification), apps slide from their old
// places to their new ones when the bar is drawn again, and a pinned app held still over another for half a second makes a folder of
// the two when dropped. None of it plays with Windows' animations turned off (reduced motion).
internal sealed partial class DockReplacementBar
{
    private static readonly Duration Settle = new(TimeSpan.FromMilliseconds(180));

    /// <summary>Crest's springs as a WPF easing: run it over <see cref="DockReplacementMotion.SpringTime"/> of the same visual duration.</summary>
    internal sealed class SpringEase(double visual, double bounce) : IEasingFunction
    {
        private readonly double _length = DockReplacementMotion.SpringTime(visual).TotalSeconds;
        public double Ease(double t) => t >= 1 ? 1 : DockReplacementMotion.Spring(t * _length, visual, bounce);
    }

    // Crest's springs.snappy, which its icons follow the pointer with.
    private const double SnappyVisual = 0.24, SnappyBounce = 0.12;

    private IReadOnlyDictionary<string, double>? _wasAt;
    private readonly DispatcherTimer _rest = new() { Interval = DockReplacementMotion.FolderRest };
    private string? _over, _folderTarget;

    public event Action<DockApp, DockApp>? AppFolded;

    public static bool ReducedMotion => !SystemParameters.ClientAreaAnimation;

    // A flip card whose digit changed turns down onto the new one, folding from its seam.
    private static void Turn(FrameworkElement card)
    {
        if (ReducedMotion) return;
        var fold = new ScaleTransform(1, 0);
        card.RenderTransformOrigin = new Point(0.5, 0.5);
        card.RenderTransform = fold;
        fold.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(320)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
    }

    private static IEasingFunction Settled => new CubicEase { EasingMode = EasingMode.EaseOut };

    // The play key's glyph springs in when it swaps between play and pause.
    private static void Spring(FrameworkElement glyph)
    {
        if (ReducedMotion) return;
        var grow = new ScaleTransform(0.6, 0.6);
        glyph.RenderTransformOrigin = new Point(0.5, 0.5);
        glyph.RenderTransform = grow;
        var spring = new DoubleAnimation(0.6, 1, TimeSpan.FromMilliseconds(380)) { EasingFunction = DockReplacementMotion.Bounces ? new ElasticEase { Oscillations = 1, Springiness = 6, EasingMode = EasingMode.EaseOut } : Settled };
        grow.BeginAnimation(ScaleTransform.ScaleXProperty, spring);
        grow.BeginAnimation(ScaleTransform.ScaleYProperty, spring);
    }

    private static Button? ButtonOf(FrameworkElement element) => element as Button ?? (element as Panel)?.Children.OfType<Button>().FirstOrDefault()
        ?? ((element as Border)?.Child as Button);

    // Each app button's left edge on the bar, by key, for the next bar to slide from.
    public IReadOnlyDictionary<string, double> AppPositions() => (_appsRow?.Children.OfType<FrameworkElement>() ?? [])
        .Select(e => (Key: (ButtonOf(e)?.Tag as DockApp)?.Key, X: e.IsLoaded ? e.TranslatePoint(new Point(0, 0), _desktop).X : double.NaN))
        .Where(x => x.Key is not null && !double.IsNaN(x.X)).GroupBy(x => x.Key!).ToDictionary(g => g.Key, g => g.First().X);

    // The apps slide from where the last bar had them, once this one is laid out.
    public void SlideFrom(IReadOnlyDictionary<string, double> was)
    {
        if (ReducedMotion || was.Count == 0) return;
        _wasAt = was;
        LayoutUpdated += Slide;
    }

    private void Slide(object? sender, EventArgs e)
    {
        if (_wasAt is not { } was || _appsRow is null || !_appsRow.IsLoaded) return;
        LayoutUpdated -= Slide;
        _wasAt = null;
        foreach (var element in _appsRow.Children.OfType<FrameworkElement>())
        {
            if (ButtonOf(element)?.Tag is not DockApp app || !was.TryGetValue(app.Key, out var from)) continue;
            double by = from - element.TranslatePoint(new Point(0, 0), _desktop).X;
            if (Math.Abs(by) < 1) continue;
            var move = new TranslateTransform(by, 0);
            element.RenderTransform = move;
            // Crest's apps spring to their places (springs.snappy).
            move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(0, new Duration(DockReplacementMotion.SpringTime(SnappyVisual))) { EasingFunction = new SpringEase(SnappyVisual, SnappyBounce) });
        }
    }

    // Magnification over the apps row: each icon by its distance from the pointer, grown from the bar's edge. Each size follows its
    // target through a spring that keeps its speed (Crest's springs.snappy), stepped on the screen's frames only while one moves.
    private void Magnify(StackPanel apps, double pitch)
    {
        if (!_settings.Magnification || ReducedMotion) return;
        double origin = _settings.Edge == DockEdge.Top ? 0 : 1;
        var (visual, bounce) = DockReplacementMotion.MagnifySpring(_settings.MagnifyFeel);
        int size = _settings.MagnifySize, reach = _settings.MagnifyReach;
        var springs = new Dictionary<FrameworkElement, (double X, double V, double Target)>();
        TimeSpan last = TimeSpan.Zero;
        bool running = false;
        IEnumerable<FrameworkElement> Faces() => apps.Children.OfType<FrameworkElement>().Select(e => ButtonOf(e)?.Content as FrameworkElement).OfType<FrameworkElement>();
        void Frame(object? sender, EventArgs e)
        {
            var now = ((RenderingEventArgs)e).RenderingTime;
            if (now == last) return;
            double dt = last == TimeSpan.Zero ? 1 / 60.0 : (now - last).TotalSeconds;
            last = now;
            bool rest = true;
            foreach (var face in springs.Keys.ToList())
            {
                var (x, v, target) = springs[face];
                rest &= DockReplacementMotion.SpringStep(ref x, ref v, target, dt, visual, bounce);
                springs[face] = (x, v, target);
                var grow = FaceMotion(face).Grow;
                grow.ScaleX = grow.ScaleY = x;
            }
            if (rest || !apps.IsLoaded) { CompositionTarget.Rendering -= Frame; running = false; }
        }
        void Aim(FrameworkElement face, double target)
        {
            var grow = FaceMotion(face).Grow;
            if (!springs.TryGetValue(face, out var state))
            {
                grow.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                grow.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                state = (grow.ScaleX, 0, target);
            }
            springs[face] = (state.X, state.V, target);
            if (running) return;
            running = true; last = TimeSpan.Zero;
            CompositionTarget.Rendering += Frame;
        }
        apps.MouseMove += (_, e) =>
        {
            if (_appDragging) return;
            foreach (var face in Faces())
            {
                double center = face.TranslatePoint(new Point(face.ActualWidth / 2, 0), apps).X;
                face.RenderTransformOrigin = new Point(0.5, origin);
                Aim(face, DockReplacementMotion.Scale(e.GetPosition(apps).X - center, pitch, size, reach));
            }
        };
        apps.MouseLeave += (_, _) => { foreach (var face in Faces()) Aim(face, 1); };
        apps.Unloaded += (_, _) => { CompositionTarget.Rendering -= Frame; running = false; };
    }

    // An app icon's own moves, one group so they add up: the press shrink, the lift and magnification's growth.
    private static (ScaleTransform Press, TranslateTransform Lift, ScaleTransform Grow) FaceMotion(FrameworkElement face)
    {
        if (face.RenderTransform is TransformGroup { Children: [ScaleTransform press, TranslateTransform lift, ScaleTransform grow] }) return (press, lift, grow);
        var parts = (new ScaleTransform(), new TranslateTransform(), new ScaleTransform());
        face.RenderTransform = new TransformGroup { Children = { parts.Item1, parts.Item2, parts.Item3 } };
        return parts;
    }

    // As Crest's: a pressed icon shrinks to 94 % in 140 ms; with Magnification off, the icon under the pointer lifts 2 px off the edge.
    private void PressAndLift(StackPanel apps)
    {
        if (ReducedMotion) return;
        double lift = _settings.Edge == DockEdge.Top ? 2 : -2;
        foreach (var button in apps.Children.OfType<FrameworkElement>().Select(ButtonOf).OfType<Button>())
        {
            if (button.Content is not FrameworkElement face) continue;
            var (press, up, _) = FaceMotion(face);
            void Press(double to) { Ease(press, ScaleTransform.ScaleXProperty, to, 140); Ease(press, ScaleTransform.ScaleYProperty, to, 140); }
            button.PreviewMouseLeftButtonDown += (_, _) => Press(0.94);
            button.PreviewMouseLeftButtonUp += (_, _) => Press(1);
            button.MouseLeave += (_, _) => Press(1);
            if (_settings.Magnification) continue;
            button.MouseEnter += (_, _) => Ease(up, TranslateTransform.YProperty, lift, 260);
            button.MouseLeave += (_, _) => Ease(up, TranslateTransform.YProperty, 0, 260);
        }

        static void Ease(Animatable target, DependencyProperty property, double to, int ms) =>
            target.BeginAnimation(property, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = DockReplacementMotion.Bounces ? new BackEase { Amplitude = 0.3, EasingMode = EasingMode.EaseOut } : Settled });
    }

    // While a pinned app is dragged: the place under its middle half, and after FolderRest there the drop makes a folder.
    private void RestOver(Point at)
    {
        if (_appPress is not { } press || !press.App.Pinned) return;
        var slots = (_appsRow?.Children.OfType<FrameworkElement>() ?? [])
            .Select(e => (App: ButtonOf(e)?.Tag as DockApp, Box: Bounds(e)))
            .Where(x => x.App is { Pinned: true } && !x.App.Key.Contains(DockReplacementApps.WindowSeparator))
            .Select(x => (x.App!.Key, x.Box.Left, x.Box.Width)).ToList();
        var over = DockReplacementMotion.PinOver(slots, press.App.Key, at.X);
        if (over == _over) return;
        _over = over;
        Fold(null);
        _rest.Stop();
        if (over is null) return;
        _rest.Tick -= Rested;
        _rest.Tick += Rested;
        _rest.Start();
    }

    private void Rested(object? sender, EventArgs e) { _rest.Stop(); Fold(_over); }

    // The place a drop now folds into, lit; the insertion line goes meanwhile.
    private void Fold(string? key)
    {
        _folderTarget = key;
        if (_line is not null) _line.Visibility = key is null ? Visibility.Visible : Visibility.Collapsed;
        foreach (var element in _appsRow?.Children.OfType<FrameworkElement>() ?? [])
            if (ButtonOf(element) is { Tag: DockApp app } button)
                button.Background = app.Key == key ? MediaFill(0.25) : null;
    }

    private DockApp? FolderTarget() => _folderTarget is null ? null : (_appsRow?.Children.OfType<FrameworkElement>() ?? [])
        .Select(e => ButtonOf(e)?.Tag as DockApp).FirstOrDefault(a => a?.Key == _folderTarget);

    private void EndRest() { _rest.Stop(); _over = null; _folderTarget = null; }
}
