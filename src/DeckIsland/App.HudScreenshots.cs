using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using DeckIsland.Core;
using DeckIsland.Core.Notices;
using DeckIsland.Native;

namespace DeckIsland;

// The readout for a screenshot Windows has just saved: its picture and name; a click opens it.
public partial class App
{
    private string? _shotShown;

    // shortcut: a screenshot folder that appears later is watched from the next start.
    private void StartScreenshots()
    {
        string folder = ScreenShots.ShotFolder;
        if (!Directory.Exists(folder)) return;
        var watcher = new FileSystemWatcher(folder) { NotifyFilter = NotifyFilters.FileName, EnableRaisingEvents = true };
        watcher.Created += (_, e) => Dispatcher.BeginInvoke(() => _ = ScreenshotSaved(e.FullPath));
        watcher.Renamed += (_, e) => Dispatcher.BeginInvoke(() => _ = ScreenshotSaved(e.FullPath));
        _hudSources.Add(watcher);
    }

    private async Task ScreenshotSaved(string path)
    {
        // DeckIsland's own captures say so on their page.
        if (!Settings.HudScreenshots || path == ScreenShots.LastSaved || path == _shotShown) return;
        var picture = await Task.Run(() => Thumbnail(path));
        if (picture is null || !Settings.HudScreenshots || path == _shotShown || SnippingToolSaidSo()) return;
        _shotShown = path;
        ShowHud(new("screenshot", HudIcon.Display, Loc.T("截图已保存", "Screenshot saved"), Hold: TimeSpan.FromSeconds(5),
            Label: Loc.T("截图已保存，单击打开：", "Screenshot saved, click to open: ") + Path.GetFileName(path),
            Body: Path.GetFileName(path), Picture: picture, OpenPath: path));
    }

    // Snipping Tool's own Windows notification of the same screenshot, when DeckIsland shows those.
    private bool SnippingToolSaidSo()
    {
        var now = DateTimeOffset.UtcNow;
        return Notices.Hub.Notices.Any(notice => notice.AppKey.Contains("ScreenSketch", StringComparison.OrdinalIgnoreCase)
            && now - notice.ReceivedAt < TimeSpan.FromSeconds(5) && Notices.Level(notice, now) != NoticeLevel.Silent);
    }

    // The middle of the picture as a small square PNG, once the file is whole; null for another file or one that cannot be read.
    internal static byte[]? Thumbnail(string path)
    {
        long before = -1;
        for (int attempt = 0; attempt < 20; attempt++)
        {
            Thread.Sleep(300);
            try
            {
                var file = new FileInfo(path);
                if (!file.Exists || !ScreenshotFiles.JustTaken(path, file.LastWriteTimeUtc, DateTime.UtcNow)) return null;
                long size = file.Length;
                if (size == 0 || size != before) { before = size; continue; }
                // Others may still write or replace it: a lock here could make their save fail.
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                var image = new BitmapImage();
                image.BeginInit(); image.StreamSource = stream; image.DecodePixelHeight = 96; image.CacheOption = BitmapCacheOption.OnLoad; image.EndInit();
                int side = Math.Min(image.PixelWidth, image.PixelHeight);
                var square = new CroppedBitmap(image, new Int32Rect((image.PixelWidth - side) / 2, (image.PixelHeight - side) / 2, side, side));
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(square));
                using var small = new MemoryStream();
                encoder.Save(small);
                return small.ToArray();
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or ArgumentException) { }
        }
        return null;
    }

    // A click on a readout that has a file: opens it in its own app and ends the readout.
    internal void OpenHudFile(HudMessage message)
    {
        ClearHud(message.Key);
        if (message.Page is { } page) { OpenSettingsPage(page); return; }
        try { Process.Start(new ProcessStartInfo(message.OpenPath!) { UseShellExecute = true })?.Dispose(); }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or FileNotFoundException) { } // deleted meanwhile, or no app opens it
    }
}
