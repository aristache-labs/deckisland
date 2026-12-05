// The speed orb. Its styles and effects follow agent-speed's DESIGN spec, sections 2, 2.1 and 2a
// (https://github.com/zoefix/agent-speed, MIT, © 2026 zoefix; see ThirdPartyNotices.txt), drawn with a DrawingContext.
// shortcut: dark look only, normal blending for the spec's additive layers, glows as wider translucent strokes, and the
// silk core, corona and warp streaks left out (the spec drops them below S 64, which every collapsed-bar orb is).
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using DeckIsland.Core;
using DeckIsland.Core.AgentSpeed;

namespace DeckIsland;

internal sealed partial class SpeedOrb : FrameworkElement
{
    private const double Never = 1e9, SettleSeconds = 0.15, MaxFrame = 1 / 15.0;
    private const int ParticleCap = 220;
    private static readonly (double At, Color Color)[] Stops =
    [
        (0.00, Rgb(0x7C8798)), (0.10, Rgb(0x2DD4BF)), (0.30, Rgb(0x38BDF8)), (0.48, Rgb(0x818CF8)),
        (0.64, Rgb(0xE879F9)), (0.78, Rgb(0xFB7185)), (0.90, Rgb(0xFB923C)), (1.00, Rgb(0xFACC15))
    ];
    internal static readonly Color WhiteHot = Rgb(0xFFF7D6), Gold = Rgb(0xFACC15), Slate = Rgb(0x7C8798);
    private static readonly Random Rng = new();
    private static readonly Dictionary<uint, SolidColorBrush> Brushes = [];

    private double _side = 26;
    // Targets as the engine reports them (h_raw, o_raw) and the smoothed values every style draws with (section 1 springs).
    private double _hRaw, _oRaw, _h, _hv, _o, _ov;
    private SpeedTier _tier;
    private long _last;
    private double _time;
    private double _waveAge = Never, _waveStrength, _waveHeat, _peakAge = Never, _flashAge = Never;
    private double _breath, _comet, _flow, _jitterAge;
    private Vector _jitter;
    private readonly List<Particle> _particles = [];
    private readonly List<Bolt> _bolts = [];
    private Point _c;
    private SpeedStyle _style = SpeedStyle.Led;

    public SpeedStyle OrbStyle { get => _style; set { if (_style == value) return; _style = value; _particles.Clear(); _bolts.Clear(); SnapStyle(); InvalidateVisual(); } }
    public SpeedIntensity Intensity { get; set; } = SpeedIntensity.Standard;
    // False with the app's animations off: the orb draws as with effects Off.
    public bool Animate { get; set; } = true;
    // How far the aura reaches, in orb sizes from the centre (0.75 in the spec); the page draws it a little shorter.
    public double AuraReach { get; set; } = 0.75;
    // The big orbs of the settings cards show the figure inside; the collapsed row draws it beside the orb.
    public string Number { get; set; } = "";
    public string Unit { get; set; } = "";
    public string Title { get; set; } = "";
    public double Side { get => _side; set { if (_side == value) return; _side = value; InvalidateMeasure(); InvalidateVisual(); } }

    private double S => _side;
    private SpeedIntensity Level => Animate ? Intensity : SpeedIntensity.Off;
    private bool Soft => Level >= SpeedIntensity.Soft;
    private bool Standard => Level >= SpeedIntensity.Standard;
    private double Lvl => Level == SpeedIntensity.Max ? 1.6 : 1;
    // Below S 120 the spec halves the particle rates.
    private double Lod => S < 120 ? 0.5 : 1;
    private bool Idle => _tier == SpeedTier.Idle;
    // The style's primary lit element brightens 25 % for 0.4 s on an effect-tier change.
    private double TierFlash => _flashAge < 0.4 ? 1 + 0.25 * (1 - _flashAge / 0.4) : 1;
    // hot = mix(heat(h), #FFF7D6, 0.55 + 0.45 o).
    private Color Hot => Mix(HeatColor(_h), WhiteHot, 0.55 + 0.45 * _o);

    protected override Size MeasureOverride(Size available) => new(_side, _side);

