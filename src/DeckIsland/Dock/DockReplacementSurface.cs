using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeckIsland.Core;

namespace DeckIsland;

// Normalized scene coordinates are shared by the preview and the monitor-local live capture.
internal sealed class DockPreviewScene
{
    public const int Width = 480, Height = 144;
    private readonly byte[] _image = new byte[Width * Height * 4];
    private readonly DockGlassBlur _blur = new();
    private double _radius = -1;
    public ImageSource Image { get; } = null!;
    // The frosted picture the glass reads. A live one is made off the UI thread (Prepare) and taken over by Show.
    private byte[]? _frame, _nextFrame;
    private int _width, _height;
    private byte[]? _raw, _nextRaw;
    private int _rawWidth, _rawHeight;
    private int _again = 1;
    public bool Live { get; }
    // Where the bar's surface last sat in the window, so a bar drawn again starts its glass from there.
    public Point Origin { get; set; }
    public bool Ready => !Live || _frame is not null;
    public event Action? Changed;

    public DockPreviewScene() => Live = true;

    /// <summary>Frosts the next picture of the desktop behind the bar, one call at a time, on any thread: false when neither it
    /// nor the blur changed, null without a picture. Its answer goes to Show.</summary>
    public bool? Prepare(BitmapSource? source, double radius)
    {
        if (source is null) return null;
        if (source.Format != PixelFormats.Bgr32)
            source = new FormatConvertedBitmap(source, PixelFormats.Bgr32, null, 0);
        int width = source.PixelWidth, height = source.PixelHeight, length = width * height * 4;
        if (_nextRaw?.Length != length) _nextRaw = new byte[length];
        source.CopyPixels(_nextRaw, width * 4, 0);
        bool again = Interlocked.Exchange(ref _again, 0) == 1;
        if (!again && radius == _radius && width == _rawWidth && height == _rawHeight && _raw.AsSpan().SequenceEqual(_nextRaw)) return false;
        (_raw, _nextRaw) = (_nextRaw, _raw);
        (_rawWidth, _rawHeight, _radius) = (width, height, radius);
        if (_nextFrame?.Length != length) _nextFrame = new byte[length];
        _blur.Run(_raw, _nextFrame, width, height, radius);
        return true;
    }

    /// <summary>Shows what Prepare made, on the UI thread; false when the glass need not be drawn again.</summary>
    public bool Show(bool? prepared)
    {
        if (prepared == false) return false;
        if (prepared is null)
        {
            Interlocked.Exchange(ref _again, 1);
            if (_frame is null) return false;
            _frame = null;
        }
        else
        {
            (_frame, _nextFrame) = (_nextFrame, _frame);
            (_width, _height) = (_rawWidth, _rawHeight);
        }
        Changed?.Invoke();
        return true;
    }

    // The preview's own picture, frosted again only when the slider moved.
    public void Frost(double radius)
    {
        if (Live || radius == _radius) return;
        _radius = radius;
        _blur.Run(_image, _frame ??= new byte[_image.Length], Width, Height, radius);
        (_width, _height) = (Width, Height);
    }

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

        var bitmap = BitmapSource.Create(Width, Height, 96, 96, PixelFormats.Bgr32, null, _image, Width * 4);
        bitmap.Freeze();
        Image = bitmap;
    }

    /// <summary>The frosted picture (BGR32) and its size, or null where there is none to bend.</summary>
    public (byte[] Pixels, int Width, int Height)? Frame => _frame is { } frame && _width > 1 && _height > 1 ? (frame, _width, _height) : null;

    public static void Put(byte[] pixels, int at, (double R, double G, double B) rgb)
    {
        pixels[at] = (byte)Math.Clamp(Math.Round(rgb.B), 0, 255);
        pixels[at + 1] = (byte)Math.Clamp(Math.Round(rgb.G), 0, 255);
        pixels[at + 2] = (byte)Math.Clamp(Math.Round(rgb.R), 0, 255);
    }
}

