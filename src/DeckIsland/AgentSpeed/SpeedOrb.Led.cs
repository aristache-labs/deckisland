using System.Windows;
using System.Windows.Media;
using DeckIsland.Core;
using DeckIsland.Core.AgentSpeed;
using DeckIsland.Core;

namespace DeckIsland;

// `led` (DESIGN 2, 2.1): 36 segments over 270°, a comet, a tip flare, flowing energy, sparks, embers and electric arcs.
internal sealed partial class SpeedOrb
{
    private const int Segments = 36;
    private double _arcTimer;

    private void StepLed(double dt)
    {
        if (!Standard || Idle) return;
        var lit = Dial(_h);
        // Sparks from boost upward, from the leading segment and along the lit arc.
        if (_h >= 0.45)
            for (var i = Emit(120 * ((_h - 0.45) / 0.55) * 1.6 * Lvl * Lod, dt); i > 0; i--)
            {
                var angle = Rng.NextDouble() < 0.4 ? lit : Rand(Dial(0), lit);
                Add(Spark, At(0.41 * S, angle), angle + Rand(-20, 60), Rand(0.3, 0.9) * (1 + 0.8 * _o) * 1.3, Rand(0.5, 1.2), Rand(1.2, 2.8), WhiteHot);
            }
        // Embers at the redline rise from the upper half of the ring.
        if (_tier == SpeedTier.Redline)
            for (var i = Emit(90 * Math.Max(_o, 0.3) * 1.4 * Lvl * Lod, dt); i > 0; i--)
            {
                var angle = Rand(180, 360);
                var p = Add(Ember, At(0.42 * S, angle), -90 + Rand(-30, 30), Rand(0.08, 0.2), Rand(0.5, 1.2), Rand(1.2, 3), WhiteHot);
                if (p is not null) { p.Ay = -0.1; p.Drag = 0.5; }
            }
        // Electric arcs in the redline tier: from a lit point out to 0.50–0.60 S.
        if (_tier == SpeedTier.Redline)
        {
            _arcTimer -= dt;
            if (_arcTimer <= 0)
            {
                _arcTimer = (0.28 - 0.2 * _o) / Lvl * Rand(0.5, 1.5);
                var angle = Rand(Dial(0), lit);
                var to = angle + Rand(-26, 26);
                AddBolt(At(0.41 * S, angle), At(Rand(0.5, 0.6) * S, to), 10, 0.0225, Rand(0.09, 0.19), Mix(HeatColor(_h), Rgb(0xBFD9FF), 0.5), Colors.White, 0.022);
            }
        }
    }

    private bool StyleMoving() => OrbStyle switch
    {
        SpeedStyle.Needle => NeedleMoving(),
        SpeedStyle.Liquid => LiquidMoving(),
        SpeedStyle.Reactor => ReactorMoving(),
        _ => false
    };

    private void DrawLed(DrawingContext dc)
    {
        var r = 0.41 * S;
        var thick = Px(0.075, 2.4);
        var act = Smooth(0, 0.08, _h);
        var lit = _h * Segments;
        var step = 270.0 / Segments;
        var sweep = IdleSweep();
        var shimmer = _tier == SpeedTier.Redline && Standard;
        for (var i = 0; i < Segments; i++)
        {
            var on = Math.Clamp(lit - i, 0, 1);
            var a0 = Dial(0) + i * step + 1.1;
            var a1 = Dial(0) + (i + 1) * step - 1.1;
            Color colour;
            if (on <= 0)
            {
                // Unlit: white 7 %; the idle sign of life brightens a band travelling along them.
                var band = sweep < 0 ? 0 : 0.35 * Math.Exp(-90 * Math.Pow((i / (double)Segments) - (-0.15 + 1.3 * sweep), 2));
                colour = Alpha(Colors.White, 0.1 + band);
            }
            else
            {
                var heat = HeatColor(i / (Segments - 1.0));
                var flow = Standard ? Math.Pow(1 - Frac(2.2 * i / Segments - _flow), 9) * act * (0.5 + 0.9 * _h) : 0;
                colour = Mix(heat, WhiteHot, 0.75 * flow);
                var bright = on * TierFlash * (1 + 0.9 * flow) * (shimmer ? Rand(0.75, 1) : 1);
                colour = Alpha(colour, Math.Min(1, 0.35 + 0.65 * bright));
                if (i == (int)Math.Ceiling(lit) - 1 && !Idle) colour = Alpha(WhiteHot, 1);
            }
            dc.DrawLine(Stroke(colour, thick), At(r, a0), At(r, a1));
        }
        if (!Idle)
        {
            // The outer glow of the lit arc (30 % stronger than v1.3), pulsing at the redline, and the leading segment's bloom.
            var tip = Dial(Math.Min(1, _h));
            var pulse = _tier == SpeedTier.Redline ? 0.7 + 0.3 * Math.Sin(_time * 8) : 1;
            if (Soft) GlowArc(dc, r + 0.02 * S, Dial(0), tip, thick * 0.6, HeatColor(_h), 0.55 * pulse * _h, Px(0.03, 1.2));
            Glow(dc, At(r, tip), Px(0.12, 3), WhiteHot, 0.55);
            // Four tick dots just outside the arc mark the tier thresholds.
            foreach (var n in new[] { 0.0, 0.32, 0.555, 0.8415 })
                dc.DrawEllipse(Fill(Alpha(Colors.White, _h >= n ? 0.7 : 0.25)), null, At(r + thick * 0.9 + 1.4, Dial(n)), Px(0.012, 0.6), Px(0.012, 0.6));
            if (Soft) Comets(dc, r + thick * 0.9 + 1);
            if (Standard && _h >= 0.5) TipFlare(dc, At(r, tip), Dial(Math.Min(1, _h)));
        }
    }

