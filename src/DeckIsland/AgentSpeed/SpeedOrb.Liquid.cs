using System.Windows;
using System.Windows.Media;
using DeckIsland.Core;
using DeckIsland.Core.AgentSpeed;
using DeckIsland.Core;

namespace DeckIsland;

// `liquid` (DESIGN 2a.3): a glass sphere of glowing liquid with a sloshing surface, rising motes and bubbles, and a boil at the redline.
internal sealed partial class SpeedOrb
{
    private double _level, _levelV, _amp, _ampV, _p1, _p2, _p3, _p4, _surge, _dropY = Never, _dropAge = Never, _ripple = Never;
    private double _dropX;

    private double LevelTarget => Idle ? 0.08 : 0.08 + 0.74 * _hRaw + 0.06 * _oRaw;

    private void SnapLiquid() { _level = LevelTarget; _levelV = 0; _amp = 0; _ampV = 0; }

    private bool LiquidMoving() => Math.Abs(_level - LevelTarget) > 0.002 || Math.Abs(_levelV) > 0.005 || _surge > 0.01 || _dropAge < 2 || _ripple < 1.5 || Soft && !Idle;

    private void StepLiquid(double dt)
    {
        _ripple += dt;
        _surge = Math.Max(0, _surge - dt * 1.2);
        // The level through an underdamped spring (0.75 Hz, damping 0.62: a gentle slosh); Off: critically damped.
        var target = LevelTarget + (_surge > 0 ? 0.1 * _surge : 0);
        if (Soft)
        {
            var omega = 2 * Math.PI * 0.75;
            var steps = Math.Max(1, (int)Math.Ceiling(dt * 240));
            var h = dt / steps;
            for (var i = 0; i < steps; i++) { _levelV += (omega * omega * (target - _level) - 2 * 0.62 * omega * _levelV) * h; _level += _levelV * h; }
        }
        else { Spring(ref _level, ref _levelV, target, dt); }
        _level = Math.Clamp(_level, 0, 1);
        // Wave amplitude (0.004 + 0.02 h + 0.018 o) S through a spring; Soft × 0.6; Off 0.
        var amp = !Soft ? 0 : (Idle ? 0.002 : 0.004 + 0.02 * _h + 0.018 * _o) * (Standard ? 1 : 0.6);
        Spring(ref _amp, ref _ampV, amp, dt);
        _p1 += dt * (0.25 + 0.5 * _h + 0.3 * _o) * 2 * Math.PI;
        _p2 += dt * (0.4 + 0.8 * _h + 0.4 * _o) * 2 * Math.PI;
        _p3 += dt * (0.9 + 1.6 * _h) * 2 * Math.PI;
        _p4 += dt * 3.1 * 2 * Math.PI;
        if (!Soft || Idle) { UpdateLiquidParticles(dt); return; }
        // Motes and bubbles rise from near the bottom; hot ones are luminous motes.
        var maxAlive = Standard ? (S < 120 ? 16 : 32) : 6;
        var rate = Standard ? 1.5 + 12 * _h + (_tier == SpeedTier.Redline ? 6 + 10 * _o : 0) : 0.6 + 3 * _h;
        for (var i = Emit(rate * (Level == SpeedIntensity.Max ? 1.6 : 1), dt); i > 0 && _particles.Count(p => p.Kind is Bubble or Mote) < maxAlive; i--)
        {
            var hot = Smooth(0.35, 0.9, _h);
            var x = _c.X + Rand(-0.6, 0.6) * 0.455 * S;
            var p = Add(Rng.NextDouble() < hot ? Mote : Bubble, new Point(x, _c.Y + 0.4 * S), -90, (0.08 + 0.35 * _h + 0.25 * _o) * Rand(0.7, 1.3), 4, (0.006 + 0.01 * _h) * S * Rand(0.6, 1.4), HeatColor(_h));
            if (p is not null) p.Ay = -(0.12 + 0.2 * _h);
        }
        UpdateLiquidParticles(dt);
    }

