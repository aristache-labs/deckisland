using System.Windows;
using System.Windows.Media;
using DeckIsland.Core;
using DeckIsland.Core.AgentSpeed;
using DeckIsland.Core;

namespace DeckIsland;

// `reactor` (DESIGN 2a.4) and `minimal` (2a.5).
internal sealed partial class SpeedOrb
{
    private double _angA, _angB, _angC, _psi, _kick, _flare = Never, _lockAge = Never, _lightning;

    private void SnapReactor() { _kick = 0; }

    private bool ReactorMoving() => Math.Abs(_kick) > 0.01 || _flare < 0.4 || _lockAge < 0.6 || Soft && !Idle;

    private void StepReactor(double dt)
    {
        _flare += dt; _lockAge += dt;
        _kick *= Math.Exp(-dt / 0.5);
        if (!Soft) return;
        var h13 = Math.Pow(_h, 1.3);
        // Rotor speeds in rev/s, integrated as angles.
        _angA += 360 * dt * (0.03 + 0.45 * h13 + 0.35 * _o + _kick);
        _angB -= 360 * dt * (0.02 + 0.30 * h13 + 0.25 * _o + 0.6 * _kick);
        _angC += 360 * dt * (0.05 + 1.1 * h13 + 0.7 * _o + 1.2 * _kick);
        _psi += 2 * Math.PI * dt * (0.15 + 1.4 * _h + 0.6 * _o);
        if (Standard && _tier == SpeedTier.Redline)
        {
            _lightning -= dt;
            if (_lightning <= 0)
            {
                _lightning = 1 / ((1.5 + 6 * _o) * Lvl) * Rand(0.5, 1.5);
                var angle = Rand(0, 360);
                if (_o > 0.3 && Rng.NextDouble() < 0.4)
                    AddBolt(At(0.437 * S, angle), At(Rand(0.56, 0.66) * S, angle + Rand(-20, 20)), 8, 0.048, Rand(0.09, 0.18), HeatColor(0.92), WhiteHot, 0.03);
                else
                    AddBolt(At(0.306 * S, angle), At(0.425 * S, angle + Rand(-29, 29)), 8, 0.048, Rand(0.09, 0.18), HeatColor(0.92), WhiteHot, 0.03);
            }
        }
    }

