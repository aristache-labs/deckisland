using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using DeckIsland.Core;
namespace DeckIsland;
// Ported from BrimDeck. The data layer: fetching, the current location, snapshots on disk and the local hour history.
internal static class WeatherData
{
    internal sealed class State
    {
        private readonly Func<DeckSettings> _settings;
        internal State(Func<DeckSettings> settings) { _settings = settings; }
        public List<City> Cities { get => _settings().WeatherCities; set => _settings().WeatherCities = value; }
        public int Selected { get => _settings().WeatherSelected; set => _settings().WeatherSelected = value; }
        public WeatherSettings Schedule { get => _settings().Weather; set => _settings().Weather = value; }
        public bool TrySnapshot(string key, out WeatherSnapshot snapshot) => TryReadSnapshot(key, out snapshot);
        // 自动定位指针：最近一次定位到的实际城市键。快照一律按真实城市键存（定位映射选择的城市/区），
        // "auto" 只作指向，供重启后免定位直接命中缓存、设置页「当前位置」行取数。

        public string AutoKey { get => _autoKey.EndsWith("|" + Schedule.SourceFor(null), StringComparison.Ordinal) ? _autoKey : ""; }
        public City? LocatedCity { get; set; }
        public string DisplayAutoKey => LocatedCity is { } city ? CacheKey(city, Schedule.SourceFor(null)) : AutoKey;
        public string KeyFor(City city) => CacheKey(city, Schedule.SourceFor(city));
    }
    private sealed class SnapshotFile { public string Key {get;set;}=""; public WeatherSnapshot? Value {get;set;} }
    // 快照持有结构化 nullable 对象：CurrentPart/DayPoint 用 public 字段（合并时 ref 写入），必须 IncludeFields 才会落盘。
    // 缺字段是 null，WhenWritingNull 直接不写；缩进让缓存可读。
    private static readonly JsonSerializerOptions WeatherJson=new() {WriteIndented=true,IncludeFields=true,Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,NumberHandling=System.Text.Json.Serialization.JsonNumberHandling.AllowNamedFloatingPointLiterals,DefaultIgnoreCondition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull};
    // 已落盘的快照时间：同一条数据没有更新就不再重复写盘，刷新一座城只碰一个文件。
    private static readonly object SnapLock=new();
    private static readonly Dictionary<string,DateTimeOffset> Written=new(StringComparer.Ordinal);
    private static readonly Dictionary<string, WeatherSnapshot> Snapshots = new(StringComparer.Ordinal);
    private static string _autoKey = "";
    private static int _started;
    // 进程内只做一次：清理过期缓存条目、恢复当日请求计数。
    private static void Start()
    {
        if(Interlocked.Exchange(ref _started,1)==1)return;
        WeatherFiles.Ensure(WeatherFiles.Snapshots);
        WeatherCache.Prune(TimeSpan.FromDays(14));
        RequestGate.Restore();
        // 自动定位指针（weather/auto.json，与快照分开放，避免混进快照枚举）：
        // 快照都按真实城市键存，"auto" 只是映射，重启后靠它免定位命中缓存。
        try
        {
            string pointer=Path.Combine(WeatherFiles.Root,"weather","auto.json");
            if(File.Exists(pointer)&&JsonSerializer.Deserialize<SnapshotFile>(File.ReadAllText(pointer),WeatherJson) is { Key.Length:>0 } entry)_autoKey=entry.Key;
        }
        catch { }
    }
    internal static State Load(Func<DeckSettings> settings)
    {
        Start();
        return new State(settings);
    }
    private static bool TryReadSnapshot(string key, out WeatherSnapshot snapshot)
    {
        lock (SnapLock)
        {
            if (Snapshots.TryGetValue(key, out snapshot!)) return true;
            if (key.Length == 0) return false;
            try
            {
                var path = Path.Combine(WeatherFiles.Snapshots, WeatherFiles.Name(key, ".json"));
                if (!File.Exists(path)) return false;
                var entry = JsonSerializer.Deserialize<SnapshotFile>(File.ReadAllText(path), WeatherJson);
                if (entry?.Key != key || entry.Value is null) return false;
                snapshot = entry.Value;
                snapshot.CityKey = key;
                Snapshots[key] = snapshot;
                Written[key] = snapshot.FetchedAt;
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return false; }
        }
    }

