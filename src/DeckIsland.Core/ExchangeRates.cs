using System.Globalization;
using System.Text.Json;

namespace DeckIsland.Core;

public sealed record CurrencyRate(string Code, decimal Rate, DateOnly Date);

// The Converter's currencies: the BNR reference rates (RON per unit) through cursbnr.ro, re-based on the chosen base currency. Rates are fetched at most once a day (or when the base changes), cached in
// exchange-rates.json, and kept as they were when a fetch fails.
public sealed class ExchangeRates : IDisposable
{
    public const string RatesSource = "https://www.cursbnr.ro/api/v1/rates?all";
    public static readonly TimeSpan RefreshInterval = TimeSpan.FromDays(1);
    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly string _cacheFile;
    private readonly Func<DateTimeOffset> _now;
    private readonly SemaphoreSlim _gate = new(1);
    private readonly object _sync = new();
    private Dictionary<string, CurrencyRate> _rates = new(StringComparer.Ordinal);
    private Dictionary<string, string> _names = new(StringComparer.Ordinal);
    // A failed fetch is tried again after this, not on every call.
    public static readonly TimeSpan RetryInterval = TimeSpan.FromMinutes(15);
    private DateTimeOffset? _lastAttempt;
    private string? _lastAttemptBase;

    public string Base { get; private set; } = "";
    public DateTimeOffset? UpdatedAt { get; private set; }
    public string? LastError { get; private set; }
    public event Action? Changed;

    public ExchangeRates(string directory, HttpClient? http = null, Func<DateTimeOffset>? now = null)
    {
        _cacheFile = Path.Combine(directory, "exchange-rates.json");
        _http = http ?? new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { Timeout = TimeSpan.FromSeconds(15) };
        _ownsHttp = http is null; _now = now ?? (() => DateTimeOffset.UtcNow);
        try
        {
            if (!File.Exists(_cacheFile)) return;
            var cache = JsonSerializer.Deserialize<Cache>(File.ReadAllText(_cacheFile));
            if (cache is null || NormalizeCode(cache.Base) is not { } baseCode || cache.Rates is null || cache.UpdatedAt > _now().AddMinutes(5)) throw new InvalidDataException();
            Set(baseCode, cache.Rates, cache.Names ?? [], cache.UpdatedAt);
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException or InvalidDataException)
        { LastError = Loc.T("汇率缓存不可用", "The rate cache is unavailable"); }
    }

    // Three letters A-Z, upper-cased; anything else is not a currency code.
    public static string? NormalizeCode(string? code)
    {
        code = (code ?? "").Trim().ToUpperInvariant();
        return code.Length == 3 && code.All(c => c is >= 'A' and <= 'Z') ? code : null;
    }

    // Every known currency (the base included), by code.
    public IReadOnlyList<string> Codes
    {
        get { lock (_sync) return [.. _rates.Keys.Append(Base).Where(code => code.Length > 0).Distinct().Order(StringComparer.Ordinal)]; }
    }

    public string NameOf(string code) { lock (_sync) return _names.TryGetValue(code, out var name) ? name : code; }

    private CurrencyRate? RateOf(string code)
    {
        lock (_sync) return code == Base ? null : _rates.GetValueOrDefault(code);
    }

    private bool Known(string code) { lock (_sync) return code == Base && Base.Length > 0 || _rates.ContainsKey(code); }

    // amount in from, in to: through the base currency (from -> base -> to). Null while either currency has no rate.
    public decimal? Convert(decimal amount, string from, string to)
    {
        if (!Known(from) || !Known(to)) return null;
        decimal fromRate = RateOf(from)?.Rate ?? 1m, toRate = RateOf(to)?.Rate ?? 1m;
        if (fromRate <= 0) return null;
        return amount / fromRate * toRate;
    }

    // The date the pair's conversion is good for: the older of the two rates (the base itself has no date of its own).
    public DateOnly? DateFor(string from, string to)
    {
        DateOnly?[] dates = [RateOf(from)?.Date, RateOf(to)?.Date];
        return dates.Where(date => date is not null).Min();
    }

    public bool IsStale(string baseCode) { lock (_sync) return Base != baseCode || UpdatedAt is null || _now() - UpdatedAt >= RefreshInterval; }

