using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using DeckIsland.Native;

// Keeps a strip on one screen for about a second, so maximized windows there move and come back.
internal static class IslandStripChecks
{
    public static void Run(Action<string, bool> check)
    {
        var monitor = MonitorFromPoint(default, 1);
        var (bounds, before) = Read(monitor);
        double start = before.Top - bounds.Top;
        double Top() { var (b, w) = Read(monitor); return w.Top - b.Top; }
        bool Becomes(double top)
        {
            for (int i = 0; i < 40; i++)
            {
                if (Top() == top) return true;
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle); Thread.Sleep(25);
            }
            return false;
        }
        using var strip = new IslandStrip();
        strip.Set(bounds, 24);
        check("a strip for the island makes the work area start below it", Becomes(start + 24) && strip.On(bounds) == 24 && strip.On(default) == 0);
        strip.Set(bounds, 30);
        check("its height can change", Becomes(start + 30));
        // As Explorer's restart tells every window; sent to the strip's own window only.
        var window = (System.Windows.Interop.HwndSource)typeof(IslandStrip).GetField("_window", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(strip)!;
        var forget = new AppBar { Size = Marshal.SizeOf<AppBar>(), Window = window.Handle };
        SHAppBarMessage(1, ref forget);
        check("forgotten by the shell, the strip is gone", Becomes(start));
        SendMessage(window.Handle, RegisterWindowMessage("TaskbarCreated"), default, default);
        check("it is asked for again when Explorer has restarted", Becomes(start + 30));
        strip.Set(bounds, 0);
        check("given back, the work area is as it was", Becomes(start) && strip.On(bounds) == 0);
        strip.Set(bounds, 24);
        check("it can be asked for again", Becomes(start + 24));
        strip.Dispose();
        check("closed, nothing is left behind", Becomes(start) && Read(monitor) == (bounds, before));
    }

    private static (Rect Bounds, Rect Work) Read(IntPtr monitor)
    {
        var info = new Info { Size = Marshal.SizeOf<Info>() };
        GetMonitorInfo(monitor, ref info);
        Rect Of(int[] r) => new(r[0], r[1], r[2] - r[0], r[3] - r[1]);
        return (Of(info.Monitor), Of(info.Work));
    }
    [StructLayout(LayoutKind.Sequential)] private struct Info { public int Size; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public int[] Monitor; [MarshalAs(UnmanagedType.ByValArray, SizeConst = 4)] public int[] Work; public uint Flags; }
    [StructLayout(LayoutKind.Sequential)] private struct Pt { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] private struct AppBar { public int Size; public IntPtr Window; public uint Message, Edge; public int Left, Top, Right, Bottom; public IntPtr Param; }
    [DllImport("shell32.dll")] private static extern UIntPtr SHAppBarMessage(uint message, ref AppBar data);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr w, IntPtr l);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int RegisterWindowMessage(string name);
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Pt point, uint flags);
    [DllImport("user32.dll")] private static extern bool GetMonitorInfo(IntPtr monitor, ref Info info);
}
