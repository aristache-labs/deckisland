using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using UI = DeckIsland.ModuleUi;
using Soft = DeckIsland.ModuleMotion;

namespace DeckIsland.Timers;

// The dial shared by the page and the island: a faint track, an arc from 12 o'clock clockwise, and a head dot
// that pulses while the timer runs. Only the arc geometry changes per tick; nothing here owns a timer.
internal sealed class TimerRing : Grid
{
    private readonly Ellipse _track = new() { IsHitTestVisible = false };
    private readonly Path _arc = new() { StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, IsHitTestVisible = false };
    private readonly Ellipse _head = new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed };
    private readonly Canvas _layer = new() { IsHitTestVisible = false };
    private double _size, _thickness, _drawn = -1, _target = -1;
    private readonly ScaleTransform _pop = new(1, 1);
    // The fraction on screen; it glides between the 250 ms ticks instead of stepping.
    private static readonly DependencyProperty ShownProperty = DependencyProperty.Register("Shown", typeof(double), typeof(TimerRing),
        new PropertyMetadata(0d, (sender, _) => ((TimerRing)sender).Draw()));
    private string _color = "";
    private bool _pulsing;

    internal TimerRing(double size, double thickness, UIElement? center = null)
    {
        _track.SetResourceReference(Shape.StrokeProperty, "PanelTrack");
        Children.Add(_track); _layer.Children.Add(_arc); _layer.Children.Add(_head); Children.Add(_layer);
        if (center is FrameworkElement inner) { inner.HorizontalAlignment = HorizontalAlignment.Center; inner.VerticalAlignment = VerticalAlignment.Center; }
        if (center is not null) Children.Add(center);
        RenderTransform = _pop; RenderTransformOrigin = new Point(.5, .5);
        Resize(size, thickness);
        Unloaded += (_, _) => Pulse(false);
    }

    private double HeadSize => _thickness * 1.7;
    private double Radius => (_size - Math.Max(HeadSize, _thickness)) / 2;

    internal void Resize(double size, double thickness)
    {
        _size = Math.Max(4, size); _thickness = Math.Clamp(thickness, .5, size / 4);
        Width = Height = _size;
        _arc.StrokeThickness = _track.StrokeThickness = _thickness;
        _head.Width = _head.Height = HeadSize;
        // The track's stroke centre lies on the arc's radius, so the arc covers it exactly.
        _track.Margin = new Thickness(_size / 2 - Radius - _thickness / 2);
        _drawn = -1; Draw();
    }

    // fraction 0..1 of the circle drawn in the accent; dim draws an idle, full ring at reduced strength.
    internal void Set(double fraction, string color, bool running, bool dim = false)
    {
        fraction = double.IsFinite(fraction) ? Math.Clamp(fraction, 0, 1) : 0;
        if (_color != color) { _color = color; var brush = UI.Brush(color); _arc.Stroke = brush; _head.Fill = brush; }
        _arc.Opacity = dim ? .32 : 1;
        if (Math.Abs(fraction - _target) > .0004)
        {
            // Small steps glide over one tick; resets, phase changes and the stopwatch's minute wrap snap.
            double from = (double)GetValue(ShownProperty);
            bool glide = _target >= 0 && Math.Abs(fraction - from) <= .05 && Soft.Enabled && IsVisible;
            _target = fraction;
            if (glide) BeginAnimation(ShownProperty, new DoubleAnimation(fraction, TimeSpan.FromMilliseconds(260)));
            else { BeginAnimation(ShownProperty, null); SetValue(ShownProperty, fraction); Draw(); }
        }
        bool head = running && fraction > .002 && fraction < .998;
        _head.Visibility = head ? Visibility.Visible : Visibility.Collapsed;
        Pulse(head && Soft.Enabled && IsVisible);
    }

    // A phase or countdown just ended: the dial swells briefly and settles, without bounce.
    internal void Flash()
    {
        if (!Soft.Enabled) return;
        var swell = new DoubleAnimation(1, 1.07, TimeSpan.FromMilliseconds(180)) { AutoReverse = true, EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } };
        _pop.BeginAnimation(ScaleTransform.ScaleXProperty, swell); _pop.BeginAnimation(ScaleTransform.ScaleYProperty, swell);
    }

    private void Draw()
    {
        double fraction = Math.Clamp((double)GetValue(ShownProperty), 0, 1);
        if (Math.Abs(fraction - _drawn) < .0002) return;
        _drawn = fraction;
        double c = _size / 2, r = Radius;
        if (fraction >= .999) { _arc.Data = new EllipseGeometry(new Point(c, c), r, r); Place(c, c - r); return; }
        if (fraction <= 0) { _arc.Data = null; Place(c, c - r); return; }
        double angle = fraction * 2 * Math.PI;
        var end = new Point(c + r * Math.Sin(angle), c - r * Math.Cos(angle));
        var figure = new PathFigure { StartPoint = new Point(c, c - r) };
        figure.Segments.Add(new ArcSegment(end, new Size(r, r), 0, fraction > .5, SweepDirection.Clockwise, true));
        var geometry = new PathGeometry([figure]); geometry.Freeze(); _arc.Data = geometry;
        Place(end.X, end.Y);
    }

    private void Place(double x, double y) { Canvas.SetLeft(_head, x - HeadSize / 2); Canvas.SetTop(_head, y - HeadSize / 2); }

    private void Pulse(bool on)
    {
        if (on == _pulsing) return;
        _pulsing = on;
        if (!on) { _head.BeginAnimation(OpacityProperty, null); _head.Opacity = 1; return; }
        _head.BeginAnimation(OpacityProperty, new DoubleAnimation(1, .35, TimeSpan.FromMilliseconds(800))
        { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } });
    }
}