    private void UpdateLiquidParticles(double dt)
    {
        _dropAge += dt;
        if (_dropAge < 2)
        {
            _dropY += 2.6 * S * dt * _dropAge * 4 * 0.1 + 0.9 * S * dt;
            if (_dropY >= SurfaceY(_dropX)) { _dropAge = Never; _ripple = 0; if (Standard) for (var i = 0; i < 4; i++) Splash(_dropX); else Bubbles(2); }
        }
        for (var i = _particles.Count - 1; i >= 0; i--)
        {
            var p = _particles[i];
            if (p.Kind is Bubble or Mote)
            {
                p.X += Math.Sin(_time * 2 * Math.PI * 2.3 + p.Seed) * 0.006 * S * dt * 8;
                if (p.Y <= SurfaceY(p.X) + 1) { _particles.RemoveAt(i); _particles.Add(new Particle { Kind = Pop, X = p.X, Y = p.Y, Life = 0.25, Size = Math.Max(0.8, p.Size) }); }
            }
            else if (p.Kind == Droplet && p.Y >= SurfaceY(p.X) && p.Age > 0.1) _particles.RemoveAt(i);
        }
    }

    private void Splash(double x)
    {
        var p = Add(Droplet, new Point(x, SurfaceY(x)), -90 + Rand(-25, 25), Rand(0.35, 0.7), 2, Px(Rand(0.006, 0.011), 0.7), HeatColor(_h));
        if (p is not null) p.Ay = 2.2;
    }

    private void Bubbles(int count)
    {
        for (var i = 0; i < count; i++) Add(Bubble, new Point(_c.X + Rand(-0.2, 0.2) * S, _c.Y + 0.38 * S), -90, 0.3, 3, Px(0.012, 0.8), Colors.White);
    }

    // The pulse accent: a teardrop appears above the surface and falls into it.
    private void LiquidDroplet()
    {
        if (_dropAge < 2) return;
        _dropX = _c.X + Rand(-0.15, 0.15) * S;
        _dropY = Math.Clamp(SurfaceY(_dropX) - 0.16 * S, _c.Y - 0.414 * S, _c.Y - 0.3 * S);
        _dropAge = 0;
    }

    private double MeanSurface => _c.Y + 0.455 * S - 0.91 * S * _level;

    private double SurfaceY(double x)
    {
        var u = x - _c.X;
        var a = _amp * S;
        var y = MeanSurface + a * (0.55 * Math.Sin(2 * Math.PI * u / (0.9 * S) + _p1) + 0.30 * Math.Sin(2 * Math.PI * u / (0.47 * S) - _p2) + 0.15 * Math.Sin(2 * Math.PI * u / (0.23 * S) + _p3));
        if (_tier == SpeedTier.Redline && Standard)
            y += 0.006 * S * (0.5 + 0.5 * _o) * Math.Sin(2 * Math.PI * u / (0.11 * S) + _p4) * (S < 120 ? 0.5 : 1);
        return y;
    }

