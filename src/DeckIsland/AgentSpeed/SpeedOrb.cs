// The speed orb: five gauge styles drawn directly. Look and palette follow agent-speed's orbs
// (https://github.com/zoefix/agent-speed, MIT, © 2026 zoefix; see ThirdPartyNotices.txt); drawing is DeckIsland's own (DrawingContext, no shaders).
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using DeckIsland.Core;
using DeckIsland.Core.AgentSpeed;

namespace DeckIsland;

internal sealed class SpeedOrb : FrameworkElement
{
    private const double PulseSeconds = 0.7, PeakSeconds = 1.8, SmoothSeconds = 0.15;
    private static readonly (double At, Color Color)[] Stops =
    [
        (0.00, Color.FromRgb(0x7C, 0x87, 0x98)), (0.10, Color.FromRgb(0x2D, 0xD4, 0xBF)), (0.30, Color.FromRgb(0x38, 0xBD, 0xF8)),
        (0.48, Color.FromRgb(0x81, 0x8C, 0xF8)), (0.64, Color.FromRgb(0xE8, 0x79, 0xF9)), (0.78, Color.FromRgb(0xFB, 0x71, 0x85)),
        (0.90, Color.FromRgb(0xFB, 0x92, 0x3C)), (1.00, Color.FromRgb(0xFA, 0xCC, 0x15))
    ];
    private static readonly Color WhiteHot = Color.FromRgb(0xFF, 0xF7, 0xD6), Body = Color.FromRgb(0x10, 0x13, 0x19);

    private double _target, _heat, _velocity, _overdrive, _phase;
    private double _pulseAge = double.PositiveInfinity, _pulseStrength, _peakAge = double.PositiveInfinity;
    private long _last;
    private SpeedTier _tier;
    private double _side = 26;
    // A small orb draws heavier strokes so its style and effects still read.
    private double Weight => _side < 48 ? 1.6 : 1;

    public SpeedStyle OrbStyle { get; set; } = SpeedStyle.Led;
    public SpeedIntensity Intensity { get; set; } = SpeedIntensity.Soft;
    public bool Animate { get; set; } = true;
    // The big orbs of the page and the widgets show the figure inside; the collapsed row draws it beside the orb.
    public string Number { get; set; } = "";
    public string Unit { get; set; } = "";
    public string Title { get; set; } = "";
    // What the small ring shows instead of its unit while it is not empty (the live value).
    public string Label { get; set; } = "";
    public double Side { get => _side; set { _side = value; InvalidateMeasure(); } }

    protected override Size MeasureOverride(Size available) => new(_side, _side);

    public static Color HeatColor(double h)
    {
        h = Math.Clamp(h, 0, 1);
        for (var i = 1; i < Stops.Length; i++)
        {
            if (h > Stops[i].At) continue;
            var (a, b) = (Stops[i - 1], Stops[i]);
            var t = (h - a.At) / (b.At - a.At);
            return Color.FromRgb(Lerp(a.Color.R, b.Color.R, t), Lerp(a.Color.G, b.Color.G, t), Lerp(a.Color.B, b.Color.B, t));
        }
        return Stops[^1].Color;
    }

    private static byte Lerp(byte a, byte b, double t) => (byte)Math.Round(a + (b - a) * t);

    public void Set(double value, double redline, SpeedTier tier)
    {
        _target = SpeedHeat.Heat(value, redline);
        _overdrive = SpeedHeat.Overdrive(value, redline);
        _tier = tier;
        if (!Animate || Intensity == SpeedIntensity.Off && !Animate) { _heat = _target; InvalidateVisual(); return; }
        Wake();
    }

    public void Pulse(double strength) { if (Animate && Intensity != SpeedIntensity.Off) { _pulseAge = 0; _pulseStrength = Math.Clamp(strength, 0.2, 1); Wake(); } }
    public void Peak() { if (Animate && Intensity != SpeedIntensity.Off) { _peakAge = 0; Wake(); } }

