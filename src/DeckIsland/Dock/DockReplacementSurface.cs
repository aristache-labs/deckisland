using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeckIsland.Core;

namespace DeckIsland;

// Normalized scene coordinates are shared by the preview and the monitor-local live capture.
internal sealed class DockPreviewScene
{
    private const int Width = 480, Height = 144;
    private readonly byte[] _image = new byte[Width * Height * 4];
    private readonly byte[] _blurred = new byte[Width * Height * 4];
    public ImageSource Image { get; } = null!;
    private byte[]? _frame;
    private int _width, _height;
    public bool Live { get; }
    // Where the bar's surface last sat in the window, so a bar drawn again starts its glass from there.
    public Point Origin { get; set; }
    public bool Ready => !Live || _frame is not null;
    public event Action? Changed;

    public DockPreviewScene() => Live = true;

    /// <summary>Takes the next picture of the desktop behind the bar; false when it is the same as the last, so nothing redraws.</summary>
    public bool SetFrame(BitmapSource? source)
    {
        if (source is null)
        {
            if (_frame is null) return false;
            _frame = null;
        }
        else
        {
            if (source.Format != PixelFormats.Bgr32)
                source = new FormatConvertedBitmap(source, PixelFormats.Bgr32, null, 0);
            _width = source.PixelWidth;
            _height = source.PixelHeight;
            int length = _width * _height * 4;
            if (_spare?.Length != length) _spare = new byte[length];
            source.CopyPixels(_spare, _width * 4, 0);
            if (_frame is not null && _frame.AsSpan().SequenceEqual(_spare)) return false;
            (_frame, _spare) = (_spare, _frame);
        }
        Changed?.Invoke();
        return true;
    }
    private byte[]? _spare;

    public DockPreviewScene(bool light)
    {
        for (int y = 0; y < Height; y++)
        for (int x = 0; x < Width; x++)
        {
            double band = (1 + Math.Sin(x * .085 + y * .21)) / 2;
            double glow = (1 + Math.Sin(x * .023 - y * .026)) / 2;
            Put(_image, (y * Width + x) * 4, light
                ? (177 + 49 * band, 191 + 49 * glow, 209 + 40 * band)
                : (12 + 30 * glow, 22 + 60 * band, 43 + 94 * glow));
        }

        for (int y = 0; y < Height; y++)
        for (int x = 0; x < Width; x++)
        {
            var a = Read(_image, x - 6, y - 6);
            var b = Read(_image, x - 6, y + 6);
            var c = Read(_image, x + 6, y - 6);
            var d = Read(_image, x + 6, y + 6);
            Put(_blurred, (y * Width + x) * 4,
                ((a.R + b.R + c.R + d.R) / 4, (a.G + b.G + c.G + d.G) / 4, (a.B + b.B + c.B + d.B) / 4));
        }

        var bitmap = BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Bgr32, null, _image, Width * 4);
        bitmap.Freeze();
        Image = bitmap;
    }

    public (double R, double G, double B) Sample(double x, double y, double frost)
    {
        if (_frame is { } frame)
        {
            int cx = (int)(x * _width), cy = (int)(y * _height);
            var pixel = Read(frame, cx, cy, _width, _height);
            if (frost <= 0) return pixel;
            var a = Read(frame, cx - 3, cy - 3, _width, _height);
            var b = Read(frame, cx + 3, cy - 3, _width, _height);
            var c = Read(frame, cx - 3, cy + 3, _width, _height);
            var d = Read(frame, cx + 3, cy + 3, _width, _height);
            return (Mix(pixel.R, (a.R+b.R+c.R+d.R)/4, frost), Mix(pixel.G, (a.G+b.G+c.G+d.G)/4, frost),
                Mix(pixel.B, (a.B+b.B+c.B+d.B)/4, frost));
        }
        int col = (int)(x * Width), row = (int)(y * Height);
        var sharp = Read(_image, col, row);
        if (frost <= 0) return sharp;
        var soft = Read(_blurred, col, row);
        return (Mix(sharp.R, soft.R, frost), Mix(sharp.G, soft.G, frost), Mix(sharp.B, soft.B, frost));
    }

    private static (double R, double G, double B) Read(byte[] pixels, int x, int y, int width = Width, int height = Height)
    {
        int at = (Math.Clamp(y, 0, height - 1) * width + Math.Clamp(x, 0, width - 1)) * 4;
        return (pixels[at + 2], pixels[at + 1], pixels[at]);
    }

    public static void Put(byte[] pixels, int at, (double R, double G, double B) rgb)
    {
        pixels[at] = (byte)Math.Clamp(Math.Round(rgb.B), 0, 255);
        pixels[at + 1] = (byte)Math.Clamp(Math.Round(rgb.G), 0, 255);
        pixels[at + 2] = (byte)Math.Clamp(Math.Round(rgb.R), 0, 255);
    }

    public static double Mix(double from, double to, double by) => from + (to - from) * by;
}