    public void Set(double value, double redline, SpeedTier tier)
    {
        _hRaw = SpeedHeat.Heat(value, redline);
        _oRaw = SpeedHeat.Overdrive(value, redline);
        if (tier != _tier && Soft) _flashAge = 0;
        _tier = tier;
        if (!Animate)
        {
            _h = _hRaw; _o = _oRaw; _hv = _ov = 0;
            SnapStyle();
            InvalidateVisual();
            return;
        }
        if (Math.Abs(_hRaw - _h) > 0.001 || Math.Abs(_oRaw - _o) > 0.001 || !Idle || IdleSweep() >= 0) Wake();
    }

    // A completed response: the shockwave, plus the style's accent. At most one wave per 150 ms.
    public void Pulse(double strength)
    {
        if (!Soft || _waveAge < 0.15) return;
        _waveAge = 0; _waveStrength = Math.Clamp(strength, 0.2, 1); _waveHeat = _h;
        PulseStyle();
        Wake();
    }

    public void Peak()
    {
        if (!Soft) return;
        _peakAge = 0;
        if (Standard && OrbStyle == SpeedStyle.Led) Burst(40, 0.48);
        PeakStyle();
        Wake();
    }

    private void Wake()
    {
        if (_last != 0) return;
        _last = Environment.TickCount64;
        Motion.Start(this, _ => Step());
    }

    private bool Step()
    {
        var now = Environment.TickCount64;
        // Phases advance only on rendered frames with dt ≤ 1/15 s, so an orb that rests never jumps when it draws again.
        var dt = Math.Clamp((now - _last) / 1000.0, 0, MaxFrame);
        _last = now;
        Spring(ref _h, ref _hv, _hRaw, dt);
        Spring(ref _o, ref _ov, _oRaw, dt);
        _time += dt;
        if (Soft && !Idle)
        {
            _breath += dt / Lerp(4, 0.7, _h);
            _comet += dt / Lerp(6, 0.7, _h) * (1 + 0.6 * _o);
        }
        if (Standard) _flow += dt * (0.35 + 1.9 * _h + 1.6 * _o);
        _waveAge += dt; _peakAge += dt; _flashAge += dt;
        // The readout trembles at the redline: a new offset at most 30 times a second (not with effects below Standard).
        _jitterAge += dt;
        if (_jitterAge >= 1 / 30.0)
        {
            _jitterAge = 0;
            var amount = Standard && _tier == SpeedTier.Redline ? 0.9 + 1.2 * _o : 0;
            _jitter = new Vector(Rand(-1, 1) * amount * 0.5, Rand(-1, 1) * amount * 0.5);
        }
        switch (OrbStyle)
        {
            case SpeedStyle.Led: StepLed(dt); break;
            case SpeedStyle.Needle: StepNeedle(dt); break;
            case SpeedStyle.Liquid: StepLiquid(dt); break;
            case SpeedStyle.Reactor: StepReactor(dt); break;
        }
        StepParticles(dt);
        InvalidateVisual();
        var moving = Math.Abs(_h - _hRaw) > 0.001 || Math.Abs(_hv) > 0.001 || Math.Abs(_o - _oRaw) > 0.001 || Math.Abs(_ov) > 0.001
            || _waveAge < 1 || _peakAge < 1.8 || _flashAge < 0.4 || _particles.Count > 0 || _bolts.Count > 0
            || StyleMoving() || Continuous() || IdleSweep() >= 0;
        if (!moving) _last = 0;
        return moving;
    }

    // Every style but minimal keeps moving while active and effects are on; minimal breathes only in the redline tier.
    private bool Continuous() => Soft && !Idle && (OrbStyle != SpeedStyle.Minimal || _tier == SpeedTier.Redline);

    // Critically damped spring that settles in about 0.6 s.
    private static void Spring(ref double x, ref double v, double target, double dt)
    {
        var omega = 2 / SettleSeconds;
        var k = omega * dt;
        var exp = 1 / (1 + k + 0.48 * k * k + 0.235 * k * k * k);
        var change = x - target;
        var temp = (v + omega * change) * dt;
        v = (v - omega * temp) * exp;
        x = target + (change + temp) * exp;
    }

