using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using DeckIsland.Core;
using DeckIsland.Native;

namespace DeckIsland;

// Windows going into and out of their app's button (Settings → Dock → Window animation: Genie), after Crest's genie: played on a
// copy of the window in a click-through overlay while the real window is out of sight. The copy is the window's own picture
// (PrintWindow), cut into strips that narrow toward the button (DockReplacementMotion.Genie). The real window is made transparent
// (layered, alpha 0) before it is minimized or restored, so Windows' own animation plays unseen, and is shown again once the copy
// lands, or after Watchdog at the latest. A window that refuses (one run as administrator), or whose picture cannot be taken, does
// what it did before, with no copy.
internal sealed class DockGenie : Window
{
    private const int Strips = 48;
    private static readonly TimeSpan Watchdog = TimeSpan.FromSeconds(2);
    private const int GwlExStyle = -20, ExLayered = 0x80000, ExTransparent = 0x20, ExToolWindow = 0x80, ExNoActivate = 0x08000000;
    private const uint LwaAlpha = 2, PwRenderFullContent = 2, SwpNoActivate = 0x10, SwpShowWindow = 0x40, SwpNoZOrder = 0x4;
    private const int SwMinimize = 6, SwRestore = 9, DwmExtendedFrameBounds = 9;

    [StructLayout(LayoutKind.Sequential)] private struct Rect32 { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)] private static extern nint SetWindowLongPtr(nint window, int index, nint value);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool SetLayeredWindowAttributes(nint window, uint key, byte alpha, uint flags);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out Rect32 rect);
    [DllImport("user32.dll")] private static extern bool PrintWindow(nint window, nint dc, uint flags);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint window, int command);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(nint window, nint after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] private static extern nint GetDC(nint window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(nint window, nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] private static extern nint CreateCompatibleBitmap(nint dc, int width, int height);
    [DllImport("gdi32.dll")] private static extern nint SelectObject(nint dc, nint item);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(nint item);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(nint dc);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint window, int attribute, out Rect32 value, int size);

    private readonly Canvas _canvas = new();
    private readonly Rectangle[] _strips = new Rectangle[Strips];
    private readonly (double L, double T, double R, double B) _window, _button;
    private readonly bool _into;
    private readonly Action _done;
    // The animation's own clock: it starts at the first frame drawn, and a slow frame holds it back rather than jumping ahead.
    private TimeSpan _elapsed;
    private TimeSpan? _drawn;
    private static readonly TimeSpan MaxStep = TimeSpan.FromMilliseconds(34);
    private bool _finished;

    private DockGenie(BitmapSource copy, Rect32 screen, Rect32 window, Rect32 button, bool into, Action done)
    {
        _into = into; _done = done;
        // Relative to the overlay's corner, in pixels; the canvas is laid out in the overlay's pixels (it scales them back below).
        _window = (window.Left - screen.Left, window.Top - screen.Top, window.Right - screen.Left, window.Bottom - screen.Top);
        _button = (button.Left - screen.Left, button.Top - screen.Top, button.Right - screen.Left, button.Bottom - screen.Top);
        WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; ShowInTaskbar = false; Topmost = true;
        ShowActivated = false; ResizeMode = ResizeMode.NoResize; Content = _canvas;
        // The overlay is drawn in software, so the cheap scaling is what keeps up with the screen; aliased edges leave no seams.
        RenderOptions.SetBitmapScalingMode(_canvas, BitmapScalingMode.LowQuality);
        RenderOptions.SetEdgeMode(_canvas, EdgeMode.Aliased);
        for (int i = 0; i < Strips; i++)
        {
            var brush = new ImageBrush(copy) { ViewboxUnits = BrushMappingMode.RelativeToBoundingBox, Viewbox = new Rect(0, (double)i / Strips, 1, 1.0 / Strips), Stretch = Stretch.Fill };
            _canvas.Children.Add(_strips[i] = new Rectangle { Fill = brush });
        }
        SourceInitialized += (_, _) =>
        {
            var handle = new WindowInteropHelper(this).Handle;
            SetWindowLongPtr(handle, GwlExStyle, GetWindowLongPtr(handle, GwlExStyle) | ExLayered | ExTransparent | ExToolWindow | ExNoActivate);
            // Twice: landing on a monitor with another scale makes WPF resize the window, and the second call puts it right.
            for (int i = 0; i < 2; i++)
                SetWindowPos(handle, 0, screen.Left, screen.Top, screen.Right - screen.Left, screen.Bottom - screen.Top, SwpNoActivate | SwpShowWindow | SwpNoZOrder);
        };
        Frame(_into ? 0 : 1);
        CompositionTarget.Rendering += Tick;
    }

    // The spring that ends within the genie's 420 ms (SpringTime is one and a half visual durations).
    private static readonly double GenieVisual = DockReplacementMotion.GenieTime.TotalSeconds / 1.5;

    private void Tick(object? sender, EventArgs e)
    {
        var now = ((RenderingEventArgs)e).RenderingTime;
        if (now == _drawn) return;
        if (_drawn is { } last) _elapsed += now - last < MaxStep ? now - last : MaxStep;
        _drawn = now;
        double p = Math.Min(1, _elapsed / DockReplacementMotion.GenieTime);
        // A restore springs out of the button, as Crest's (bounce 0.12), within the same 420 ms; a minimize keeps its steady pull.
        Frame(_into ? p : p >= 1 ? 0 : Math.Max(0, 1 - DockReplacementMotion.Spring(p * DockReplacementMotion.GenieTime.TotalSeconds, GenieVisual, 0.12)));
        if (p >= 1) Finish();
    }

    private void Frame(double t)
    {
        double scale = PresentationSource.FromVisual(this)?.CompositionTarget.TransformToDevice.M11 ?? 1;
        for (int i = 0; i < Strips; i++)
        {
            var (left, right, top) = DockReplacementMotion.Genie(t, (double)i / Strips, _window, _button);
            var (_, _, next) = DockReplacementMotion.Genie(t, (double)(i + 1) / Strips, _window, _button);
            var strip = _strips[i];
            strip.Width = Math.Max(0, right - left) / scale;
            // A hair over, so no seam shows between strips.
            strip.Height = Math.Max(0, next - top + 1) / scale;
            Canvas.SetLeft(strip, left / scale);
            Canvas.SetTop(strip, top / scale);
        }
        _canvas.Opacity = _into ? DockReplacementMotion.GenieOpacity(t) : 1;
    }

    private void Finish()
    {
        if (_finished) return;
        _finished = true;
        CompositionTarget.Rendering -= Tick;
        _done();
        Close();
    }

    /// <summary>Minimizes <paramref name="window"/> into <paramref name="button"/> (screen pixels); false, nothing done, when it cannot play.</summary>
    public static bool Minimize(nint window, Rect button)
    {
        if (Copy(window) is not { } copy) return false;
        var genie = new DockGenie(copy.Picture, Span(copy.Frame, Px(button)), copy.Frame, Px(button), into: true, () => Show(window, copy.Style));
        genie.Show();
        bool hidden = Hide(window, out _);
        ShowWindow(window, SwMinimize);
        Guard(genie, window, copy.Style, hidden);
        return true;
    }

    /// <summary>Brings <paramref name="window"/> back from <paramref name="button"/>, then <paramref name="focus"/> it; false when it cannot play.</summary>
    public static async Task<bool> Restore(nint window, Rect button, Action focus)
    {
        if (!Hide(window, out var style)) return false;
        if (IsIconic(window)) ShowWindow(window, SwRestore);
        focus();
        // A frame for the window to draw itself back before its picture is taken.
        await Task.Delay(60);
        if (Copy(window) is not { } copy) { Show(window, style); return false; }
        var genie = new DockGenie(copy.Picture, Span(copy.Frame, Px(button)), copy.Frame, Px(button), into: false, () => Show(window, style));
        genie.Show();
        Guard(genie, window, style, true);
        return true;
    }

    // ---- Launch: a pin's new window grows out of its button (Crest's expect_launch, on_event and grow_here). ----

    private delegate void WinEventProc(nint hook, uint winEvent, nint window, int idObject, int idChild, uint thread, uint time);
    [DllImport("user32.dll")] private static extern nint SetWinEventHook(uint min, uint max, nint module, WinEventProc callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern nint GetAncestor(nint window, uint flags);
    private const uint EventObjectShow = 0x8002, OutOfContextSkipOwn = 0x0002, GaRoot = 2;
    private static readonly TimeSpan ExpectFor = TimeSpan.FromSeconds(5), OpenSettle = TimeSpan.FromMilliseconds(80), GrowWait = TimeSpan.FromSeconds(1);
    private static (Rect Button, DateTime At)? _expected;
    private static WinEventProc? _shown;
    private static nint _showHook;

    /// <summary>The first new window with a taskbar button that shows within 5 s grows out of <paramref name="button"/> (screen pixels).</summary>
    public static void ExpectLaunch(Rect button)
    {
        _expected = (button, DateTime.UtcNow);
        if (_showHook == 0) _showHook = SetWinEventHook(EventObjectShow, EventObjectShow, 0, _shown = Shown, 0, 0, OutOfContextSkipOwn);
    }

    private static void Shown(nint hook, uint winEvent, nint window, int idObject, int idChild, uint thread, uint time)
    {
        if (idObject != 0 || _expected is not { } expected) return;
        if (DateTime.UtcNow - expected.At > ExpectFor) { _expected = null; return; }
        if (GetAncestor(window, GaRoot) != window || !DockReplacementWindow.Listable(window)) return;
        _expected = null;
        _ = Grow(window, expected.Button);
    }

    // Hidden at once; once it has drawn and holds its size (a Store app first shows a placeholder), its copy grows onto it.
    private static async Task Grow(nint window, Rect button)
    {
        if (!Hide(window, out var style)) return;
        await Task.Delay(OpenSettle);
        var until = DateTime.UtcNow + GrowWait;
        Rect32? last = null, now = null;
        while (DateTime.UtcNow < until)
        {
            now = !IsIconic(window) && GetWindowRect(window, out var r) ? r : null;
            if (now is not null && now.Equals(last)) break;
            last = now; now = null;
            await Task.Delay(16);
        }
        if (now is null || Copy(window) is not { } copy) { Show(window, style); return; }
        var genie = new DockGenie(copy.Picture, Span(copy.Frame, Px(button)), copy.Frame, Px(button), into: false, () => Show(window, style));
        genie.Show();
        Guard(genie, window, style, true);
    }

    private static Rect32 Px(Rect r) => new() { Left = (int)r.Left, Top = (int)r.Top, Right = (int)r.Right, Bottom = (int)r.Bottom };

    // The window is shown again however the animation ends.
    private static void Guard(DockGenie genie, nint window, nint style, bool hidden)
    {
        if (!hidden) return;
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = Watchdog };
        timer.Tick += (_, _) => { timer.Stop(); Show(window, style); genie.Finish(); };
        timer.Start();
    }

    private static bool Hide(nint window, out nint style)
    {
        style = GetWindowLongPtr(window, GwlExStyle);
        Marshal.SetLastPInvokeError(0);
        if (SetWindowLongPtr(window, GwlExStyle, style | ExLayered) == 0 && Marshal.GetLastPInvokeError() != 0) return false;
        if (SetLayeredWindowAttributes(window, 0, 0, LwaAlpha)) return true;
        SetWindowLongPtr(window, GwlExStyle, style);
        return false;
    }

    private static void Show(nint window, nint style)
    {
        // A window that was layered already keeps its own alpha; one we made layered goes back as it was.
        if ((style & ExLayered) != 0) SetLayeredWindowAttributes(window, 0, 255, LwaAlpha);
        SetWindowLongPtr(window, GwlExStyle, style);
    }

    // No larger than the way from the window to its button: less to draw each frame.
    private static Rect32 Span(Rect32 a, Rect32 b) => new()
    {
        Left = Math.Min(a.Left, b.Left) - 2, Top = Math.Min(a.Top, b.Top) - 2, Right = Math.Max(a.Right, b.Right) + 2, Bottom = Math.Max(a.Bottom, b.Bottom) + 2
    };

    // The window's picture, cut to its visible frame (without Windows 10 and 11's invisible resize borders).
    private static (BitmapSource Picture, Rect32 Frame, nint Style)? Copy(nint window)
    {
        if (IsIconic(window) || !GetWindowRect(window, out var rect)) return null;
        if (DwmGetWindowAttribute(window, DwmExtendedFrameBounds, out var frame, Marshal.SizeOf<Rect32>()) != 0) frame = rect;
        int width = rect.Right - rect.Left, height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0 || width > 16384 || height > 16384) return null;
        nint screen = GetDC(0), dc = CreateCompatibleDC(screen), bitmap = CreateCompatibleBitmap(screen, width, height);
        nint old = SelectObject(dc, bitmap);
        try
        {
            if (!PrintWindow(window, dc, PwRenderFullContent)) return null;
            var picture = Imaging.CreateBitmapSourceFromHBitmap(bitmap, 0, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            var crop = new Int32Rect(Math.Max(0, frame.Left - rect.Left), Math.Max(0, frame.Top - rect.Top),
                Math.Min(width, frame.Right - frame.Left), Math.Min(height, frame.Bottom - frame.Top));
            if (crop.X + crop.Width > width || crop.Y + crop.Height > height || crop.Width <= 0 || crop.Height <= 0) crop = new Int32Rect(0, 0, width, height);
            var cut = new CroppedBitmap(picture, crop);
            cut.Freeze();
            return (cut, frame, GetWindowLongPtr(window, GwlExStyle));
        }
        finally
        {
            SelectObject(dc, old); DeleteObject(bitmap); DeleteDC(dc); ReleaseDC(0, screen);
        }
    }
}
