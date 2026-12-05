using System.Windows;
using System.Windows.Media;
using DeckIsland.Core;
using DeckIsland.Core.AgentSpeed;
using DeckIsland.Core;

namespace DeckIsland;

// `needle` (DESIGN 2a.2): graduated dial, red zone, a heavy needle on an underdamped spring that trembles and pins at the peg.
internal sealed partial class SpeedOrb
{
    private const double RedZoneStart = 0.8415, StopLow = -0.012, StopHigh = 1.012;
    private double _n, _nv, _shown, _tipFlare, _sweepAge = Never;
    private bool _pinned;

    private void SnapNeedle() { _n = Idle ? 0 : _hRaw; _nv = 0; _shown = _n; _pinned = false; }

    private bool NeedleMoving() => Math.Abs(_n - Target()) > 0.002 || Math.Abs(_nv) > 0.01 || _tipFlare > 0 || _sweepAge < 1 || _pinned;

    private double Target() => Idle ? 0 : _hRaw + (_oRaw > 0 ? 0.02 + 0.05 * _oRaw : 0);

    private void StepNeedle(double dt)
    {
        _tipFlare = Math.Max(0, _tipFlare - dt);
        _sweepAge += dt;
        if (!Soft)
        {
            // Off: the needle follows the smoothed heat directly.
            _n = Idle ? 0 : _h; _nv = 0; _pinned = false;
        }
        else
        {
            // An underdamped spring, 1.5 Hz, damping 0.55, in sub-steps ≤ 1/480 s; the stops bounce it back × −0.32.
            var omega = 2 * Math.PI * 1.5;
            var target = Target();
            var steps = Math.Max(1, (int)Math.Ceiling(dt * 480));
            var h = dt / steps;
            for (var i = 0; i < steps; i++)
            {
                _nv += (omega * omega * (target - _n) - 2 * 0.55 * omega * _nv) * h;
                _n += _nv * h;
                if (_n < StopLow) { _n = StopLow; _nv *= -0.32; }
                else if (_n > StopHigh) { _n = StopHigh; _nv *= -0.32; }
            }
            _pinned = _n >= 1.0105 && target > StopHigh;
        }
        // The new-peak sweep: the needle swings to the peg and back.
        var shown = _n;
        if (_sweepAge < 1)
        {
            var t = _sweepAge;
            shown = _n + (StopHigh - _n) * (Smooth(0, 0.38, t) - Smooth(0.5, 1, t));
        }
        // Tremble from 0.55 h upward, a mix of three frequencies.
        if (Standard && !Idle)
        {
            var a = Smooth(0.55, 1, _h) * (0.3 + 1.0 * _o) * (Level == SpeedIntensity.Max ? 1.4 : 1) / 270.0;
            shown += a * (0.5 * Math.Sin(_time * 2 * Math.PI * 11.3) + 0.3 * Math.Sin(_time * 2 * Math.PI * 17.9 + 1.3) + 0.2 * Math.Sin(_time * 2 * Math.PI * 26.1 + 2.1));
        }
        _shown = Math.Clamp(shown, StopLow, StopHigh);
        // Peg sparks while pinned, from the contact point along the clockwise tangent.
        if (_pinned && Standard)
            for (var i = Emit((25 + 70 * _o) * Lvl * Lod, dt); i > 0; i--)
            {
                var angle = Dial(StopHigh);
                var p = Add(Spark, At(0.405 * S, angle), angle + 90 + Rand(-30, 30), Rand(0.35, 0.9), Rand(0.22, 0.55), Rand(0.8, 1.6), WhiteHot);
                if (p is not null) { p.Ay = 1.1; p.Drag = 2; }
            }
    }

