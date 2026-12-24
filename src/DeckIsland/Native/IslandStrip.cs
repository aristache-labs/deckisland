using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace DeckIsland.Native;

// A strip along the top of a screen that maximized windows leave free, held by an invisible window of its own registered with the
// shell as an app bar (as the Dock's bars are, DockReplacementWindow.Place). The window exists only while there is a strip.
internal sealed class IslandStrip : IDisposable
{
    private HwndSource? _window;
    private Rect _screen;

    /// <summary>The strip's height in device pixels; none while 0.</summary>
    public int Height { get; private set; }

    /// <summary>How much of the top of this screen's work area is this strip.</summary>
    public int On(Rect screen) => screen == _screen ? Height : 0;

    public void Set(Rect screen, int height)
    {
        if (height == Height && (height == 0 || screen == _screen)) return;
        // Windows does not give a window its strip on another screen back in order, so each screen gets a new one.
        if (height <= 0 || screen != _screen) Dispose();
        if (height <= 0) return;
        if (_window is null)
        {
            const int Popup = unchecked((int)0x80000000), NoActivate = 0x08000000, Tool = 0x80, Transparent = 0x20;
            _window = new HwndSource(new HwndSourceParameters("DeckIsland room") { WindowStyle = Popup, ExtendedWindowStyle = NoActivate | Tool | Transparent, Width = 0, Height = 0 });
            _window.AddHook(Heard);
        }
        _screen = screen; Height = height;
        Ask();
    }

    // Registering again fails while the window still is, and changes nothing then.
    private void Ask()
    {
        var data = Data(); SHAppBarMessage(0, ref data); // ABM_NEW
        data = Data();
        data.Edge = 1;
        (data.Left, data.Top, data.Right, data.Bottom) = ((int)_screen.Left, (int)_screen.Top, (int)_screen.Right, (int)_screen.Top + Height);
        SHAppBarMessage(2, ref data); // ABM_QUERYPOS moves it below the bars already there.
        data.Bottom = data.Top + Height;
        SHAppBarMessage(3, ref data); // ABM_SETPOS
    }

    // Explorer started again: it knows nothing of the strips there were.
    private IntPtr Heard(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (message == TaskbarCreated && Height > 0) Ask();
        return IntPtr.Zero;
    }
    private static readonly int TaskbarCreated = RegisterWindowMessage("TaskbarCreated");
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int RegisterWindowMessage(string name);

    public void Dispose()
    {
        Height = 0; _screen = default;
        if (_window is null) return;
        var data = Data(); SHAppBarMessage(1, ref data); // ABM_REMOVE
        _window.Dispose(); _window = null;
    }

    private AppBarData Data() => new() { Size = Marshal.SizeOf<AppBarData>(), Window = _window!.Handle };

    [StructLayout(LayoutKind.Sequential)]
    private struct AppBarData { public int Size; public IntPtr Window; public uint CallbackMessage, Edge; public int Left, Top, Right, Bottom; public IntPtr Param; }
    [DllImport("shell32.dll")] private static extern UIntPtr SHAppBarMessage(uint message, ref AppBarData data);
}
