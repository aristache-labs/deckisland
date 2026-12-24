using System.Windows.Media.Imaging;
using DeckIsland.Core;
using DeckIsland.Native;
using Microsoft.Win32;

namespace DeckIsland;

// The accent colour taken from the desktop's picture (Settings.AccentFromWallpaper): read small and off the UI thread, at the
// start, when the setting changes and when Windows says the desktop did.
public partial class App
{
    private int _wallpaperRead;

    internal async void RefreshWallpaperAccent()
    {
        if (!ShownSettings.Append(Settings).Any(settings => settings.AccentFromWallpaper)) return;
        int read = ++_wallpaperRead;
        var colors = await Task.Run(WallpaperColors);
        if (read != _wallpaperRead || Exiting) return;
        PanelTheme.WallpaperColors = colors;
        ApplyPanelTheme();
    }

    private static ThemeColor[] WallpaperColors()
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
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or NotSupportedException or FormatException or System.Runtime.InteropServices.COMException or ArgumentException) { return []; }
    }
}
