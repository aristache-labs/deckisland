using System.IO;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using DeckIsland.Core;
using DeckIsland.Native;
using Microsoft.Win32;

namespace DeckIsland;

// The accent colour taken from the desktop's picture (Settings.AccentFromWallpaper): read small and off the UI thread, at the
// start and whenever the picture changes. Windows does not announce every change (a slideshow, another wallpaper program), and
// may announce one before the new picture is written, so the file is also looked at every few seconds while the setting is on.
public partial class App
{
    private int _wallpaperRead;
    private string? _wallpaperSeen;
    private DispatcherTimer? _wallpaperWatch;

    internal async void RefreshWallpaperAccent()
    {
        if (!ShownSettings.Append(Settings).Any(settings => settings.AccentFromWallpaper)) { _wallpaperWatch?.Stop(); return; }
        if (_wallpaperWatch is null)
        {
            _wallpaperWatch = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(10) };
            _wallpaperWatch.Tick += (_, _) => { if (!Exiting) RefreshWallpaperAccent(); };
        }
        _wallpaperWatch.Start();
        string stamp = WallpaperStamp();
        if (stamp == _wallpaperSeen) return;
        int read = ++_wallpaperRead;
        var colors = await Task.Run(WallpaperColors);
        // Not readable (still being written): the accent stays, and the next look tries again.
        if (read != _wallpaperRead || Exiting || colors is null) return;
        _wallpaperSeen = stamp;
        PanelTheme.WallpaperColors = colors;
        ApplyPanelTheme();
    }

    // Which picture the desktop shows now: cheap enough to ask every few seconds.
    private static string WallpaperStamp()
    {
        try
        {
            var set = Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop", "WallPaper", null) as string;
            var file = DesktopActivity.WallpaperPath() is { } path ? new FileInfo(path) : null;
            return $"{set}|{file?.LastWriteTimeUtc.Ticks}|{file?.Length}";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return ""; }
    }

    private static ThemeColor[]? WallpaperColors()
    {
        try
        {
            // A plain colour leaves the last picture's copy behind: it is not the desktop's picture any more.
            if (Registry.GetValue(@"HKEY_CURRENT_USER\Control Panel\Desktop", "WallPaper", null) is "") return [];
            if (DesktopActivity.WallpaperPath() is not { } path) return [];
            var picture = new BitmapImage();
            picture.BeginInit();
            picture.UriSource = new Uri(path);
            picture.DecodePixelWidth = 64;
            picture.CacheOption = BitmapCacheOption.OnLoad;
            picture.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            picture.EndInit();
            picture.Freeze();
            return MusicBackdrop.Palette(picture).Select(c => new ThemeColor(255, c.R, c.G, c.B)).ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException or FormatException or System.Runtime.InteropServices.COMException or ArgumentException) { return null; }
    }
}
