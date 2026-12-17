using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using DeckIsland.Core;

namespace DeckIsland.Native;

// Windows' search panel (SearchHost's CoreWindow), after Crest's taskbar/search.rs: it reaches into the taskbar's strip, where its
// search box sits, so the bars it covers step aside (DockAutoHide.Aside). Heard from window events, not polled: Windows uncloaks
// the panel to show it and cloaks it to hide it. The hooks stay only while a bar listens.
internal static class DockSearchPanel
{
    private const uint EventDestroy = 0x8001, EventHide = 0x8003, EventCloaked = 0x8017, EventUncloaked = 0x8018;
    private const uint OutOfContextSkipOwn = 0x0002;
    private const int DwmCloaked = 14;

    private delegate void WinEventProc(nint hook, uint winEvent, nint window, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")] private static extern nint SetWinEventHook(uint min, uint max, nint module, WinEventProc callback, uint process, uint thread, uint flags);
    [DllImport("user32.dll")] private static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern bool GetWindowRect(nint window, out Rect32 rect);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window, out int process);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(nint window, StringBuilder name, int capacity);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(nint window, int attribute, out int value, int size);
    [StructLayout(LayoutKind.Sequential)] private struct Rect32 { public int Left, Top, Right, Bottom; }

    [ComImport, Guid("2246EA2D-CAEA-4444-A3C4-6DE827E44313"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAppVisibility
    {
        [PreserveSig] int GetAppVisibilityOnMonitor(nint monitor, out int mode);
        [PreserveSig] int IsLauncherVisible(out bool visible);
    }

    private static readonly WinEventProc Callback = OnEvent;
    private static nint _showHook, _hideHook, _open;
    private static IAppVisibility? _visibility;
    private static int _listeners;

    /// <summary>The panel showing or going; raised on the thread that listens (the UI thread).</summary>
    public static event Action? Changed;

    public static bool IsOpen => _open != 0;

    /// <summary>The panel's box in physical px while it shows.</summary>
    public static PixelRect? Rect => _open != 0 && GetWindowRect(_open, out var r) ? new PixelRect(r.Left, r.Top, r.Right, r.Bottom) : null;

    /// <summary>Start shows: on recent builds it is the same window, and then no bar steps aside.</summary>
    public static bool StartShows()
    {
        try
        {
            _visibility ??= (IAppVisibility?)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("7E5FE3D9-985F-4908-91F9-EE19F9FD1514"))!);
            return _visibility is { } v && v.IsLauncherVisible(out bool visible) == 0 && visible;
        }
        catch (COMException) { return false; }
    }

    public static void Listen(Action changed)
    {
        Changed += changed;
        if (_listeners++ > 0) return;
        _showHook = SetWinEventHook(EventCloaked, EventUncloaked, 0, Callback, 0, 0, OutOfContextSkipOwn);
        _hideHook = SetWinEventHook(EventDestroy, EventHide, 0, Callback, 0, 0, OutOfContextSkipOwn);
    }

    public static void Stop(Action changed)
    {
        // A bar stopped twice counts once.
        if (Changed?.GetInvocationList().Contains(changed) != true) return;
        Changed -= changed;
        if (--_listeners > 0) return;
        if (_showHook != 0) UnhookWinEvent(_showHook);
        if (_hideHook != 0) UnhookWinEvent(_hideHook);
        _showHook = _hideHook = _open = 0;
    }

    // EVENT_OBJECT_SHOW (0x8002) is in the hide hook's range too: shown or uncloaked opens, the rest close the open panel.
    private static void OnEvent(nint hook, uint winEvent, nint window, int obj, int child, uint thread, uint time)
    {
        if (obj != 0 || child != 0 || window == 0) return;
        if (winEvent is EventUncloaked or 0x8002)
        {
            if (window == _open || !IsPanel(window) || !Shows(window)) return;
            _open = window;
            Changed?.Invoke();
        }
        else if (window == _open)
        {
            _open = 0;
            Changed?.Invoke();
        }
    }

    // The class first, which is cheap, then the process.
    private static bool IsPanel(nint window)
    {
        var name = new StringBuilder(64);
        if (GetClassName(window, name, name.Capacity) == 0 || name.ToString() != "Windows.UI.Core.CoreWindow") return false;
        GetWindowThreadProcessId(window, out int id);
        try { using var process = Process.GetProcessById(id); return process.ProcessName.Equals("SearchHost", StringComparison.OrdinalIgnoreCase); }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException) { return false; }
    }

    private static bool Shows(nint window) =>
        IsWindowVisible(window) && (DwmGetWindowAttribute(window, DwmCloaked, out int cloaked, sizeof(int)) != 0 || cloaked == 0);
}