    // The sign of life: every 6 s on one clock for every orb, a 0.9 s event; its progress 0..1, or -1 outside it.
    private double IdleSweep()
    {
        if (!Animate || !Idle || OrbStyle == SpeedStyle.Minimal) return -1;
        var t = Environment.TickCount64 / 1000.0 % 6;
        return t < 0.9 ? t / 0.9 : -1;
    }

    protected override void OnRender(DrawingContext dc)
    {
        _c = new Point(S / 2, S / 2);
        if (OrbStyle != SpeedStyle.Minimal) Aura(dc);
        Body(dc);
        switch (OrbStyle)
        {
            case SpeedStyle.Needle: DrawNeedle(dc); break;
            case SpeedStyle.Liquid: DrawLiquid(dc); break;
            case SpeedStyle.Reactor: DrawReactor(dc); break;
            case SpeedStyle.Minimal: DrawMinimal(dc); break;
            default: DrawLed(dc); break;
        }
        DrawBolts(dc);
        DrawParticles(dc);
        if (OrbStyle != SpeedStyle.Minimal) Wave(dc);
        PeakRays(dc);
        if (Number.Length > 0) Readout(dc);
    }

    // Layer 1: the aura, 0.5 S → 0.75 S at 0.55 h, breathing ±15 % and flaring on each pulse.
    private void Aura(DrawingContext dc)
    {
        if (_h <= 0.003) return;
        var breathe = Soft ? 1 + 0.15 * Math.Sin(_breath * 2 * Math.PI) : 1;
        var flare = _waveAge < 0.7 ? 0.35 * (1 - _waveAge / 0.7) * _waveStrength : 0;
        var colour = HeatColor(_h);
        var brush = new RadialGradientBrush([new GradientStop(Alpha(colour, 0.55 * _h * breathe + flare * _h), 0.62), new GradientStop(Alpha(colour, 0), 1)])
        { RadiusX = 0.5, RadiusY = 0.5 };
        brush.Freeze();
        dc.DrawEllipse(brush, null, _c, AuraReach * S, AuraReach * S);
    }

    // Layer 2: the body, a vertical gradient at 88 % with a specular rim and a faint lens highlight.
    private void Body(DrawingContext dc)
    {
        var (top, bottom) = OrbStyle switch
        {
            SpeedStyle.Liquid => (Rgb(0x181D2B), Rgb(0x07090D)),
            SpeedStyle.Reactor => (Rgb(0x141824), Rgb(0x06070B)),
            _ => (Rgb(0x1B2030), Rgb(0x090B10))
        };
        var fill = new LinearGradientBrush(Alpha(top, 0.88), Alpha(bottom, 0.88), 90); fill.Freeze();
        var rimBrush = new LinearGradientBrush(Alpha(Colors.White, 0.14), Alpha(Colors.White, 0), 90); rimBrush.Freeze();
        var rim = new Pen(rimBrush, 1); rim.Freeze();
        dc.DrawEllipse(fill, rim, _c, S / 2 - 0.5, S / 2 - 0.5);
        if (OrbStyle is SpeedStyle.Liquid or SpeedStyle.Minimal) return;
        var lens = new RadialGradientBrush(Alpha(Colors.White, 0.06), Alpha(Colors.White, 0)) { RadiusX = 0.5, RadiusY = 0.5 }; lens.Freeze();
        dc.DrawEllipse(lens, null, new Point(_c.X - 0.15 * S, _c.Y - 0.17 * S), 0.2 * S, 0.2 * S);
    }