internal sealed class DockReplacementSurface(
    DockReplacementSettings settings, Grid desktop, DockPreviewScene scene,
    DockBarGlass glass, bool transparencyAllowed, Color tint, double radius) : FrameworkElement
{
    private const int MaxPixels = 1440;
    private byte[]? _pixels;
    private (int, int, double, double, double, double, double, double, int, int, DockBarGlass, DockBarShape, DockEdge, int, int) _mapKey;
    // Where a colour of a pixel is read: the first of four neighbours in the picture and the share, of 256, of the next ones.
    private readonly record struct Spot(int At, short Right, short Down);
    private Spot[] _red = [], _green = [], _blue = [];
    private float[] _light = [];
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
        int pale = tint.R + tint.G + tint.B > 382 ? 1 : 0;
        if (!scene.Ready || glass == DockBarGlass.Off || desktop.ActualWidth < 1 || desktop.ActualHeight < 1)
        {
            byte alpha = (byte)Math.Round(255 * DockReplacementAppearance.SurfaceOpacity(glass, settings.Transparency, transparencyAllowed, pale));
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(alpha, tint.R, tint.G, tint.B)), null, shape);
            return;
        }

        scene.Frost(DockGlassBlur.Radius(settings.GlassFrost) * DockPreviewScene.Width / desktop.ActualWidth);
        if (scene.Frame is not { } frame) return;
        double wide = desktop.ActualWidth, tall = desktop.ActualHeight;
        bool refractive = glass == DockBarGlass.LiquidGlassPlus;
        var origin = _origin;
        // The monitor's own pixels, up to a width that keeps a frame cheap; a longer bar is stretched sideways.
        var dpi = VisualTreeHelper.GetDpi(this);
        int width = Math.Min(MaxPixels, (int)Math.Ceiling(bounds.Width * dpi.DpiScaleX));
        int height = (int)Math.Ceiling(bounds.Height * dpi.DpiScaleY);
        if (_pixels?.Length != width * height * 4) _pixels = new byte[width * height * 4];
        var pixels = _pixels;
        // Both looks read the three sliders; plain Glass keeps its narrow bend and flat rim.
        // Where each pixel reads the desktop and how bright its rim is depend only on the bar's size and look, so they are worked
        // out once, not on every captured frame.
        var key = (width, height, bounds.Width, bounds.Height, origin.X, origin.Y, wide, tall, frame.Width, frame.Height, glass, settings.Shape, settings.Edge, settings.GlassRefraction, settings.GlassRim);
        if (_mapKey != key)
        {
            double lens = 6 * Math.Clamp(settings.GlassRefraction / 100.0, 0, 2);
            double rim = 0.22 * Math.Clamp(settings.GlassRim / 100.0, 0, 2);
            int count = width * height;
            if (_light.Length != count) (_red, _green, _blue, _light) = (new Spot[count], new Spot[count], new Spot[count], new float[count]);
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                double px = (x + .5) * bounds.Width / width, py = (y + .5) * bounds.Height / height;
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
                double travel, split = 0;
                if (refractive)
                {
                    var bent = DockGlassEdge.At(edge, nx, ny, bounds.Height, corner,
                        Math.Clamp(settings.GlassRefraction / 100.0, 0, 2), Math.Clamp(settings.GlassRim / 100.0, 0, 2));
                    travel = bent.Travel;
                    split = bent.Split;
                    _light[at] = (float)bent.Light;
                }
                else
                {
                    travel = lens * Math.Pow(Math.Clamp(1 - edge / 13, 0, 1), 2);
                    _light[at] = (float)(rim * Math.Clamp(1 - edge / 2, 0, 1) * (dy < 0 ? 1 : .55));
                }
                _green[at] = Read(travel);
                (_red[at], _blue[at]) = split > 0 ? (Read(travel + split), Read(travel - split)) : (_green[at], _green[at]);

                Spot Read(double inward)
                {
                    double readX = Math.Clamp((origin.X + px - inward * nx) / wide * frame.Width - .5, 0, frame.Width - 1);
                    double readY = Math.Clamp((origin.Y + py - inward * ny) / tall * frame.Height - .5, 0, frame.Height - 1);
                    int left = Math.Min((int)readX, frame.Width - 2), top = Math.Min((int)readY, frame.Height - 2);
                    return new((top * frame.Width + left) * 4, (short)((readX - left) * 256), (short)((readY - top) * 256));
                }
            }
            _mapKey = key;
        }
        // The veil grows evenly with the light behind it, or on a light bar with the dark: what its words are hard to read on.
        float clear = (float)DockReplacementAppearance.SurfaceOpacity(glass, settings.Transparency, transparencyAllowed, pale);
        float veiled = (float)DockReplacementAppearance.SurfaceOpacity(glass, settings.Transparency, transparencyAllowed, 1 - pale) - clear;
        byte[] picture = frame.Pixels;
        int row = frame.Width * 4;
        for (int i = 0, at = 0; i < width * height; i++, at += 4)
        {
            int b = Colour(_blue[i], 0), g = Colour(_green[i], 1), r = Colour(_red[i], 2);
            float veil = clear + veiled * (r * .2126f + g * .7152f + b * .0722f) / 255, light = _light[i];
            float keep = (1 - veil) * (1 - Math.Abs(light)), add = light > 0 ? 255 * light : 0;
            veil *= 1 - Math.Abs(light);
            pixels[at] = (byte)(b * keep + tint.B * veil + add + .5f);
            pixels[at + 1] = (byte)(g * keep + tint.G * veil + add + .5f);
            pixels[at + 2] = (byte)(r * keep + tint.R * veil + add + .5f);
        }

        int Colour(Spot spot, int channel)
        {
            int a = spot.At + channel, right = spot.Right, down = spot.Down;
            return ((picture[a] * (256 - right) + picture[a + 4] * right) * (256 - down)
                + (picture[a + row] * (256 - right) + picture[a + row + 4] * right) * down) >> 16;
        }

        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * 4);
        bitmap.Freeze();
        dc.DrawGeometry(new ImageBrush(bitmap) { Stretch = Stretch.Fill }, null, shape);
    }
}