    private void DrawNeedle(DrawingContext dc)
    {
        var thin = S < 48;
        var n = Idle ? 0 : _shown;
        // 2. The dial band, 3. the red zone (steady, pulsing at the redline, glow from Standard).
        Arc(dc, 0.41 * S, Dial(-0.004), Dial(1.004), Stroke(Alpha(Colors.White, 0.04), Px(0.075, 2)));
        var red = Rgb(0xF43F5E);
        var redPulse = _tier == SpeedTier.Redline && Soft ? 0.8 + 0.2 * Math.Sin(_time * 2 * Math.PI * (2 + _o)) : 0.8;
        if (Standard) GlowArc(dc, 0.4655 * S, Dial(RedZoneStart), Dial(1), Px(0.017, 1.2), red, 0.5 * (0.6 + 0.4 * _o), Px(0.025, 1));
        Arc(dc, 0.4655 * S, Dial(RedZoneStart), Dial(1), Stroke(Alpha(red, 0.62 * redPulse / 0.8), Px(0.017, 1.4)));
        // 4. Graduations: 41 ticks, every 5th major. A small orb keeps the majors only.
        var sweep = IdleSweep();
        for (var k = 0; k <= 40; k++)
        {
            var major = k % 5 == 0;
            if (thin && !major) continue;
            var nk = k / 40.0;
            var length = major ? Px(0.062, 2.2) : Px(0.03, 1.2);
            var width = major ? Px(0.014, 1.1) : Px(0.0075, 0.6);
            Color colour;
            if (!Idle && nk <= n) colour = Alpha(Mix(HeatColor(nk), WhiteHot, k == (int)Math.Floor(n * 40) ? 0.75 : 0), 0.95 * TierFlash);
            else if (nk >= RedZoneStart) colour = Alpha(red, major ? 0.85 : 0.6);
            else colour = Alpha(Colors.White, major ? 0.5 : 0.24);
            if (sweep >= 0) colour = Mix(colour, Colors.White, 0.35 * Math.Exp(-90 * Math.Pow(nk - (-0.15 + 1.3 * sweep), 2)));
            var angle = Dial(nk);
            dc.DrawLine(Stroke(colour, width, PenLineCap.Round), At(0.445 * S, angle), At(0.445 * S - length, angle));
        }
        // 5. The trace: an arc at r 0.366 S from 0 to the needle, fading in along it.
        if (!Idle && n > 0.01 && !thin)
            GradientArc(dc, 0.366 * S, Dial(0), Dial(n), Px(0.011, 0.9), t => Alpha(HeatColor(t * n), (0.3 + 0.7 * t) * 0.7), 8);
        // 6. Stop pins.
        foreach (var pin in new[] { -0.034, 1.034 })
            dc.DrawEllipse(Fill(Alpha(Colors.White, 0.32)), null, At(0.405 * S, Dial(pin)), Px(0.011, 0.6), Px(0.011, 0.6));
        // 8. The wake: a wedge trailing the needle while it turns quickly.
        var omega = Math.Abs(_nv) * 270;
        if (Soft && omega > 12 && !thin)
        {
            var trail = Math.Min(55, 4 + 0.085 * omega);
            var from = _nv > 0 ? Dial(n) - trail : Dial(n);
            Arc(dc, 0.33 * S, from, from + trail, Stroke(Alpha(HeatColor(_h), 0.22), 0.2 * S));
        }
        // 9. The needle: a tapered blade from the counterweight through the pivot to a round tip at r 0.44 S.
        var needleAngle = Dial(n);
        var fill = Idle ? Alpha(Rgb(0x9EA8BA), 0.75) : Mix(HeatColor(_h), WhiteHot, 0.05 + 0.45 * _o);
        var tip = At(0.44 * S, needleAngle);
        var tail = At(-0.09 * S, needleAngle);
        if (!Idle && Soft) Glow(dc, tip, Px(0.11 + (_tipFlare > 0 ? 0.0175 * 4 : 0), 3), fill, (0.45 + 0.35 * _h) * (Level == SpeedIntensity.Max ? 1.25 : 1) * 0.8);
        var rad = needleAngle * Math.PI / 180;
        var (nx, ny) = (-Math.Sin(rad), Math.Cos(rad));
        var baseHalf = Px(0.031, 1.4);
        var tipHalf = Px(0.006, 0.5);
        var blade = new StreamGeometry();
        using (var g = blade.Open())
        {
            g.BeginFigure(new Point(tail.X + nx * baseHalf, tail.Y + ny * baseHalf), true, true);
            g.LineTo(new Point(_c.X + nx * baseHalf, _c.Y + ny * baseHalf), true, false);
            g.LineTo(new Point(tip.X + nx * tipHalf, tip.Y + ny * tipHalf), true, false);
            g.LineTo(new Point(tip.X - nx * tipHalf, tip.Y - ny * tipHalf), true, false);
            g.LineTo(new Point(_c.X - nx * baseHalf, _c.Y - ny * baseHalf), true, false);
            g.LineTo(new Point(tail.X - nx * baseHalf, tail.Y - ny * baseHalf), true, false);
        }
        blade.Freeze();
        dc.DrawGeometry(Fill(fill), null, blade);
        dc.DrawLine(Stroke(Alpha(WhiteHot, 0.75), Px(0.0045, 0.4)), At(0.21 * S, needleAngle), tip);
        if (_tipFlare > 0) Glow(dc, tip, Px(0.06, 2), WhiteHot, 0.7 * (_tipFlare / 0.35) * _waveStrength);
        // 11. The hub: a disc of radius 0.235 S with a chrome bezel.
        var hub = new LinearGradientBrush(Alpha(Rgb(0x262C3C), 0.95), Alpha(Rgb(0x0C0E14), 0.95), 90); hub.Freeze();
        var bezel = new LinearGradientBrush([new GradientStop(Alpha(Colors.White, 0.42), 0), new GradientStop(Alpha(Colors.White, 0.1), 0.5), new GradientStop(Alpha(Colors.White, 0.22), 1)], 45); bezel.Freeze();
        var bezelPen = new Pen(bezel, Px(0.013, 0.8)); bezelPen.Freeze();
        dc.DrawEllipse(hub, bezelPen, _c, 0.235 * S, 0.235 * S);
    }
}