    // Layer 7: the response shockwave 0.5 S → 0.74 S over 0.7 s, plus led's wake ring (0.5 → 0.66 S, 3.5× wider, 30 %).
    private void Wave(DrawingContext dc)
    {
        var duration = OrbStyle == SpeedStyle.Led ? 0.85 : 0.7;
        if (_waveAge >= duration) return;
        var t = _waveAge / duration;
        var ease = 1 - Math.Pow(1 - t, 3);
        var colour = HeatColor(_waveHeat);
        var width = Math.Max(0.4, 2 * (1 - t) * (0.6 + 0.4 * _waveStrength));
        dc.DrawEllipse(null, Stroke(Alpha(colour, 0.6 * (1 - t) * _waveStrength), width), _c, (0.5 + 0.24 * ease) * S, (0.5 + 0.24 * ease) * S);
        if (OrbStyle == SpeedStyle.Led)
            dc.DrawEllipse(null, Stroke(Alpha(colour, 0.3 * (1 - t) * _waveStrength), width * 3.5), _c, (0.5 + 0.16 * ease) * S, (0.5 + 0.16 * ease) * S);
    }

    // Layer 8: the new peak. Every style but minimal: 24 gold rays turning at 0.4 rad/s out to 0.74 S, and (led) a disc flash and
    // a gold ring blowing out to 0.74 S in 1.4 s.
    private void PeakRays(DrawingContext dc)
    {
        if (_peakAge >= 1.8 || OrbStyle == SpeedStyle.Minimal) return;
        var t = _peakAge;
        if (OrbStyle == SpeedStyle.Led)
        {
            var flash = 0.75 * Math.Exp(-4.5 * t);
            if (flash > 0.01)
            {
                var brush = new RadialGradientBrush([new GradientStop(Alpha(WhiteHot, flash), 0), new GradientStop(Alpha(WhiteHot, flash), 0.25), new GradientStop(Alpha(WhiteHot, 0), 1)]) { RadiusX = 0.5, RadiusY = 0.5 };
                brush.Freeze();
                dc.DrawEllipse(brush, null, _c, 0.6 * S, 0.6 * S);
            }
            if (t < 1.4)
            {
                var u = t / 1.4;
                var r = (0.5 + 0.24 * (1 - Math.Pow(1 - u, 2))) * S;
                dc.DrawEllipse(null, Stroke(Alpha(Rgb(0xFFC74D), 0.8 * (1 - u)), Px(0.02, 0.8)), _c, r, r);
            }
        }
        var alpha = 0.9 * (1 - t / 1.8);
        var turn = 0.4 * t * 180 / Math.PI;
        var pen = Stroke(Alpha(Gold, alpha), Px(0.014, 0.7), PenLineCap.Round);
        for (var i = 0; i < 24; i++)
        {
            var a = i * 15 + turn;
            dc.DrawLine(pen, At(0.5 * S, a), At((0.5 + 0.24 * Math.Min(1, t / 0.4)) * S, a));
        }
    }