    private void DrawLiquid(DrawingContext dc)
    {
        var inner = 0.455 * S;
        var liquid = Idle ? Slate : HeatColor(_h);
        var clip = new EllipseGeometry(_c, inner, inner); clip.Freeze();
        // 2. Volume shading: clear to 75 % of the radius, then dark at the edge.
        var shade = new RadialGradientBrush([new GradientStop(Alpha(Colors.Black, 0), 0.75), new GradientStop(Alpha(Colors.Black, 0.42), 1)])
        { Center = new Point(0.5 - 0.12, 0.5 - 0.16), GradientOrigin = new Point(0.5 - 0.12, 0.5 - 0.16), RadiusX = 0.5, RadiusY = 0.5 };
        shade.Freeze();
        dc.DrawEllipse(shade, null, _c, inner, inner);
        dc.PushClip(clip);
        // The liquid body: from the surface to the bottom, a vertical gradient.
        var alpha = Idle ? 0.4 : 0.46 + 0.10 * _h;
        var geometry = new StreamGeometry();
        var step = Math.Max(1, S / 24);
        using (var g = geometry.Open())
        {
            g.BeginFigure(new Point(_c.X - inner, _c.Y + inner + 1), true, true);
            for (var x = _c.X - inner; x <= _c.X + inner + step; x += step) g.LineTo(new Point(Math.Min(x, _c.X + inner), SurfaceY(x)), true, false);
            g.LineTo(new Point(_c.X + inner, _c.Y + inner + 1), true, false);
        }
        geometry.Freeze();
        var top = Math.Min(MeanSurface, _c.Y + 0.2 * S) - 0.04 * S;
        var fill = new LinearGradientBrush(Alpha(liquid, alpha + 0.12), Alpha(Darken(liquid, 0.62), alpha + 0.2), 90) { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(0, top), EndPoint = new Point(0, _c.Y + inner) };
        fill.Freeze();
        dc.DrawGeometry(fill, null, geometry);
        // The inner glow (kept low) and a spherical shade over the liquid.
        if (!Idle) Glow(dc, new Point(_c.X, Math.Max(MeanSurface + 0.08 * S, _c.Y + 0.38 * S)), 0.32 * S, Mix(liquid, WhiteHot, 0.25 + 0.45 * _o), (0.26 + 0.2 * _o) * (0.3 + 0.7 * _h));
        var sphere = new RadialGradientBrush([new GradientStop(Alpha(Colors.Black, 0), 0.35), new GradientStop(Alpha(Colors.Black, 0.5), 1)]) { RadiusX = 0.5, RadiusY = 0.5 };
        sphere.Freeze();
        dc.DrawEllipse(sphere, null, new Point(_c.X - 0.06 * S, _c.Y - 0.08 * S), inner * 1.1, inner * 1.1);
        // The light spill above the surface, in the liquid colour.
        if (!Idle) Glow(dc, new Point(_c.X, MeanSurface - 0.06 * S), 0.22 * S + inner * 0.4, liquid, 0.16 * (0.4 + 0.6 * _h));
        // Motes, bubbles, droplets and pops (clipped to the glass).
        DrawParticles(dc);
        // 8. The meniscus.
        var meniscus = Mix(liquid, WhiteHot, 0.45 + 0.5 * _o);
        var line = new StreamGeometry();
        using (var g = line.Open())
        {
            g.BeginFigure(new Point(_c.X - inner, SurfaceY(_c.X - inner)), false, false);
            for (var x = _c.X - inner + step; x <= _c.X + inner + step; x += step) g.LineTo(new Point(Math.Min(x, _c.X + inner), SurfaceY(x)), true, false);
        }
        line.Freeze();
        var tierWidth = (0.008 + 0.004 * _h) * S * TierFlash;
        if (Soft && !Idle) dc.DrawGeometry(null, Stroke(Alpha(meniscus, 0.25), Math.Max(1.5, tierWidth + 0.03 * S)), line);
        dc.DrawGeometry(null, Stroke(Idle ? Alpha(Colors.White, 0.28) : meniscus, Math.Max(0.8, tierWidth)), line);
        // Steam at the redline.
        dc.Pop();
        // 9. The glass: wall, bottom caustic, specular ellipse and rim glint.
        dc.DrawEllipse(null, Stroke(Alpha(Colors.White, 0.12), Px(0.006, 0.6)), _c, inner, inner);
        if (!Idle) Arc(dc, 0.475 * S, 55, 125, Stroke(Alpha(liquid, 0.35 * (0.3 + 0.7 * _h)), Px(0.02, 1)));
        var spec = new RadialGradientBrush(Alpha(Colors.White, 0.13), Alpha(Colors.White, 0)) { RadiusX = 0.5, RadiusY = 0.5 }; spec.Freeze();
        dc.PushTransform(new RotateTransform(-34, _c.X - 0.17 * S, _c.Y - 0.22 * S));
        dc.DrawEllipse(spec, null, new Point(_c.X - 0.17 * S, _c.Y - 0.22 * S), 0.1 * S, 0.06 * S);
        dc.Pop();
        Arc(dc, 0.42 * S, 200, 236, Stroke(Alpha(Colors.White, 0.22), Px(0.012, 0.8), PenLineCap.Round));
        // The peak's gold band rising from the bottom to the surface.
        if (_peakAge < 0.9)
        {
            dc.PushClip(clip);
            var band = _c.Y + inner - (_c.Y + inner - Math.Min(MeanSurface, _c.Y + inner)) * (_peakAge / 0.9);
            dc.DrawRectangle(Fill(Alpha(Gold, 0.45 * (1 - _peakAge / 0.9))), null, new Rect(_c.X - inner, band - 0.06 * S, 2 * inner, 0.12 * S));
            dc.Pop();
        }
    }
}