internal sealed class DockReplacementSurface(
    DockReplacementSettings settings, Grid desktop, DockPreviewScene scene,
    DockBarGlass glass, bool transparencyAllowed, Color tint, double radius) : FrameworkElement
{
    private (int, int, double, double, double, DockBarGlass, DockBarShape, DockEdge, int, int) _mapKey;
    private double[]? _readX, _readY, _rim, _splitX, _splitY;
    // Where the surface sits in the desktop, read after layout: inside OnRender, during the first arrange, the parents' offsets
    // are not set yet and TranslatePoint answers (0, 0), so the glass read the strip above the bar.
    // Starts where the last bar's surface was: a bar drawn again sits in the same place, so its first frame is right too.
    private Point _origin = scene.Origin;
    private bool _wired;

    protected override void OnVisualParentChanged(DependencyObject oldParent)
    {
        base.OnVisualParentChanged(oldParent);
        if (_wired) return;
        _wired = true;
        // Only while on screen: a bar that is drawn again drops its old surface, which must stop listening.
        Loaded += (_, _) => LayoutUpdated += FollowOrigin;
        Unloaded += (_, _) => LayoutUpdated -= FollowOrigin;
    }

    private void FollowOrigin(object? sender, EventArgs e)
    {
        if (!IsVisible || !IsDescendantOf(desktop)) return;
        var origin = TranslatePoint(new Point(), desktop);
        if (origin == _origin) return;
        _origin = scene.Origin = origin;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        var bounds = new Rect(RenderSize);
        if (bounds.Width < 1 || bounds.Height < 1) return;
        double corner = Math.Min(radius, Math.Min(bounds.Width, bounds.Height) / 2);
        var shape = new RectangleGeometry(bounds, corner, corner);
        if (!scene.Ready || glass == DockBarGlass.Off || desktop.ActualWidth < 1 || desktop.ActualHeight < 1)
        {
            byte alpha = (byte)Math.Round(255 * DockReplacementAppearance.SurfaceOpacity(glass, settings.Transparency, transparencyAllowed));
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(alpha, tint.R, tint.G, tint.B)), null, shape);
            return;
        }

        bool refractive = glass == DockBarGlass.LiquidGlassPlus;
        var origin = _origin;
        int width = Math.Min(720, (int)Math.Ceiling(bounds.Width));
        int height = (int)Math.Ceiling(bounds.Height);
        var pixels = new byte[width * height * 4];
        // Both looks read the three sliders; plain Glass keeps its narrow bend and flat rim.
        double frost = Math.Clamp(settings.GlassFrost / 160.0, 0, 1);
        // Where each pixel reads the desktop and how bright its rim is depend only on the bar's size and look, so they are worked
        // out once, not on every captured frame.
        var key = (width, height, bounds.Width, origin.X, origin.Y, glass, settings.Shape, settings.Edge, settings.GlassRefraction, settings.GlassRim);
        if (_mapKey != key)
        {
            double lens = 6 * Math.Clamp(settings.GlassRefraction / 100.0, 0, 2);
            double rim = 0.22 * Math.Clamp(settings.GlassRim / 100.0, 0, 2);
            _readX = new double[width * height]; _readY = new double[width * height]; _rim = new double[width * height];
            _splitX = refractive ? new double[width * height] : null; _splitY = refractive ? new double[width * height] : null;
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                double px = (x + .5) * bounds.Width / width, py = y + .5;
                double dx = px - bounds.Width / 2, dy = py - bounds.Height / 2;
                // Bend the scene near the closest rounded edge, with the center remaining clear.
                double normalX = dx - Math.Clamp(dx, -bounds.Width / 2 + corner, bounds.Width / 2 - corner);
                double normalY = dy - Math.Clamp(dy, -bounds.Height / 2 + corner, bounds.Height / 2 - corner);
                double normal = Math.Sqrt(normalX * normalX + normalY * normalY);
                double horizontalEdge = bounds.Width / 2 - Math.Abs(dx);
                double verticalEdge = bounds.Height / 2 - Math.Abs(dy);
                double edge = Math.Min(horizontalEdge, verticalEdge);
                if (settings.Shape == DockBarShape.Docked)
                {
                    edge = settings.Edge == DockEdge.Bottom ? py : bounds.Height - py;
                    normalX = 0;
                    normalY = settings.Edge == DockEdge.Bottom ? -1 : 1;
                    normal = 1;
                }
                else if (normal <= .01)
                {
                    normalX = horizontalEdge < verticalEdge ? Math.Sign(dx) : 0;
                    normalY = horizontalEdge >= verticalEdge ? Math.Sign(dy) : 0;
                    normal = 1;
                }
                // On the rounded corners the edge is the curve, not the rectangle around it.
                if (refractive && settings.Shape != DockBarShape.Docked && normal > .01) edge = corner - normal;
                double nx = normal > .01 ? normalX / normal : 0, ny = normal > .01 ? normalY / normal : 0;
                int at = y * width + x;
                double travel;
                if (refractive)
                {
                    var bent = DockGlassEdge.At(edge, nx, ny, bounds.Height, corner,
                        Math.Clamp(settings.GlassRefraction / 100.0, 0, 2), Math.Clamp(settings.GlassRim / 100.0, 0, 2));
                    travel = bent.Travel;
                    _splitX![at] = bent.Split * nx; _splitY![at] = bent.Split * ny;
                    _rim[at] = bent.Light;
                }
                else
                {
                    travel = lens * Math.Pow(Math.Clamp(1 - edge / 13, 0, 1), 2);
                    _rim[at] = rim * Math.Clamp(1 - edge / 2, 0, 1) * (dy < 0 ? 1 : .55);
                }
                _readX[at] = origin.X + px - travel * nx; _readY[at] = origin.Y + py - travel * ny;
            }
            _mapKey = key;
        }
        double wide = desktop.ActualWidth, tall = desktop.ActualHeight;
        for (int i = 0; i < width * height; i++)
        {
            var sample = scene.Sample(_readX![i] / wide, _readY![i] / tall, frost);
            // The colour fringe: two more reads, only on the bevel.
            if (_splitX is not null && (_splitX[i] != 0 || _splitY![i] != 0))
            {
                sample.R = scene.Sample((_readX[i] - _splitX[i]) / wide, (_readY[i] - _splitY![i]) / tall, frost).R;
                sample.B = scene.Sample((_readX[i] + _splitX[i]) / wide, (_readY[i] + _splitY[i]) / tall, frost).B;
            }
            double light = (sample.R * .2126 + sample.G * .7152 + sample.B * .0722) / 255;
            double veil = DockReplacementAppearance.SurfaceOpacity(glass, settings.Transparency, transparencyAllowed, light);
            double highlight = _rim![i];
            DockPreviewScene.Put(pixels, i * 4, (
                Shade(sample.R, tint.R), Shade(sample.G, tint.G), Shade(sample.B, tint.B)));

            double Shade(double channel, byte color) =>
                DockPreviewScene.Mix(DockPreviewScene.Mix(channel, color, veil), highlight < 0 ? 0 : 255, Math.Abs(highlight));
        }

        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * 4);
        bitmap.Freeze();
        dc.DrawGeometry(new ImageBrush(bitmap) { Stretch = Stretch.Fill }, null, shape);
    }
}
