using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Threading;
using DeckIsland.Core;

namespace DeckIsland;

/// <summary>One picture of the collection: its Pixabay page, the small preview, the file to download (the largest the key may read), its author and size.</summary>
internal sealed record CommonsPicture(string Title, string ThumbUrl, string FileUrl, string Author, string Page, int Width, int Height);

// The Wallpapers panel's data and actions (DockReplacementBar.WallpaperPanel.cs). The Collection is Pixabay's search (a free API key of the
// user's own, kept encrypted for this Windows account), newest first, or a search of their choosing. A picture is downloaded only when it
// is picked, never hotlinked, as Pixabay's terms ask; a search's results are kept for the session, not asked again each time the panel
// opens. The panel's own choices live in wallpaper.json beside the downloads, so a pick does not touch the bar's settings and close the panel.
internal static class DockWallpapers
{
    public sealed record WallState(string Source = "collection", string Folder = "", string Fit = "fill", int Every = 0, string Current = "", string Query = "", string Feed = "latest", string Category = "", bool RandomOrder = false);
    public static readonly int[] Intervals = [0, 15, 60, 1440];

    private const string Api = "https://pixabay.com/api/";
    private static string KeyFile => Path.Combine(Folder, "pixabay.key");
    private static string? _key;
    private static readonly HttpClient Http = Client();
    private static readonly string Folder = Path.Combine(Core.Showcase.DataFolder, "wallpapers");
    private static string StateFile => Path.Combine(Folder, "wallpaper.json");
    private static WallState? _state;
    private static DispatcherTimer? _timer;
    private static DateTimeOffset _nextChange;
    private static TimeSpan _rotationInterval;
    private static bool _rotating;

    // The pictures the panel has listed so far, in the order Next follows.
    public static readonly List<CommonsPicture> Listed = [];
    public static event Action? Changed;

