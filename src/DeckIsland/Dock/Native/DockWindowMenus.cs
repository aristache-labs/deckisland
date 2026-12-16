using System.Runtime.InteropServices;
using DeckIsland.Core;

namespace DeckIsland.Native;

// What Shift+right-click on an app does to its windows, as Windows' own system menu and the taskbar's group menu do: each entry is
// the window's own WM_SYSCOMMAND (so the app may refuse it), the group's arrangements Windows' CascadeWindows and TileWindows on
// the windows' screen.
internal static class DockWindowMenus
{
    private const int GwlStyle = -16, WmSysCommand = 0x0112;
    private const long WsMinimizeBox = 0x20000, WsMaximizeBox = 0x10000, WsThickFrame = 0x40000;
    private const int ScSize = 0xF000, ScMove = 0xF010, ScMinimize = 0xF020, ScMaximize = 0xF030, ScClose = 0xF060, ScRestore = 0xF120;
    private const uint MdiTileVertical = 0, MdiTileHorizontal = 1, MdiTileZOrder = 4, MonitorDefaultToNearest = 2;

    [StructLayout(LayoutKind.Sequential)] private struct Rect32 { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { public int Size; public Rect32 Monitor, Work; public int Flags; }
    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern nint GetWindowLongPtr(nint window, int index);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] private static extern bool IsZoomed(nint window);
    [DllImport("user32.dll")] private static extern bool PostMessage(nint window, int message, nint wParam, nint lParam);
    [DllImport("user32.dll")] private static extern nint MonitorFromWindow(nint window, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(nint monitor, ref MonitorInfo info);
    [DllImport("user32.dll")] private static extern ushort CascadeWindows(nint parent, uint how, ref Rect32 rect, uint count, nint[] windows);
    [DllImport("user32.dll")] private static extern ushort TileWindows(nint parent, uint how, ref Rect32 rect, uint count, nint[] windows);

    public static DockWindowState State(nint window)
    {
        long style = GetWindowLongPtr(window, GwlStyle);
        return new DockWindowState(IsIconic(window), IsZoomed(window), (style & WsMinimizeBox) != 0, (style & WsMaximizeBox) != 0, (style & WsThickFrame) != 0);
    }

    public static void Do(nint window, DockWindowEntry entry)
    {
        // Move and Size work by keyboard on the window in front, as from its own menu.
        if (entry is DockWindowEntry.Move or DockWindowEntry.Size) DockAppWindows.Focus(window);
        PostMessage(window, WmSysCommand, entry switch
        {
            DockWindowEntry.Restore => ScRestore, DockWindowEntry.Move => ScMove, DockWindowEntry.Size => ScSize,
            DockWindowEntry.Minimize => ScMinimize, DockWindowEntry.Maximize => ScMaximize, _ => ScClose,
        }, 0);
    }

    public static void Do(IReadOnlyList<nint> windows, DockGroupEntry entry)
    {
        if (windows.Count == 0) return;
        switch (entry)
        {
            case DockGroupEntry.RestoreAll: foreach (var w in windows) PostMessage(w, WmSysCommand, ScRestore, 0); return;
            case DockGroupEntry.MinimizeAll:
                foreach (var w in windows.Where(w => (GetWindowLongPtr(w, GwlStyle) & WsMinimizeBox) != 0)) PostMessage(w, WmSysCommand, ScMinimize, 0);
                return;
            case DockGroupEntry.CloseAll: foreach (var w in windows) PostMessage(w, WmSysCommand, ScClose, 0); return;
        }
        var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
        if (!GetMonitorInfo(MonitorFromWindow(windows[0], MonitorDefaultToNearest), ref info)) return;
        var work = info.Work;
        var list = windows.ToArray();
        // Minimized windows come back first, or Windows leaves them out of the arrangement.
        foreach (var w in list.Where(IsIconic)) PostMessage(w, WmSysCommand, ScRestore, 0);
        if (entry == DockGroupEntry.Cascade) CascadeWindows(0, MdiTileZOrder, ref work, (uint)list.Length, list);
        else TileWindows(0, entry == DockGroupEntry.Stack ? MdiTileHorizontal : MdiTileVertical, ref work, (uint)list.Length, list);
    }
}