    private void DrawReactor(DrawingContext dc)
    {
        var thin = S < 48;
        var gold = _lockAge < 0.57 ? Math.Max(0, 1 - Math.Abs(_lockAge / 0.42 - 1) / 0.35) : 0;
        var head = Mix(Mix(HeatColor(_h), Hot, 0.4 * _o), Gold, gold);
        // 2. The stator: a full ring and 24 notches (4 on a small orb).
        dc.DrawEllipse(null, Stroke(Alpha(Colors.White, 0.1), Px(0.006, 0.6)), _c, 0.468 * S, 0.468 * S);
        var notches = thin ? 4 : 24;
        for (var i = 0; i < notches; i++)
        {
            var angle = 360.0 * i / notches;
            var major = !thin && i % 6 == 0;
            dc.DrawLine(Stroke(Alpha(Colors.White, major ? 0.3 : 0.12), Px(0.005, 0.5)), At(0.456 * S, angle), At(0.474 * S, angle));
        }
        // 3. Unlit tracks under rotors A and C.
        dc.DrawEllipse(null, Stroke(Alpha(Colors.White, 0.07), Px(0.024, 1.8)), _c, 0.425 * S, 0.425 * S);
        dc.DrawEllipse(null, Stroke(Alpha(Colors.White, 0.07), Px(0.009, 0.8)), _c, 0.338 * S, 0.338 * S);
        // 4. The corona: radial gradient r 0.30 → 0.40 S, breathing, with a pulse flare.
        if (!Idle)
        {
            var breathe = Soft ? 1 + 0.15 * Math.Sin(_time * 2 * Math.PI * (0.3 + 1.7 * _h)) : 1;
            var flare = _flare < 0.35 ? 0.25 * (1 - _flare / 0.35) : 0;
            var colour = Mix(HeatColor(_h), WhiteHot, 0.2 * _o);
            var corona = new RadialGradientBrush([new GradientStop(Alpha(colour, 0), 0.7), new GradientStop(Alpha(colour, (0.10 + 0.42 * _h) * breathe * (Level == SpeedIntensity.Max ? 1.2 : 1) + flare), 0.85), new GradientStop(Alpha(colour, 0), 1)]) { RadiusX = 0.5, RadiusY = 0.5 };
            corona.Freeze();
            dc.DrawEllipse(corona, null, _c, 0.45 * S, 0.45 * S);
        }
        // 5. Rotor A: three arcs 120° apart, 20° + 90° h + 10° o long, a gradient from the tail to the head.
        var lengthA = Idle ? 12 : Math.Min(120, 20 + 90 * _h + 10 * _o);
        var tailAlpha = 0.25;
        for (var k = 0; k < 3; k++)
        {
            var end = _angA + 120 * k;
            if (Idle) { Arc(dc, 0.425 * S, end - lengthA, end, Stroke(Alpha(Slate, 0.38), Px(0.024 * 0.6, 1.4), PenLineCap.Round)); continue; }
            if (Soft) GlowArc(dc, 0.425 * S, end - lengthA, end, Px(0.024, 1.8), head, 0.4, Px(0.015, 0.8));
            GradientArc(dc, 0.425 * S, end - lengthA, end, Px(0.024, 1.8), t => Mix(Alpha(HeatColor(_h), tailAlpha), head, t), Math.Max(3, (int)(lengthA / 12)), PenLineCap.Round);
        }
        // 6. Rotor B: 24 coils (12 on a small orb) of 7.5°, three bright bands running against them.
        var coils = thin ? 12 : 24;
        var coilLength = thin ? 13 : 7.5;
        for (var i = 0; i < coils; i++)
        {
            var theta = _angB + 360.0 * i / coils;
            var e = Idle ? 0.25 : 0.18 + 0.82 * Math.Pow(0.5 + 0.5 * Math.Cos(3 * theta * Math.PI / 180 - _psi), 2.2) * (0.35 + 0.65 * _h);
            var colour = Idle ? Slate : Mix(HeatColor(_h), Hot, e > 0.75 ? (e - 0.75) * 2 : 0);
            Arc(dc, 0.383 * S, theta, theta + coilLength, Stroke(Alpha(colour, e), Px(0.018, 1.3)));
        }
        // 7. Rotor C: two arcs 180° apart, 14° + 130° h + 20° o long (≤ 175°), thin and fastest.
        var lengthC = Idle ? 10 : Math.Min(175, 14 + 130 * _h + 20 * _o);
        for (var k = 0; k < 2; k++)
        {
            var end = _angC + 180 * k;
            if (Idle) { Arc(dc, 0.338 * S, end - lengthC, end, Stroke(Alpha(Slate, 0.38), Px(0.009, 0.8))); continue; }
            GradientArc(dc, 0.338 * S, end - lengthC, end, Px(0.009, 1), t => Mix(Alpha(HeatColor(_h), tailAlpha), head, t), Math.Max(3, (int)(lengthC / 14)), PenLineCap.Round);
        }
        // 9. The pulse flare: a ring from r 0.30 to 0.50 S in 0.32 s.
        if (_flare < 0.32)
        {
            var t = _flare / 0.32;
            var r = (0.30 + 0.20 * (1 - Math.Pow(1 - t, 3))) * S;
            dc.DrawEllipse(null, Stroke(Alpha(HeatColor(_waveHeat), 0.55 * (1 - t)), Px(0.012 * (1 - t), 0.5)), _c, r, r);
        }
        // 10. The core window with its rim.
        var core = new RadialGradientBrush(Alpha(Rgb(0x181C28), 0.97), Alpha(Rgb(0x080A0F), 0.97)) { RadiusX = 0.5, RadiusY = 0.5 }; core.Freeze();
        var rim = Idle ? Alpha(Colors.White, 0.16) : Alpha(head, 0.6 + 0.4 * _h);
        if (!Idle && Soft) Glow(dc, _c, 0.3 * S + Px(0.03, 1.5), head, 0.3 * _h);
        dc.DrawEllipse(core, Stroke(rim, Px(0.009, 0.8)), _c, 0.30 * S, 0.30 * S);
    }

    // `minimal`: a track and one progress ring; the first lap fills to the redline, a second lap runs over it beyond.
    private void DrawMinimal(DrawingContext dc)
    {
        var w = Math.Max(2.5, 0.034 * S);
        var radius = 0.425 * S;
        dc.DrawEllipse(null, Stroke(Alpha(Colors.White, 0.08), w), _c, radius, radius);
        if (Idle && _h < 0.004) return;
        var tint = _peakAge < 0.7 ? Math.Sin(Math.PI * _peakAge / 0.7) : 0;
        var label = Mix(HeatColor(_h), Gold, tint);
        var p = Math.Clamp(_h + _o, 0, 2);
        var first = Math.Min(1, p);
        var breathe = _tier == SpeedTier.Redline && Soft ? 0.5 + 0.5 * Math.Sin(_time * 2 * Math.PI) : 0;
        if (Standard && _h >= 0.45)
            GlowArc(dc, radius, -90, -90 + 360 * first, w, label, (0.35 + 0.35 * breathe) * (Level == SpeedIntensity.Max ? 1.3 : 1) + (_waveAge < 0.4 ? 0.3 : 0), Math.Max(1, (0.0125 + 0.0125 * breathe) * S));
        GradientArc(dc, radius, -90, -90 + 360 * first, w, t => Mix(Darken(label, 0.28), label, t), Math.Max(4, (int)(first * 24)), PenLineCap.Round);
        if (p > 1) Arc(dc, radius, -90, -90 + 360 * (p - 1), Stroke(label, w, PenLineCap.Round));
        if (_tier == SpeedTier.Redline || _waveAge < 0.4)
        {
            var headAngle = -90 + 360 * (p > 1 ? p - 1 : first);
            dc.DrawEllipse(Fill(Mix(label, WhiteHot, 0.6)), null, At(radius, headAngle), 0.32 * w * (0.6 + 0.4 * breathe), 0.32 * w * (0.6 + 0.4 * breathe));
        }
    }
}
