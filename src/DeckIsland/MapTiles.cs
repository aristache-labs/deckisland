using System.IO;
using System.Net.Http;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DeckIsland.Core;

namespace DeckIsland;

// The rain map's pictures, by OpenStreetMap's tile rules: a client that names itself, only what is on screen, two at a time, and each
// kept on disk for as long as the server says, seven days at least. A kept file's time is when it goes out of date.
internal static class MapTiles
{
    private static readonly HttpClient Http = Client();
    private static readonly SemaphoreSlim Slots = new(2);
    private static readonly TimeSpan OldTiles = TimeSpan.FromDays(30);
    private const int MostTiles = 600, LargestTile = 1 << 20;
    private static DateTime _pausedUntil;
    private static int _tidied;

    private static string Folder => Path.Combine(WeatherFiles.Root, "map-tiles");

    private static HttpClient Client()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = LargestTile };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("DeckIsland-RainMap/1.0 (Windows desktop app)");
        return http;
    }

    public static async Task<BitmapSource?> GetAsync(string? server, MapTile tile, bool dark, CancellationToken token)
    {
        if (RainMap.TileUrl(server, tile) is not { } url) return null;
        if (Interlocked.Exchange(ref _tidied, 1) == 0) _ = Task.Run(Tidy, CancellationToken.None);
        string file = Path.Combine(Folder, WeatherFiles.Name(url, ".png"));
        var (kept, current) = await Task.Run(() => Kept(file, dark), token);
        if (current || WeatherData.Offline || DateTime.UtcNow < _pausedUntil) return kept;
        await Slots.WaitAsync(token);
        try
        {
            using var answer = await Http.GetAsync(url, token);
            // Told to stop: no more requests for a while.
            if ((int)answer.StatusCode is 403 or 418 or 429) _pausedUntil = DateTime.UtcNow.AddMinutes(30);
            if (!answer.IsSuccessStatusCode) return kept;
            var bytes = await answer.Content.ReadAsByteArrayAsync(token);
            var until = DateTime.UtcNow + RainMap.KeepFor(answer.Headers.CacheControl?.MaxAge);
            return await Task.Run(() =>
            {
                if (Picture(bytes, dark) is not { } picture) return kept;
                Keep(file, bytes, until);
                return picture;
            }, token);
        }
        catch (Exception ex) when (ex is HttpRequestException || ex is OperationCanceledException && !token.IsCancellationRequested) { return kept; }
        finally { Slots.Release(); }
    }

    private static (BitmapSource? Picture, bool Current) Kept(string file, bool dark)
    {
        try { return File.Exists(file) && Picture(File.ReadAllBytes(file), dark) is { } picture ? (picture, File.GetLastWriteTimeUtc(file) > DateTime.UtcNow) : (null, false); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return (null, false); }
    }

    private static void Keep(string file, byte[] bytes, DateTime until)
    {
        string temporary = $"{file}.{Guid.NewGuid():N}.tmp";
        try
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllBytes(temporary, bytes);
            File.SetLastWriteTimeUtc(temporary, until);
            File.Move(temporary, file, true);
        }
        // The map is shown all the same; it is only asked for again next time.
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    // In grey, so the rain is the only colour on the map; light on dark for a dark panel.
    private static BitmapSource? Picture(byte[] bytes, bool dark)
    {
        try
        {
            var grey = new FormatConvertedBitmap(BitmapFrame.Create(new MemoryStream(bytes), BitmapCreateOptions.None, BitmapCacheOption.OnLoad), PixelFormats.Gray8, null, 0);
            int stride = (grey.PixelWidth + 3) / 4 * 4;
            var pixels = new byte[stride * grey.PixelHeight];
            grey.CopyPixels(pixels, stride, 0);
            if (dark) for (int i = 0; i < pixels.Length; i++) pixels[i] = (byte)(255 - pixels[i]);
            var picture = BitmapSource.Create(grey.PixelWidth, grey.PixelHeight, 96, 96, PixelFormats.Gray8, null, pixels, stride);
            picture.Freeze();
            return picture;
        }
        catch (Exception ex) when (ex is NotSupportedException or IOException or FormatException or ArgumentException or InvalidOperationException) { return null; }
    }

    private static void Tidy()
    {
        try
        {
            if (!Directory.Exists(Folder)) return;
            var files = new DirectoryInfo(Folder).GetFiles().OrderByDescending(file => file.LastWriteTimeUtc).ToList();
            foreach (var file in files.Where((file, i) => i >= MostTiles || file.LastWriteTimeUtc < DateTime.UtcNow - OldTiles)) file.Delete();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
