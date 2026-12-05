using System.Windows;
using System.Windows.Media;
using DeckIsland.Core;
using DeckIsland.Core.AgentSpeed;

namespace DeckIsland;

// Sparks, embers, bubbles and the jagged bolts the styles share (DESIGN 2 layer 5, 2.1 electric arcs, 2a lightning).
internal sealed partial class SpeedOrb
{
    private const int Spark = 0, Ember = 1, Bubble = 2, Mote = 3, Droplet = 4, Pop = 5;

    private sealed class Particle
    {
        public double X, Y, Vx, Vy, Ay, Drag, Age, Life, Size, Seed;
        public int Kind;
        public Color Colour;
    }

    private sealed class Bolt
    {
        public Point From, To;
        public Point[] Path = [];
        public double Age, Life, Reshape, Jitter, Core, Glow;
        public int Segments;
        public Color Colour = WhiteHot, CoreColour = WhiteHot;
    }

    private double _emit;

    private Particle? Add(int kind, Point at, double angleDeg, double speedS, double life, double size, Color colour)
    {
        if (_particles.Count >= ParticleCap) return null;
        var a = angleDeg * Math.PI / 180;
        var p = new Particle { Kind = kind, X = at.X, Y = at.Y, Vx = Math.Cos(a) * speedS * S, Vy = Math.Sin(a) * speedS * S, Life = life, Size = Math.Max(0.7, size), Colour = colour, Seed = Rand(0, 100) };
        _particles.Add(p);
        return p;
    }

    // Particles per second turned into a count for this frame.
    private int Emit(double ratePerSecond, double dt)
    {
        _emit += ratePerSecond * dt;
        var n = (int)_emit;
        _emit -= n;
        return n;
    }

    // The new peak's burst: gold sparks outward from radius r (fraction of S).
    private void Burst(int count, double r)
    {
        for (var i = 0; i < count * Lod; i++)
        {
            var angle = Rand(0, 360);
            Add(Spark, At(r * S, angle), angle, Rand(0.5, 1.8), Rand(0.7, 1.6), Rand(1.2, 2.8), Rng.NextDouble() < 0.3 ? Rgb(0xFFD159) : WhiteHot);
        }
    }

    private void StepParticles(double dt)
    {
        for (var i = _particles.Count - 1; i >= 0; i--)
        {
            var p = _particles[i];
            p.Age += dt;
            p.Vy += p.Ay * S * dt;
            var drag = Math.Exp(-p.Drag * dt);
            p.Vx *= drag; p.Vy *= drag;
            p.X += p.Vx * dt; p.Y += p.Vy * dt;
            var far = Math.Sqrt((p.X - _c.X) * (p.X - _c.X) + (p.Y - _c.Y) * (p.Y - _c.Y)) > 0.74 * S;
            if (p.Age >= p.Life || far && p.Kind is Spark or Ember) _particles.RemoveAt(i);
        }
        for (var i = _bolts.Count - 1; i >= 0; i--)
        {
            var b = _bolts[i];
            b.Age += dt; b.Reshape -= dt;
            if (b.Age >= b.Life) { _bolts.RemoveAt(i); continue; }
            if (b.Reshape <= 0) { b.Reshape = 0.05; b.Path = Jagged(b.From, b.To, b.Segments, b.Jitter); }
        }
    }

    // A polyline from a to b with perpendicular jitter ±jitter·S·sin(πu).
    private Point[] Jagged(Point a, Point b, int segments, double jitter)
    {
        var path = new Point[segments + 1];
        var (dx, dy) = (b.X - a.X, b.Y - a.Y);
        var length = Math.Max(0.001, Math.Sqrt(dx * dx + dy * dy));
        var (nx, ny) = (-dy / length, dx / length);
        for (var i = 0; i <= segments; i++)
        {
            var u = i / (double)segments;
            var j = i == 0 || i == segments ? 0 : Rand(-1, 1) * jitter * S * Math.Sin(Math.PI * u);
            path[i] = new Point(a.X + dx * u + nx * j, a.Y + dy * u + ny * j);
        }
        return path;
    }

