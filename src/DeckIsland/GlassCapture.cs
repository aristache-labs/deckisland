using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;

namespace DeckIsland;

// The screen's pixels in a rectangle, shrunk as they are read (Windows averages them, which blurs), as a frozen picture.
internal static class GlassCapture
{
    public static BitmapSource? Grab(int x, int y, int width, int height, double shrink)
    {
        int small = Math.Max(1, (int)Math.Round(width / shrink)), tall = Math.Max(1, (int)Math.Round(height / shrink));
        nint screen = GetDC(0);
        if (screen == 0) return null;
        nint memory = CreateCompatibleDC(screen), bitmap = CreateCompatibleBitmap(screen, small, tall);
        try
        {
            if (memory == 0 || bitmap == 0) return null;
            nint old = SelectObject(memory, bitmap);
            SetStretchBltMode(memory, Halftone); SetBrushOrgEx(memory, 0, 0, 0);
            bool read = StretchBlt(memory, 0, 0, small, tall, screen, x, y, width, height, SourceCopy | CaptureBlt);
            SelectObject(memory, old);
            if (!read) return null;
            var picture = Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            picture.Freeze();
            return picture;
        }
        catch (Exception error) when (error is COMException or ArgumentException or OutOfMemoryException) { return null; }
        finally
        {
            if (bitmap != 0) DeleteObject(bitmap);
            if (memory != 0) DeleteDC(memory);
            ReleaseDC(0, screen);
        }
    }

    private const int Halftone = 4;
    private const uint SourceCopy = 0x00CC0020, CaptureBlt = 0x40000000;
    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleBitmap(nint dc, int width, int height);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint item);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint item);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(nint dc, int mode);
    [DllImport("gdi32.dll")] private static extern bool SetBrushOrgEx(nint dc, int x, int y, nint previous);
    [DllImport("gdi32.dll")] private static extern bool StretchBlt(nint target, int x, int y, int width, int height, nint source, int sx, int sy, int sw, int sh, uint operation);
}