    private void Wake()
    {
        if (_last != 0) return;
        _last = Environment.TickCount64;
        Motion.Start(this, _ => Step());
    }

    private bool Step()
    {
        var now = Environment.TickCount64;
        var dt = Math.Clamp((now - _last) / 1000.0, 0, 0.05);
        _last = now;
        // Critically damped spring: settles in about four smoothing times.
        var omega = 2 / SmoothSeconds;
        var x = omega * dt;
        var exp = 1 / (1 + x + 0.48 * x * x + 0.235 * x * x * x);
        var change = _heat - _target;
        var temp = (_velocity + omega * change) * dt;
        _velocity = (_velocity - omega * temp) * exp;
        _heat = Math.Clamp(_target + (change + temp) * exp, 0, 1);
        _phase += dt * (0.5 + 4 * _heat);
        _pulseAge += dt; _peakAge += dt;
        InvalidateVisual();
        var effects = _pulseAge < PulseSeconds || _peakAge < PeakSeconds;
        var moving = Math.Abs(_heat - _target) > 0.002 || Math.Abs(_velocity) > 0.002 || _target > 0 || effects;
        if (!moving) _last = 0;
        return moving;
    }

    protected override void OnRender(DrawingContext dc)
    {
        double s = _side, c = s / 2;
        var centre = new Point(c, c);
        var h = _heat;
        var colour = Blend(HeatColor(h), WhiteHot, _overdrive * 0.6);
        Glow(dc, centre, s, colour, h);
        dc.DrawEllipse(Frozen(Body), null, centre, c * 0.9, c * 0.9);
        switch (OrbStyle)
        {
            case SpeedStyle.Needle: Needle(dc, centre, s, h, colour); break;
            case SpeedStyle.Liquid: Liquid(dc, centre, s, h, colour); break;
            case SpeedStyle.Reactor: Reactor(dc, centre, s, h, colour); break;
            case SpeedStyle.Minimal: Minimal(dc, centre, s, h, colour); break;
            default: Led(dc, centre, s, h); break;
        }
        Effects(dc, centre, s, colour);
        if (Number.Length > 0 || Unit.Length > 0) Centre(dc, centre, s, colour);
    }

    private void Glow(DrawingContext dc, Point centre, double s, Color colour, double h)
    {
        var strength = Intensity switch { SpeedIntensity.Off => 0, SpeedIntensity.Soft => 0.25, SpeedIntensity.Standard => 0.4, _ => 0.55 };
        var alpha = strength * h * (Animate ? 1 : 0.8);
        if (alpha <= 0.01) return;
        var brush = new RadialGradientBrush(Color.FromArgb((byte)(255 * alpha), colour.R, colour.G, colour.B), Color.FromArgb(0, colour.R, colour.G, colour.B)) { RadiusX = 0.5, RadiusY = 0.5 };
        brush.Freeze();
        dc.DrawEllipse(brush, null, centre, s * 0.5, s * 0.5);
    }

    // 36 segments over 270° from 135°, lit by heat, each in the heat colour of its place on the arc.
    private void Led(DrawingContext dc, Point centre, double s, double h)
    {
        const int Segments = 36;
        var radius = s * 0.41;
        var lit = h * Segments;
        var step = 270.0 / Segments;
        for (var i = 0; i < Segments; i++)
        {
            var on = Math.Clamp(lit - i, 0, 1);
            var colour = on > 0 ? Color.FromArgb((byte)(80 + 175 * on), HeatColor(i / (Segments - 1.0)).R, HeatColor(i / (Segments - 1.0)).G, HeatColor(i / (Segments - 1.0)).B)
                : Color.FromArgb(48, 255, 255, 255);
            var pen = Pen(colour, s * 0.065 * Weight, round: false);
            dc.DrawLine(pen, Polar(centre, radius, 135 + i * step + 0.6), Polar(centre, radius, 135 + (i + 1) * step - 0.6));
        }
    }

