using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace DeckIsland.Native;

// What the new Dock's Downloads and Wallpaper widgets read (Step 29): files still downloading in the Downloads folder, by the partial
// names browsers give them, and the desktop's wallpaper, stepped as Windows' slideshow steps it (IDesktopWallpaper).
internal static class DesktopActivity
{
    // Chromium's, Firefox's, Safari's and older browsers' names for a file still coming.
    private static readonly string[] Partial = [".crdownload", ".part", ".partial", ".download", ".opdownload"];

    internal static string? DownloadsFolder()
    {
        try
        {
            return SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out var path) == 0 ? path : null;
        }
        catch (Exception ex) when (ex is COMException or DllNotFoundException) { return null; }
    }

    /// <summary>Each file still downloading: its name without the partial ending, and its size so far.</summary>
    internal static IReadOnlyList<(string Path, string Name, long Bytes)> Downloading()
    {
        if (DownloadsFolder() is not { } folder || !Directory.Exists(folder)) return [];
        try
        {
            return [.. new DirectoryInfo(folder).EnumerateFiles()
                .Where(f => Partial.Contains(f.Extension, StringComparer.OrdinalIgnoreCase) && DateTime.Now - f.LastWriteTime < TimeSpan.FromMinutes(2))
                .Select(f => (f.FullName, System.IO.Path.GetFileNameWithoutExtension(f.Name), f.Length))];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>The picture the desktop shows now: Windows' copy of it, else the file it was set from.</summary>
    internal static string? WallpaperPath()
    {
        string transcoded = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Themes\TranscodedWallpaper");
        if (File.Exists(transcoded)) return transcoded;
        return Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop", "WallPaper", null) is string set && File.Exists(set) ? set : null;
    }

    /// <summary>The slideshow's next (1) or previous (-1) picture; false where the desktop has no slideshow.</summary>
    internal static bool StepWallpaper(int by)
    {
        try
        {
            var wallpaper = (IDesktopWallpaper)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD"))!)!;
            try { wallpaper.AdvanceSlideshow(null, by < 0 ? 1 : 0); return true; }
            finally { Marshal.ReleaseComObject(wallpaper); }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or NotImplementedException) { return false; }
    }

    private static T? Wall<T>(Func<IDesktopWallpaper, T> use)
    {
        try
        {
            var wallpaper = (IDesktopWallpaper)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD"))!)!;
            try { return use(wallpaper); }
            finally { Marshal.ReleaseComObject(wallpaper); }
        }
        catch (Exception ex) when (ex is COMException or InvalidCastException or NotImplementedException) { return default; }
    }

    // DESKTOP_WALLPAPER_POSITION: fill 4, fit 3, span 5 (all screens as one).
    private static int Position(string fit) => fit switch { "fit" => 3, "span" => 5, _ => 4 };

    /// <summary>Sets a picture as the wallpaper of every screen, with the fit (fill, fit, span), as Windows' own Settings do; false if it could not.</summary>
    internal static bool SetWallpaper(string path, string fit) => Wall(w => { w.SetPosition(Position(fit)); w.SetWallpaper(null, path); return true; });

    /// <summary>Changes how the wallpaper in place fills the screen.</summary>
    internal static bool SetWallpaperFit(string fit) => Wall(w => { w.SetPosition(Position(fit)); return true; });

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out string path);

    // Only the members before AdvanceSlideshow are declared for their place in the table; none of them is called.
    [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDesktopWallpaper
    {
        void SetWallpaper(string? monitor, string path);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetWallpaper(string? monitor);
        [return: MarshalAs(UnmanagedType.LPWStr)] string GetMonitorDevicePathAt(uint index);
        uint GetMonitorDevicePathCount();
        void GetMonitorRECT(string monitor, out long rect);
        void SetBackgroundColor(uint color);
        uint GetBackgroundColor();
        void SetPosition(int position);
        int GetPosition();
        void SetSlideshow(IntPtr items);
        IntPtr GetSlideshow();
        void SetSlideshowOptions(int options, uint tick);
        void GetSlideshowOptions(out int options, out uint tick);
        void AdvanceSlideshow(string? monitor, int direction);
    }
}
