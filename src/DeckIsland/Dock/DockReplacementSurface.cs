using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeckIsland.Core;

namespace DeckIsland;

// The preview and its glass sample the same scene. A live desktop backdrop can
// supply frames when the replacement owns a native taskbar window.
internal sealed class DockPreviewScene
{
    private const int Width = 480, Height = 144;
    private readonly byte[] _image = new byte[Width * Height * 4];
    private readonly byte[] _blurred = new byte[Width * Height * 4];
    public ImageSource Image { get; }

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
        int col = (int)(x * Width), row = (int)(y * Height);
        var sharp = Read(_image, col, row);
        if (frost <= 0) return sharp;
        var soft = Read(_blurred, col, row);
        return (Mix(sharp.R, soft.R, frost), Mix(sharp.G, soft.G, frost), Mix(sharp.B, soft.B, frost));
    }

    private static (double R, double G, double B) Read(byte[] pixels, int x, int y)
    {
        int at = (Math.Clamp(y, 0, Height - 1) * Width + Math.Clamp(x, 0, Width - 1)) * 4;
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
    protected override void OnRender(DrawingContext dc)
    {
        var bounds = new Rect(RenderSize);
        if (bounds.Width < 1 || bounds.Height < 1) return;
        double corner = Math.Min(radius, Math.Min(bounds.Width, bounds.Height) / 2);
        var shape = new RectangleGeometry(bounds, corner, corner);
        if (glass == DockBarGlass.Off || desktop.ActualWidth < 1 || desktop.ActualHeight < 1)
        {
            byte alpha = (byte)Math.Round(255 * DockReplacementAppearance.SurfaceOpacity(glass, settings.Transparency, transparencyAllowed));
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(alpha, tint.R, tint.G, tint.B)), null, shape);
            return;
        }

        bool refractive = glass == DockBarGlass.LiquidGlassPlus;
        var origin = TranslatePoint(new Point(), desktop);
        int width = Math.Min(720, (int)Math.Ceiling(bounds.Width));
        int height = (int)Math.Ceiling(bounds.Height);
        var pixels = new byte[width * height * 4];
        double frost = refractive ? Math.Clamp(settings.GlassFrost / 160.0, 0, 1) : 1;
        double lens = refractive ? 14 * Math.Clamp(settings.GlassRefraction / 100.0, 0, 2) : 0;
        double rim = refractive ? 0.22 * Math.Clamp(settings.GlassRim / 100.0, 0, 2) : 0;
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
            double travel = lens * Math.Pow(Math.Clamp(1 - edge / 13, 0, 1), 2);
            if (normal > .01) { px -= travel * normalX / normal; py -= travel * normalY / normal; }
            var sample = scene.Sample((origin.X + px) / desktop.ActualWidth, (origin.Y + py) / desktop.ActualHeight, frost);
            double light = (sample.R * .2126 + sample.G * .7152 + sample.B * .0722) / 255;
            double veil = DockReplacementAppearance.SurfaceOpacity(glass, settings.Transparency, transparencyAllowed, light);
            double highlight = rim * Math.Clamp(1 - edge / 2, 0, 1) * (dy < 0 ? 1 : .55);
            DockPreviewScene.Put(pixels, (y * width + x) * 4, (
                Shade(sample.R, tint.R), Shade(sample.G, tint.G), Shade(sample.B, tint.B)));

            double Shade(double channel, byte color) =>
                DockPreviewScene.Mix(DockPreviewScene.Mix(channel, color, veil), 255, highlight);
        }

        var bitmap = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr32, null, pixels, width * 4);
        bitmap.Freeze();
        dc.DrawGeometry(new ImageBrush(bitmap) { Stretch = Stretch.Fill }, null, shape);
    }
}