    private void Needle(DrawingContext dc, Point centre, double s, double h, Color colour)
    {
        var radius = s * 0.4;
        var track = Pen(Color.FromArgb(40, 255, 255, 255), s * 0.04 * Weight, true);
        dc.DrawGeometry(null, track, Arc(centre, radius, 135, 405));
        for (var i = 0; i <= 10; i++)
        {
            var a = 135 + 270.0 * i / 10;
            dc.DrawLine(Pen(Color.FromArgb(i / 10.0 <= h ? (byte)200 : (byte)60, colour.R, colour.G, colour.B), s * 0.02 * Weight, false), Polar(centre, radius * 0.82, a), Polar(centre, radius * 0.95, a));
        }
        var angle = 135 + 270 * h;
        dc.DrawLine(Pen(colour, s * 0.045 * Weight, true), Polar(centre, radius * 0.12, angle), Polar(centre, radius * 0.78, angle));
        dc.DrawEllipse(Frozen(colour), null, centre, s * 0.05, s * 0.05);
    }

    private void Liquid(DrawingContext dc, Point centre, double s, double h, Color colour)
    {
        var r = s * 0.41;
        var clip = new EllipseGeometry(centre, r, r); clip.Freeze();
        dc.PushClip(clip);
        var top = centre.Y + r - 2 * r * h;
        var figure = new StreamGeometry();
        using (var g = figure.Open())
        {
            g.BeginFigure(new Point(centre.X - r, centre.Y + r), true, true);
            for (var x = -r; x <= r; x += Math.Max(1, r / 12))
                g.LineTo(new Point(centre.X + x, top + Math.Sin(_phase * 2 + x / r * 4) * s * 0.025 * (0.4 + h)), true, false);
            g.LineTo(new Point(centre.X + r, centre.Y + r), true, false);
        }
        figure.Freeze();
        var fill = new LinearGradientBrush(Color.FromArgb(235, colour.R, colour.G, colour.B), Color.FromArgb(160, HeatColor(h * 0.5).R, HeatColor(h * 0.5).G, HeatColor(h * 0.5).B), 90);
        fill.Freeze();
        dc.DrawGeometry(fill, null, figure);
        dc.Pop();
        dc.DrawEllipse(null, Pen(Color.FromArgb(70, 255, 255, 255), s * 0.03 * Weight, false), centre, r, r);
    }

    private void Reactor(DrawingContext dc, Point centre, double s, double h, Color colour)
    {
        var outer = s * 0.41;
        dc.DrawEllipse(null, Pen(Color.FromArgb(70, colour.R, colour.G, colour.B), s * 0.03 * Weight, false), centre, outer, outer);
        var dash = new Pen(Frozen(Color.FromArgb(200, colour.R, colour.G, colour.B)), s * 0.035 * Weight) { DashStyle = new DashStyle([1.2, 1.6], _phase * 4) };
        dash.Freeze();
        dc.DrawEllipse(null, dash, centre, outer * 0.93, outer * 0.93);
        // The middle stays dark so the text in it reads: the core is a glowing ring that swells with the heat, not a filled disc.
        var ring = outer * (0.78 + 0.06 * h) * (1 + 0.02 * Math.Sin(_phase * 3));
        var halo = new RadialGradientBrush(
            [new GradientStop(Color.FromArgb(0, colour.R, colour.G, colour.B), 0.55), new GradientStop(Color.FromArgb((byte)(40 + 90 * h), colour.R, colour.G, colour.B), 0.85), new GradientStop(Color.FromArgb(0, colour.R, colour.G, colour.B), 1)]) { RadiusX = 0.5, RadiusY = 0.5 };
        halo.Freeze();
        dc.DrawEllipse(halo, null, centre, ring * 1.12, ring * 1.12);
        dc.DrawEllipse(null, Pen(Color.FromArgb((byte)(120 + 135 * h), colour.R, colour.G, colour.B), s * 0.05 * Weight, false), centre, ring, ring);
    }