    // Fetches the rates against baseCode when they are a day old or the base changed (or always, with force). True when they changed.
    public async Task<bool> RefreshAsync(string baseCode, bool force = false, CancellationToken cancellation = default)
    {
        baseCode = NormalizeCode(baseCode) ?? "EUR";
        await _gate.WaitAsync(cancellation).ConfigureAwait(false);
        try
        {
            var now = _now();
            if (!force && (!IsStale(baseCode) || _lastAttemptBase == baseCode && _lastAttempt is { } previous && now - previous < RetryInterval)) return false;
            _lastAttempt = now; _lastAttemptBase = baseCode;
            try
            {
                // A showcase fetches nothing: invented rates in the source's format stand in (Showcase).
                var rates = ParseRates(Showcase.On ? Showcase.RatesJson(DateOnly.FromDateTime(now.LocalDateTime)) : await GetAsync(RatesSource, cancellation).ConfigureAwait(false), baseCode);
                if (rates.Count == 0) throw new InvalidDataException();
                var names = NamesFor(rates.Select(rate => rate.Code).Append(baseCode));
                var updated = _now();
                Set(baseCode, rates, names, updated);
                LastError = null;
                Save(baseCode, rates, names, updated);
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidDataException || ex is TaskCanceledException && !cancellation.IsCancellationRequested)
            {
                LastError = Loc.T("无法获取汇率", "The rates could not be fetched");
                // The page says so instead of waiting on rates that are not coming.
                Changed?.Invoke();
                return false;
            }
            Changed?.Invoke();
            return true;
        }
        finally { _gate.Release(); }
    }

    private async Task<string> GetAsync(string url, CancellationToken cancellation)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.UserAgent.ParseAdd("DeckIsland/0.1.0");
        using var response = await _http.SendAsync(request, cancellation).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(cancellation).ConfigureAwait(false);
    }

    // {"date":"2026-10-16","quote":"RON","rates":{"EUR":5.3368,"100HUF":1.4695,...}}: lei per unit (per 100 for the "100" codes),
    // turned into units of each currency per one baseCode.
    internal static List<CurrencyRate> ParseRates(string json, string baseCode)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("rates", out var rates) || rates.ValueKind != JsonValueKind.Object) throw new InvalidDataException();
        if (!root.TryGetProperty("date", out var date) || !DateOnly.TryParseExact(date.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) throw new InvalidDataException();
        var lei = new Dictionary<string, decimal>(StringComparer.Ordinal) { ["RON"] = 1m };
        foreach (var item in rates.EnumerateObject())
        {
            if (item.Value.ValueKind != JsonValueKind.Number || !item.Value.TryGetDecimal(out var value) || value <= 0) continue;
            var per100 = item.Name.StartsWith("100", StringComparison.Ordinal);
            if (NormalizeCode(per100 ? item.Name[3..] : item.Name) is not { } code) continue;
            lei[code] = per100 ? value / 100m : value;
        }
        if (!lei.TryGetValue(baseCode, out var baseLei)) throw new InvalidDataException();
        return [.. lei.Where(pair => pair.Key != baseCode).Select(pair => new CurrencyRate(pair.Key, baseLei / pair.Value, day))];
    }

    // English names from the OS's culture data; a code it does not know keeps the code.
    private static Dictionary<string, string> NamesFor(IEnumerable<string> codes)
    {
        var known = CultureInfo.GetCultures(CultureTypes.SpecificCultures)
            .Select(culture => { try { return new RegionInfo(culture.Name); } catch (ArgumentException) { return null; } })
            .Where(region => region is not null).GroupBy(region => region!.ISOCurrencySymbol)
            .ToDictionary(group => group.Key, group => group.First()!.CurrencyEnglishName, StringComparer.Ordinal);
        return codes.Distinct().ToDictionary(code => code, code => known.GetValueOrDefault(code, code), StringComparer.Ordinal);
    }

    private void Set(string baseCode, IEnumerable<CurrencyRate> rates, Dictionary<string, string> names, DateTimeOffset updated)
    {
        lock (_sync)
        {
            Base = baseCode;
            _rates = rates.Where(rate => NormalizeCode(rate.Code) == rate.Code && rate.Rate > 0 && rate.Code != baseCode)
                .GroupBy(rate => rate.Code).ToDictionary(group => group.Key, group => group.Last(), StringComparer.Ordinal);
            _names = new Dictionary<string, string>(names, StringComparer.Ordinal);
            UpdatedAt = updated;
        }
    }

    private void Save(string baseCode, List<CurrencyRate> rates, Dictionary<string, string> names, DateTimeOffset updated)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_cacheFile)!);
            var temporary = _cacheFile + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(new Cache(baseCode, updated, rates, names)));
            File.Move(temporary, _cacheFile, true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private sealed record Cache(string Base, DateTimeOffset UpdatedAt, List<CurrencyRate>? Rates, Dictionary<string, string>? Names);

    public void Dispose()
    {
        // The gate is left to the collector: a refresh still under way at exit releases it after this.
        if (_ownsHttp) _http.Dispose();
    }
}