    private void AddBolt(Point from, Point to, int segments, double jitter, double life, Color glow, Color core, double width)
    {
        if (_bolts.Count >= (Level == SpeedIntensity.Max ? 4 : 3)) return;
        _bolts.Add(new Bolt { From = from, To = to, Segments = segments, Jitter = jitter, Life = life, Colour = glow, CoreColour = core, Glow = width, Reshape = 0, Path = Jagged(from, to, segments, jitter) });
    }

    private void DrawParticles(DrawingContext dc)
    {
        foreach (var p in _particles)
        {
            var t = p.Age / p.Life;
            var dist = Math.Sqrt((p.X - _c.X) * (p.X - _c.X) + (p.Y - _c.Y) * (p.Y - _c.Y));
            var edge = 1 - Smooth(0.64 * S, 0.74 * S, dist);
            if (edge <= 0.01) continue;
            var at = new Point(p.X, p.Y);
            switch (p.Kind)
            {
                case Spark:
                {
                    var speed = Math.Sqrt(p.Vx * p.Vx + p.Vy * p.Vy);
                    var tail = Math.Clamp(0.06 * speed / (0.12 * S), 0.02, 0.06);
                    var colour = Mix(HeatColor(_h), WhiteHot, 1 - t);
                    var alpha = (1 - t) * edge * (0.25 + 0.75 * Math.Min(1, speed / (0.12 * S)));
                    var back = new Point(p.X - p.Vx * tail, p.Y - p.Vy * tail);
                    dc.DrawLine(Stroke(Alpha(p.Colour == default ? colour : Mix(p.Colour, colour, 0.4), alpha), p.Size * 0.75, PenLineCap.Round), back, at);
                    dc.DrawEllipse(Fill(Alpha(WhiteHot, alpha * 0.8)), null, at, p.Size * 0.28, p.Size * 0.28);
                    break;
                }
                case Ember:
                {
                    var r = p.Size * (0.55 + 0.45 * Math.Sin(18 * _time + p.Seed));
                    Glow(dc, at, 2.2 * Math.Max(0.6, r), Mix(HeatColor(Math.Max(0.6, _h)), WhiteHot, 0.3), (1 - t) * edge * 0.9);
                    break;
                }
                case Bubble:
                    dc.DrawEllipse(null, Stroke(Alpha(Colors.White, 0.5 * (1 - t * 0.4)), 0.5), at, p.Size, p.Size);
                    dc.DrawEllipse(Fill(Alpha(Colors.White, 0.55)), null, new Point(p.X - p.Size * 0.3, p.Y - p.Size * 0.3), p.Size * 0.22, p.Size * 0.22);
                    break;
                case Mote:
                    Glow(dc, at, p.Size * 2, Mix(p.Colour, WhiteHot, 0.9), 0.95 * (1 - t * 0.6));
                    break;
                case Droplet:
                    dc.DrawEllipse(Fill(Alpha(p.Colour, 0.9)), null, at, p.Size, p.Size);
                    break;
                case Pop:
                    dc.DrawEllipse(null, Stroke(Alpha(Colors.White, 0.5 * (1 - t)), 0.5), at, p.Size * (1 + 1.5 * t), p.Size * (1 + 1.5 * t));
                    break;
            }
        }
    }

    // Three strokes as in the spec: a wide faint glow, a body, a thin core.
    private void DrawBolts(DrawingContext dc)
    {
        foreach (var b in _bolts)
        {
            var fade = b.Age < b.Life * 0.2 ? 1 : 1 - (b.Age - b.Life * 0.2) / (b.Life * 0.8);
            if (b.Path.Length < 2 || fade <= 0.02) continue;
            var geometry = new StreamGeometry();
            using (var g = geometry.Open())
            {
                g.BeginFigure(b.Path[0], false, false);
                g.PolyLineTo(b.Path[1..], true, true);
            }
            geometry.Freeze();
            dc.DrawGeometry(null, Stroke(Alpha(b.Colour, 0.28 * fade), Px(b.Glow * 2.2, 1.6), PenLineCap.Round), geometry);
            dc.DrawGeometry(null, Stroke(Alpha(b.Colour, 0.75 * fade), Px(b.Glow * 0.8, 0.8), PenLineCap.Round), geometry);
            dc.DrawGeometry(null, Stroke(Alpha(b.CoreColour, 0.95 * fade), Px(b.Glow * 0.33, 0.45), PenLineCap.Round), geometry);
        }
    }
}
