using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using DeckIsland;

internal static partial class Program
{
    [DllImport("user32.dll", EntryPoint = "SendMessageW")] private static extern IntPtr SendToDockWindow(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    // Alt+F4 sends SC_CLOSE: the bar's hook swallows it, and Close() still closes the window.
    private static void DockWindowChecks()
    {
        bool closed = false, refuse = true;
        int asked = 0;
        var window = new Window { Width = 40, Height = 40, Left = -2000, ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None };
        window.Closing += (_, e) => { asked++; e.Cancel = refuse; };
        window.Closed += (_, _) => closed = true;
        window.Show();
        var handle = new WindowInteropHelper(window).Handle;
        SendToDockWindow(handle, 0x112, 0xF060, IntPtr.Zero);
        Check("without the hook, Alt+F4 asks the window to close", asked == 1);
        HwndSource.FromHwnd(handle)!.AddHook((IntPtr _, int message, IntPtr wParam, IntPtr _, ref bool handled) =>
        { if (DockReplacementWindow.KeepsOpen(message, wParam)) handled = true; return IntPtr.Zero; });
        SendToDockWindow(handle, 0x112, 0xF060, IntPtr.Zero);
        Check("with the hook, Alt+F4 never reaches the window", asked == 1);
        refuse = false;
        window.Close();
        Check("Close() still closes the window", closed);
    }
}