    // The settings cards' readout: value 0.24 S, unit 0.072 S at 55 %.
    private void Readout(DrawingContext dc)
    {
        var dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        var face = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Bold, FontStretches.Normal);
        // A word (the idle label) is dimmer than a figure; the value shrinks until it fits inside the gauge.
        var word = char.IsLetter(Number[0]);
        FormattedText Value(double size) => new(Number, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, size, Fill(Alpha(Colors.White, word ? 0.6 : 0.96)), dpi);
        // The idle label is small and on two lines; a figure is smaller than the spec's 0.24 S so a cost fits too.
        var size = word ? 0.115 * S : 0.16 * S;
        var room = word ? 0.32 * S : 0.42 * S;
        var value = Value(size);
        if (value.Width > room) value = Value(size * room / value.Width);
        // Centred line by line: the alignment works inside a maximum width, which is the text's own.
        if (word) { value.MaxTextWidth = Math.Ceiling(value.Width) + 1; value.TextAlignment = TextAlignment.Center; }
        if (Unit.Length == 0 && Title.Length == 0)
        {
            ValueEffects(dc, value, new Point(_c.X - value.Width / 2, _c.Y - value.Height / 2), word);
            return;
        }
        var unit = new FormattedText(Unit.Length > 0 ? Unit : Title, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, Math.Max(6, 0.072 * S), Fill(Alpha(Colors.White, 0.55)), dpi);
        // With both a unit and a title (the page's orb), the title follows under the unit in the heat colour, tracked out (DESIGN 2 layer 6).
        FormattedText? title = null;
        if (Unit.Length > 0 && Title.Length > 0)
        {
            title = new FormattedText(Title, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, Math.Max(6, 0.062 * S), Fill(HeatColor(_h)), dpi);
            title.SetFontWeight(FontWeights.SemiBold);
            title.MaxTextWidth = 0.58 * S; title.MaxLineCount = 1; title.Trimming = TextTrimming.CharacterEllipsis;
        }
        var top = _c.Y - (value.Height + unit.Height + (title?.Height ?? 0)) / 2;
        dc.DrawText(value, new Point(_c.X - value.Width / 2, top));
        dc.DrawText(unit, new Point(_c.X - unit.Width / 2, top + value.Height));
        if (title is not null) dc.DrawText(title, new Point(_c.X - title.Width / 2, top + value.Height + unit.Height + 0.01 * S));
    }

    // The value as DESIGN 2 layer 6 draws it: a black backing while it runs so it reads over the effects, a heat-coloured glow from
    // boost (a second, wider one from overdrive), a forward lean from overdrive, a tremble at the redline and, there, a chromatic split.
    // Glows are the text's outline drawn wide and faint, as WPF has no blurred text.
    private void ValueEffects(DrawingContext dc, FormattedText value, Point at, bool word)
    {
        if (word || !Soft || _h <= 0.003) { dc.DrawText(value, at); return; }
        var centre = new Point(at.X + value.Width / 2, at.Y + value.Height / 2);
        var lean = Standard && _o > 0 ? -6 * _h : 0;
        dc.PushTransform(new TranslateTransform(_jitter.X, _jitter.Y));
        if (lean != 0) dc.PushTransform(new SkewTransform(lean, 0, centre.X, centre.Y));
        var outline = value.BuildGeometry(at);
        var glow = HeatColor(_h);
        // The backing: black, a little lower, under the glow.
        dc.DrawGeometry(null, new Pen(Fill(Alpha(Colors.Black, 0.45)), 0.03 * S) { LineJoin = PenLineJoin.Round }, outline);
        if (_h >= 0.32)
        {
            var wide = 1 + 0.8 * _o;
            dc.DrawGeometry(null, new Pen(Fill(Alpha(glow, 0.14)), 0.07 * S * wide) { LineJoin = PenLineJoin.Round }, outline);
            dc.DrawGeometry(null, new Pen(Fill(Alpha(glow, 0.28)), 0.035 * S * wide) { LineJoin = PenLineJoin.Round }, outline);
            if (_o > 0) dc.DrawGeometry(null, new Pen(Fill(Alpha(glow, 0.45 * _o)), 0.17 * S) { LineJoin = PenLineJoin.Round }, outline);
        }
        if (Standard && _tier == SpeedTier.Redline)
        {
            var split = (0.6 + 1.6 * _o) * S / 300;
            dc.PushTransform(new TranslateTransform(-split, 0));
            dc.DrawGeometry(Fill(Alpha(Rgb(0xFF3C8C), 0.55)), null, outline);
            dc.Pop();
            dc.PushTransform(new TranslateTransform(split, 0));
            dc.DrawGeometry(Fill(Alpha(Rgb(0x3CD2FF), 0.55)), null, outline);
            dc.Pop();
        }
        dc.DrawText(value, at);
        if (lean != 0) dc.Pop();
        dc.Pop();
    }

    // ---- palette and drawing helpers ----

    public static Color HeatColor(double h)
    {
        h = Math.Clamp(h, 0, 1);
        for (var i = 1; i < Stops.Length; i++)
        {
            if (h > Stops[i].At) continue;
            var (a, b) = (Stops[i - 1], Stops[i]);
            return Mix(a.Color, b.Color, (h - a.At) / (b.At - a.At));
        }
        return Stops[^1].Color;
    }

    private static Color Rgb(uint rgb) => Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
    private static double Lerp(double a, double b, double t) => a + (b - a) * t;
    private static double Smooth(double e0, double e1, double x) { var t = Math.Clamp((x - e0) / (e1 - e0), 0, 1); return t * t * (3 - 2 * t); }
    private static byte Channel(byte a, byte b, double t) => (byte)Math.Round(a + (b - a) * t);
    private static Color Mix(Color a, Color b, double t) { t = Math.Clamp(t, 0, 1); return Color.FromArgb(Channel(a.A, b.A, t), Channel(a.R, b.R, t), Channel(a.G, b.G, t), Channel(a.B, b.B, t)); }
    private static Color Darken(Color c, double t) => Mix(c, Color.FromRgb(0, 0, 0), t);
    private static Color Alpha(Color c, double a) => Color.FromArgb((byte)Math.Round(255 * Math.Clamp(a, 0, 1)), c.R, c.G, c.B);
    private static double Rand(double a, double b) => a + (b - a) * Rng.NextDouble();
    // A dial position on the 270° scale from 135°.
    private static double Dial(double n) => 135 + 270 * n;
    // A length as a fraction of S, never thinner than min DIPs: the collapsed orb is far below the spec's 64 pt floor.
    private double Px(double fraction, double min) => Math.Max(fraction * S, min);

    private Point At(double radius, double degrees)
    {
        var r = degrees * Math.PI / 180;
        return new Point(_c.X + radius * Math.Cos(r), _c.Y + radius * Math.Sin(r));
    }

    private static Brush Fill(Color c)
    {
        var key = (uint)(c.A << 24 | c.R << 16 | c.G << 8 | c.B);
        if (Brushes.TryGetValue(key, out var brush)) return brush;
        if (Brushes.Count > 2048) Brushes.Clear();
        brush = new SolidColorBrush(c); brush.Freeze();
        return Brushes[key] = brush;
    }

    private static Pen Stroke(Color c, double width, PenLineCap cap = PenLineCap.Flat)
    {
        var pen = new Pen(Fill(c), Math.Max(0.3, width)) { StartLineCap = cap, EndLineCap = cap };
        pen.Freeze();
        return pen;
    }

    // An arc of radius r from one angle to another, clockwise.
    private void Arc(DrawingContext dc, double r, double from, double to, Pen pen)
    {
        if (to - from < 0.05) return;
        if (to - from >= 359.9) { dc.DrawEllipse(null, pen, _c, r, r); return; }
        var geometry = new StreamGeometry();
        using (var g = geometry.Open())
        {
            g.BeginFigure(At(r, from), false, false);
            g.ArcTo(At(r, to), new Size(r, r), 0, to - from > 180, SweepDirection.Clockwise, true, false);
        }
        geometry.Freeze();
        dc.DrawGeometry(null, pen, geometry);
    }

    // An arc whose colour runs along it (colourAt 0 at "from", 1 at "to"), in slices; the head slice takes the cap.
    private void GradientArc(DrawingContext dc, double r, double from, double to, double width, Func<double, Color> colourAt, int slices, PenLineCap head = PenLineCap.Flat)
    {
        if (to - from < 0.05) return;
        var step = (to - from) / slices;
        for (var i = 0; i < slices; i++)
        {
            var a0 = from + i * step;
            Arc(dc, r, a0, Math.Min(to, a0 + step + 0.4), Stroke(colourAt((i + 0.5) / slices), width, i == slices - 1 ? head : PenLineCap.Flat));
        }
    }

    // A glow: the same stroke wider and fainter, twice.
    private void GlowArc(DrawingContext dc, double r, double from, double to, double width, Color colour, double alpha, double sigma)
    {
        if (alpha <= 0.01) return;
        Arc(dc, r, from, to, Stroke(Alpha(colour, alpha * 0.18), width + 4 * sigma, PenLineCap.Round));
        Arc(dc, r, from, to, Stroke(Alpha(colour, alpha * 0.32), width + 2 * sigma, PenLineCap.Round));
    }

    private void Glow(DrawingContext dc, Point at, double radius, Color colour, double alpha)
    {
        if (alpha <= 0.01 || radius <= 0) return;
        var brush = new RadialGradientBrush(Alpha(colour, alpha), Alpha(colour, 0)) { RadiusX = 0.5, RadiusY = 0.5 };
        brush.Freeze();
        dc.DrawEllipse(brush, null, at, radius, radius);
    }
}