    private static double Frac(double x) => x - Math.Floor(x);

    // Layer 4: a 40° (+60° h) gradient arc travelling just outside the gauge; from h > 0.55 a second one half a turn behind.
    private void Comets(DrawingContext dc, double radius)
    {
        var tail = 40 + 60 * _h;
        var alpha = 0.25 + 0.6 * _h;
        void One(double offsetTurns, double strength)
        {
            var head = Dial(0) + 360 * Frac(_comet + offsetTurns);
            GradientArc(dc, radius, head - tail, head, Px(0.025, 1.2), t => Alpha(Mix(HeatColor(_h), WhiteHot, t * t * t), alpha * strength * t), 10, PenLineCap.Round);
        }
        One(0, 1);
        if (_h > 0.55) One(0.5, 0.7);
    }

    // From h ≥ 0.5 a four-pointed star on the leading segment.
    private void TipFlare(DrawingContext dc, Point at, double angle)
    {
        var amount = Smooth(0.5, 0.85, _h) * (0.55 + 0.9 * _o) * Lvl;
        var length = Px(0.1 + 0.16 * _o, 2.5) * Math.Min(1.4, amount + 0.4);
        var radians = angle * Math.PI / 180;
        var (tx, ty) = (-Math.Sin(radians), Math.Cos(radians));
        var (nx, ny) = (Math.Cos(radians), Math.Sin(radians));
        var pen = Stroke(Alpha(WhiteHot, Math.Min(0.9, 0.9 * amount)), Px(0.008, 0.6), PenLineCap.Round);
        dc.DrawLine(pen, new Point(at.X - tx * length, at.Y - ty * length), new Point(at.X + tx * length, at.Y + ty * length));
        dc.DrawLine(pen, new Point(at.X - nx * length * 0.7, at.Y - ny * length * 0.7), new Point(at.X + nx * length * 0.7, at.Y + ny * length * 0.7));
    }

    // A style change or a first drawing: the styles' springs start at their targets, never at zero.
    private void SnapStyle()
    {
        _h = _hRaw; _o = _oRaw; _hv = _ov = 0;
        SnapNeedle(); SnapLiquid(); SnapReactor();
    }

    // A completed response: the style's accent on top of the shared wave.
    private void PulseStyle()
    {
        switch (OrbStyle)
        {
            case SpeedStyle.Needle: _tipFlare = 0.35; break;
            case SpeedStyle.Liquid: LiquidDroplet(); break;
            case SpeedStyle.Reactor: _kick += 0.25 * _waveStrength; _flare = 0; break;
        }
    }

    private void PeakStyle()
    {
        switch (OrbStyle)
        {
            case SpeedStyle.Needle: _sweepAge = 0; break;
            case SpeedStyle.Liquid: _surge = 0.9; break;
            case SpeedStyle.Reactor: _lockAge = 0; break;
        }
    }

    public void Snap() { SnapStyle(); InvalidateVisual(); }
}