    private void Minimal(DrawingContext dc, Point centre, double s, double h, Color colour)
    {
        var radius = s * 0.4;
        dc.DrawEllipse(null, Pen(Color.FromArgb(40, 255, 255, 255), s * 0.075 * Weight, false), centre, radius, radius);
        if (h > 0.004) dc.DrawGeometry(null, Pen(colour, s * 0.075 * Weight, true), Arc(centre, radius, -90, -90 + 359.9 * h));
    }

    private void Effects(DrawingContext dc, Point centre, double s, Color colour)
    {
        if (_pulseAge < PulseSeconds)
        {
            var t = _pulseAge / PulseSeconds;
            var r = s * (0.5 + 0.24 * t) * 0.9;
            dc.DrawEllipse(null, Pen(Color.FromArgb((byte)(200 * (1 - t) * _pulseStrength), colour.R, colour.G, colour.B), s * 0.03 * Weight, false), centre, r, r);
        }
        if (_peakAge < PeakSeconds)
        {
            var t = _peakAge / PeakSeconds;
            var alpha = (byte)(230 * (1 - t));
            var gold = Color.FromArgb(alpha, 0xFA, 0xCC, 0x15);
            for (var i = 0; i < 24; i++)
            {
                var a = i * 15.0;
                dc.DrawLine(Pen(gold, s * 0.02, true), Polar(centre, s * (0.42 + 0.1 * t), a), Polar(centre, s * (0.46 + 0.16 * t), a));
            }
        }
    }

    private void Centre(DrawingContext dc, Point centre, double s, Color colour)
    {
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        if (Number.Length == 0)
        {
            // Only a short text inside a small ring: the live value, or else the unit, shrunk to fit.
            var text = Label.Length > 0 ? Label : Unit;
            var size = s * (Label.Length > 0 ? 0.3 : 0.21);
            FormattedText Make(double em) => new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), em, Frozen(Color.FromArgb(240, 255, 255, 255)), dpi);
            // A dark disc behind the text keeps it clear of the lines of the style.
            dc.DrawEllipse(Frozen(Color.FromArgb(235, Body.R, Body.G, Body.B)), null, centre, s * 0.29, s * 0.29);
            var only = Make(size);
            if (only.Width > s * 0.5) only = Make(size * s * 0.5 / only.Width);
            dc.DrawText(only, new Point(centre.X - only.Width / 2, centre.Y - only.Height / 2));
            return;
        }
        var number = new FormattedText(Number, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI Semibold"), s * 0.22, Brushes.White, dpi);
        var unit = new FormattedText(Unit.Length > 0 ? Unit : Title, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI Semibold"), s * 0.075, Frozen(colour), dpi);
        var top = centre.Y - (number.Height + unit.Height) / 2;
        dc.DrawText(number, new Point(centre.X - number.Width / 2, top));
        dc.DrawText(unit, new Point(centre.X - unit.Width / 2, top + number.Height));
    }

    private static Point Polar(Point centre, double radius, double degrees)
    {
        var radians = degrees * Math.PI / 180;
        return new Point(centre.X + radius * Math.Cos(radians), centre.Y + radius * Math.Sin(radians));
    }

    private static Geometry Arc(Point centre, double radius, double from, double to)
    {
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(Polar(centre, radius, from), false, false);
            g.ArcTo(Polar(centre, radius, to), new Size(radius, radius), 0, to - from > 180, SweepDirection.Clockwise, true, false);
        }
        geometry.Freeze();
        return geometry;
    }

    private static Color Blend(Color a, Color b, double t) => Color.FromRgb(Lerp(a.R, b.R, t), Lerp(a.G, b.G, t), Lerp(a.B, b.B, t));

    private static Brush Frozen(Color colour) { var brush = new SolidColorBrush(colour); brush.Freeze(); return brush; }

    private static Pen Pen(Color colour, double thickness, bool round)
    {
        var pen = new Pen(Frozen(colour), Math.Max(0.5, thickness));
        if (round) { pen.StartLineCap = PenLineCap.Round; pen.EndLineCap = PenLineCap.Round; }
        pen.Freeze();
        return pen;
    }
}