    internal static void ReleaseCachedSnapshots()
    {
        lock (SnapLock)
        {
            foreach (var key in Written.Keys) Snapshots.Remove(key);
            Written.Clear();
        }
    }
    internal static void SaveSnapshot(string key,WeatherSnapshot snapshot,string? autoKey=null)
    {
        lock(SnapLock)
        {
            TryReadSnapshot(key, out var previous);
            if (previous is not null && previous.FetchedAt > snapshot.FetchedAt) return;
            Snapshots[key] = snapshot;
            if (!Written.TryGetValue(key, out var at) || at != snapshot.FetchedAt || !ReferenceEquals(previous, snapshot))
            {
                if(WeatherFiles.WriteAtomic(Path.Combine(WeatherFiles.Snapshots,WeatherFiles.Name(key,".json")),JsonSerializer.Serialize(new SnapshotFile{Key=key,Value=snapshot},WeatherJson)))
                {
                    Written[key]=snapshot.FetchedAt;
                }
                else Written.Remove(key);
            }
            if(autoKey is {Length:>0})
            {
                _autoKey = autoKey;
                WeatherFiles.WriteAtomic(Path.Combine(WeatherFiles.Root,"weather","auto.json"),JsonSerializer.Serialize(new SnapshotFile{Key=autoKey},WeatherJson));
            }
        }
        RequestGate.Flush();
    }
    // How the last location was found: by Windows (always, in DeckIsland: it has no network-address fallback).
    internal static bool LocatedByWindows { get; private set; }
    // Nothing is fetched or located (tests and previews that must not reach the network).
    internal static bool Offline { get; set; }
    // Whether a location was found since DeckIsland started.
    internal static bool Located { get; private set; }
    // The current location: Windows' position (App.WindowsWeatherPoint), named by BigDataCloud (Weather.ResolveDeviceLocation),
    // as DeckIsland located the weather before the port. Without a name it is still the place the weather is for.
    internal static async Task<City?> LocateAsync(WeatherSettings settings, CancellationToken token)
    {
        if (await App.WindowsWeatherPoint(token) is not { } point) return null;
        string? label = null;
        try { label = await Weather.ResolveDeviceLocation(point, token); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { }
        LocatedByWindows = Located = true;
        string name = label is { Length: > 0 } ? City.Compose(label.Split(", ")) : Loc.T("当前位置", "Current location");
        return new City(name, point.Latitude, point.Longitude);
    }

    // 天气聚合入口：当前、逐时、逐日（含昨天）、日升日落与空气质量由 WeatherAggregator 统一拼装。
    // Fresh：这一次取到了新数据；为 false 时返回的是同城上次成功的快照（或空快照），界面据此显示“更新失败”。
    // 这一轮全部退回过期缓存时也算失败，快照的 FetchedAt 改为那份缓存的时间。
    internal static string CacheKey(City city, string sourceId) => WeatherKeys.CacheKey(city, sourceId);
    internal static async Task<(WeatherSnapshot Snapshot, bool Fresh)> CurrentAsync(City city, WeatherSettings schedule, string sourceId, CancellationToken token, Action<WeatherSnapshot>? progress = null)
    {
        WeatherSnapshot snapshot;
        WeatherCache.Outcome outcome;
        using (WeatherCache.Watch(out outcome))
            snapshot = await WeatherAggregator.FetchAsync(city, schedule, sourceId, token, progress is null ? null : partial =>
            {
                token.ThrowIfCancellationRequested();
                progress(partial);
            });
        token.ThrowIfCancellationRequested();
        if (System.Windows.Application.Current is App app) WeatherNotices.Check(app, city, snapshot);
        bool fresh = HasWeather(snapshot) && !outcome.Failed;
        if (HasWeather(snapshot))
        {
            // Not new: the data is as old as the newest outdated copy that stood in, else as the snapshot shown before.
            if (!fresh) snapshot.FetchedAt = outcome.OutdatedAt?.ToLocalTime() ?? (TryReadSnapshot(CacheKey(city, sourceId), out var before) ? before.FetchedAt : snapshot.FetchedAt);
            return (snapshot, fresh);
        }
        // 预警返回有效空列表也是成功，但不能因此把同城上次成功的实况/预报当成缺测覆盖掉。
        if (TryReadSnapshot(CacheKey(city, sourceId), out var cached))
        {
            if (snapshot.Sources.ContainsKey("Warning") || snapshot.Sources.ContainsKey("Indices"))
            {
                cached = cached.ShallowCopy();
                if (snapshot.Sources.ContainsKey("Warning")) cached.Warnings = [.. snapshot.Warnings];
                if (snapshot.Sources.ContainsKey("Indices")) cached.Indices = [.. snapshot.Indices];
                cached.Sources = new Dictionary<string, string>(cached.Sources, StringComparer.Ordinal);
                foreach (var (domain, source) in snapshot.Sources) cached.Sources[domain] = source;
            }
            return (cached, false);
        }
        return (snapshot, false);
    }

    // 只有天气相关域的成功才算一次可用取数；只有预警/指数成功时回退同城缓存的天气。
    internal static bool HasWeather(WeatherSnapshot snapshot)
        => snapshot.Temperature is { } t && double.IsFinite(t) || snapshot.Sources.Keys.Any(domain =>
            domain is "Current" or "Hourly" or "Daily" or "Air" or "History" or "Minutely");
}