    private static HttpClient Client()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        // Wikimedia asks every client to name itself.
        http.DefaultRequestHeaders.UserAgent.ParseAdd("DeckIsland-Wallpapers/1.0 (Windows desktop widget)");
        return http;
    }

    public static WallState State
    {
        get
        {
            if (_state is not null) return _state;
            try { _state = JsonSerializer.Deserialize<WallState>(File.ReadAllText(StateFile)); }
            catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { }
            return _state ??= new WallState();
        }
    }

    // What the Collection shows: Pixabay's order (newest, popular) or its editor's choice, and a category (the code it takes, "" for all).
    public static readonly (string Code, string En, string Zh)[] Feeds = [("latest", "Newest", "最新"), ("popular", "Trending (popular)", "热门"), ("editors", "Editor's choice (featured)", "编辑精选")];
    public static readonly (string Code, string En, string Zh)[] Categories =
    [
        ("", "All categories", "全部分类"), ("backgrounds", "Backgrounds", "背景"), ("nature", "Nature", "自然"), ("places", "Places", "地点"), ("travel", "Travel", "旅行"), ("buildings", "Buildings", "建筑"),
        ("animals", "Animals", "动物"), ("science", "Science", "科学"), ("computer", "Computer", "电脑"), ("industry", "Industry", "工业"), ("transportation", "Transportation", "交通"), ("music", "Music", "音乐"),
        ("sports", "Sports", "运动"), ("food", "Food", "食物"), ("fashion", "Fashion", "时尚"), ("feelings", "Feelings", "情感"), ("people", "People", "人物"), ("business", "Business", "商务"),
        ("education", "Education", "教育"), ("health", "Health", "健康"), ("religion", "Religion", "宗教"),
    ];

    /// <summary>"Trending · Nature", for the panel's credit line.</summary>
    public static string FeedLabel()
    {
        var s = State;
        var feed = Feeds.FirstOrDefault(f => f.Code == s.Feed, Feeds[0]);
        var category = Categories.FirstOrDefault(c => c.Code == s.Category, Categories[0]);
        return $"Pixabay · {Loc.T(feed.Zh, feed.En)}" + (category.Code.Length > 0 ? " · " + Loc.T(category.Zh, category.En) : "") + (s.Query.Length > 0 ? $" · “{s.Query}”" : "");
    }

    public static void Save(WallState state)
    {
        var before = State;
        bool collectionChanged = before.Query != state.Query || before.Feed != state.Feed || before.Category != state.Category;
        if (collectionChanged) { Listed.Clear(); _page = 0; }
        _state = state;
        try { Directory.CreateDirectory(Folder); File.WriteAllText(StateFile, JsonSerializer.Serialize(state)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        Configure(restart: before.Source != state.Source || before.Folder != state.Folder || before.Current != state.Current ||
            (state.Source == "collection" && collectionChanged));
        Changed?.Invoke();
    }

    private static int _page;

    /// <summary>Pixabay's API key, as the user saved it (kept encrypted for this Windows account); empty until one is.</summary>
    public static string Key
    {
        get
        {
            if (_key is not null) return _key;
            try { _key = System.Text.Encoding.UTF8.GetString(System.Security.Cryptography.ProtectedData.Unprotect(File.ReadAllBytes(KeyFile), null, System.Security.Cryptography.DataProtectionScope.CurrentUser)); }
            catch (Exception ex) when (ex is IOException or System.Security.Cryptography.CryptographicException or UnauthorizedAccessException) { _key = ""; }
            return _key;
        }
    }

    public static void SetKey(string key)
    {
        key = key.Trim();
        _key = key;
        try
        {
            Directory.CreateDirectory(Folder);
            if (key.Length == 0) File.Delete(KeyFile);
            else File.WriteAllBytes(KeyFile, System.Security.Cryptography.ProtectedData.Protect(System.Text.Encoding.UTF8.GetBytes(key), null, System.Security.Cryptography.DataProtectionScope.CurrentUser));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        Listed.Clear(); _page = 0;
        Changed?.Invoke();
    }

    /// <summary>The first page of the search (first) or the next; the pictures it added, wide ones at least Full HD.</summary>
    public static async Task<List<CommonsPicture>> PageAsync(bool first, CancellationToken token)
    {
        if (Key.Length == 0) return [];
        if (first) { Listed.Clear(); _page = 0; }
        string url = Api + "?key=" + Uri.EscapeDataString(Key) + "&q=" + Uri.EscapeDataString(State.Query.Trim()) + "&image_type=photo&orientation=horizontal&min_width=1920&min_height=1080"
            + "&safesearch=true&order=" + (State.Feed == "popular" ? "popular" : "latest") + (State.Feed == "editors" ? "&editors_choice=true" : "")
            + (State.Category.Length > 0 ? "&category=" + Uri.EscapeDataString(State.Category) : "") + "&per_page=30&page=" + (++_page);
        using var response = await Http.GetAsync(url, token);
        if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests) throw new HttpRequestException("Pixabay's rate limit");
        if (!response.IsSuccessStatusCode) { _page--; throw new HttpRequestException("Pixabay answered " + (int)response.StatusCode, null, response.StatusCode); }
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
        var list = new List<CommonsPicture>();
        if (doc.RootElement.TryGetProperty("hits", out var hits))
            foreach (var hit in hits.EnumerateArray())
            {
                // The original and the Full HD copy come only with the full API access Pixabay grants on request; the 1280 px one is what a plain key gets.
                string file = Str(hit, "imageURL") is { Length: > 0 } original ? original : Str(hit, "fullHDURL") is { Length: > 0 } hd ? hd : Str(hit, "largeImageURL");
                if (file.Length == 0) continue;
                list.Add(new CommonsPicture("pixabay-" + hit.GetProperty("id").GetInt64(), Str(hit, "webformatURL"), file, Str(hit, "user"), Str(hit, "pageURL"),
                    hit.TryGetProperty("imageWidth", out var w) ? w.GetInt32() : 0, hit.TryGetProperty("imageHeight", out var h) ? h.GetInt32() : 0));
            }
        Listed.AddRange(list);
        return list;
    }

    private static string Str(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";

    public static Task<byte[]> BytesAsync(string url, CancellationToken token) => Http.GetByteArrayAsync(url, token);

    /// <summary>The picture on this PC; downloaded the first time it is picked.</summary>
    public static async Task<string?> DownloadAsync(CommonsPicture picture, CancellationToken token)
    {
        Directory.CreateDirectory(Folder);
        string extension = Path.GetExtension(new Uri(picture.FileUrl).AbsolutePath);
        string path = Path.Combine(Folder, picture.Title + (extension.Length is > 1 and < 6 ? extension : ".jpg"));
        if (File.Exists(path)) return path;
        var bytes = await Http.GetByteArrayAsync(picture.FileUrl, token).ConfigureAwait(false);
        string part = path + ".part";
        await File.WriteAllBytesAsync(part, bytes, token).ConfigureAwait(false);
        File.Move(part, path, overwrite: true);
        return path;
    }

    public static readonly string[] Extensions = [".jpg", ".jpeg", ".png", ".bmp", ".webp"];

    /// <summary>The pictures of a folder, by name; empty where it cannot be read.</summary>
    public static List<string> FolderPictures(string folder)
    {
        try { return [.. Directory.EnumerateFiles(folder).Where(f => Extensions.Contains(Path.GetExtension(f), StringComparer.OrdinalIgnoreCase)).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).Take(300)]; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return []; }
    }

    /// <summary>Sets a picture of the collection (downloading it first) or of the folder as the wallpaper; the path set, or null.</summary>
    public static async Task<string?> SetAsync(CommonsPicture? picture, string? path, CancellationToken token = default)
    {
        string? file = path ?? (picture is null ? null : await DownloadAsync(picture, token));
        if (file is null || !File.Exists(file)) return null;
        if (!Native.DesktopActivity.SetWallpaper(file, State.Fit)) return null;
        Save(State with { Current = picture?.Title ?? file });
        return file;
    }

    public static void SetFit(string fit)
    {
        Native.DesktopActivity.SetWallpaperFit(fit);
        Save(State with { Fit = fit });
    }

    /// <summary>The next (1) or previous (-1) picture of the chosen source; false where there is none.</summary>
    public static async Task<bool> StepAsync(int by, bool automatic = false)
    {
        var state = State;
        if (automatic && state.Every <= 0) return false;
        bool random = automatic && state.RandomOrder;
        try
        {
            if (state.Source == "folder")
            {
                var files = FolderPictures(state.Folder);
                if (files.Count == 0) return false;
                int at = files.FindIndex(f => string.Equals(f, state.Current, StringComparison.OrdinalIgnoreCase));
                return await SetAsync(null, files[PictureIndex(at, files.Count, by, random)]) is not null;
            }
            if (Listed.Count == 0) await PageAsync(true, CancellationToken.None);
            if (Listed.Count == 0) return false;
            int index = Listed.FindIndex(p => p.Title == state.Current);
            return await SetAsync(Listed[PictureIndex(index, Listed.Count, by, random)], null) is not null;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or IOException or KeyNotFoundException or InvalidOperationException) { return false; }
    }

    private static int PictureIndex(int current, int count, int by, bool random)
    {
        if (!random) return ((current < 0 ? (by > 0 ? -1 : 0) : current) + by + count) % count;
        if (current < 0 || count == 1) return Random.Shared.Next(count);

        int next = Random.Shared.Next(count - 1);
        return next < current ? next : next + 1;
    }

    /// <summary>Starts rotation from the Dock lifecycle and preserves its deadline when reapplied.</summary>
    public static void Configure(bool restart = false)
    {
        var interval = TimeSpan.FromMinutes(State.Every);
        if (interval <= TimeSpan.Zero) { _timer?.Stop(); SaveNextChange(null); return; }
        if (!restart && _timer is { IsEnabled: true } && _rotationInterval == interval) return;

        // The first time since the app started, the saved deadline stands: a day's wait must not begin again with every start.
        var latest = DateTimeOffset.UtcNow + interval;
        var saved = !restart && _rotationInterval == default ? SavedNextChange() : null;
        _rotationInterval = interval;
        _nextChange = saved is { } at && at < latest ? at : latest;
        SaveNextChange(_nextChange);
        // A short dispatcher tick checks the wall-clock deadline, including after Windows resumes.
        _timer ??= new DispatcherTimer(TimeSpan.FromSeconds(10), DispatcherPriority.Background, OnTick,
            System.Windows.Application.Current?.Dispatcher ?? Dispatcher.CurrentDispatcher);
        _timer.Start();
    }

    private static string NextChangeFile => Path.Combine(Folder, "wallpaper-next.txt");

    private static DateTimeOffset? SavedNextChange()
    {
        try { return DateTimeOffset.TryParse(File.ReadAllText(NextChangeFile), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out var at) ? at : null; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    private static void SaveNextChange(DateTimeOffset? at)
    {
        try
        {
            if (at is not { } time) { File.Delete(NextChangeFile); return; }
            Directory.CreateDirectory(Folder);
            File.WriteAllText(NextChangeFile, time.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static async void OnTick(object? sender, EventArgs e)
    {
        var now = DateTimeOffset.UtcNow;
        if (_rotating || now < _nextChange) return;

        _nextChange = now + _rotationInterval;
        SaveNextChange(_nextChange);
        _rotating = true;
        try { await StepAsync(1, automatic: true); }
        finally { _rotating = false; }
    }
}
