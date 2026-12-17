using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using DeckIsland.Core;
using DeckIsland.Native;
using ManagedShell.WindowsTray;

namespace DeckIsland;

// What the Dock keeps from the legacy Dock it replaced (Step 35): the Start menu's apps for its search, the weather's still picture,
// and the tray's icon filter and the way clicks reach a tray icon's app.
internal static class DockShared
{
    private static List<(string Name, string Path)>? _apps;

    [StructLayout(LayoutKind.Sequential)] private struct Point32 { public int X, Y; }
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Point32 point);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out int process);
    [DllImport("user32.dll")] internal static extern uint GetDoubleClickTime();

    /// <summary>The Start menu's shortcuts, read once and kept.</summary>
    internal static async Task<List<(string Name, string Path)>> StartApps()
    {
        if (_apps is not null) return _apps;
        return _apps = await Task.Run(() =>
        {
            var folders = new[] { Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), Environment.GetFolderPath(Environment.SpecialFolder.StartMenu) };
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var found = new List<(string, string)>();
            foreach (var folder in folders.Where(Directory.Exists))
            {
                try
                {
                    foreach (var path in Directory.EnumerateFiles(folder, "*.lnk", SearchOption.AllDirectories))
                    {
                        var name = Path.GetFileNameWithoutExtension(path);
                        if (name.Contains("uninstall", StringComparison.OrdinalIgnoreCase) || !seen.Add(name)) continue;
                        found.Add((name, path));
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
            return found;
        });
    }

    /// <summary>The weather's colourful icon, still, and how to change it to another condition.</summary>
    internal static (Border Icon, Action<int?, bool> Update) StaticWeatherPicture(double size)
    {
        var host = new Border { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
        string? previous = null;
        return (host, (code, daylight) =>
        {
            string symbol = code.HasValue ? MainWindow.WeatherCondition(code, daylight).Item1 : "";
            if (previous == symbol) return;
            previous = symbol;
            var picture = MainWindow.ColourfulWeatherIcon(symbol, animate: false);
            host.Child = picture is null ? null : new Viewbox { Child = picture, IsHitTestVisible = false };
        });
    }

    /// <summary>The tray's icons once each: Explorer's imports can leave older registrations behind, and Windows Security shows once.</summary>
    internal static IEnumerable<NotifyIcon> VisibleTrayIcons(IEnumerable<NotifyIcon> icons)
    {
        var callbacks = new HashSet<(nint Window, uint Id)>();
        var guids = new HashSet<Guid>();
        bool securityShown = false;
        var visible = new List<NotifyIcon>();
        foreach (var icon in icons.Reverse())
        {
            if (icon.Icon is null || GetWindowThreadProcessId(icon.HWnd, out int pid) == 0) continue;
            if (callbacks.Contains((icon.HWnd, icon.UID)) || (icon.GUID != Guid.Empty && guids.Contains(icon.GUID))) continue;
            bool security = string.Equals(Path.GetFileName(AppIdentity.ImagePath(pid)), "SecurityHealthSystray.exe", StringComparison.OrdinalIgnoreCase);
            if (security && securityShown) continue;
            securityShown |= security;
            callbacks.Add((icon.HWnd, icon.UID));
            if (icon.GUID != Guid.Empty) guids.Add(icon.GUID);
            visible.Add(icon);
        }
        visible.Reverse();
        return visible;
    }

    /// <summary>Where the icon is, in screen pixels, so the app opens its menu or flyout beside it.</summary>
    internal static void Place(NotifyIcon icon, FrameworkElement cell)
    {
        if (PresentationSource.FromVisual(cell) is null) return;
        var corner = cell.PointToScreen(new Point(0, 0));
        var far = cell.PointToScreen(new Point(cell.ActualWidth, cell.ActualHeight));
        icon.Placement = new ManagedShell.Interop.NativeMethods.Rect { Left = (int)corner.X, Top = (int)corner.Y, Right = (int)(far.X - corner.X), Bottom = (int)(far.Y - corner.Y) };
    }

    /// <summary>The cursor as a window message packs it: x in the low word, y in the high word.</summary>
    internal static uint CursorParam()
    {
        GetCursorPos(out var point);
        return (uint)((point.Y & 0xFFFF) << 16 | (point.X & 0xFFFF));
    }
}
