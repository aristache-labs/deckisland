using System.IO;
using AgentSpeed.Core;
using AgentSpeed.Core.Monitoring;
using DeckIsland.Core;
using DeckIsland.Core.AgentSpeed;

namespace DeckIsland;

// Agent Speed: one engine fed by the transcript watcher, started the first time a speed orb is built.
public partial class App
{
    private SpeedEngine? _speed;
    private SpeedFeed? _speedWatcher;

    internal SpeedEngine Speed => _speed ??= new SpeedEngine(SpeedPrice) { Enabled = id => !Settings.SpeedDisabled.Contains(id) };
    private global::AgentSpeed.Core.Quota.QuotaMonitor? _speedQuota;

    // The quota windows of a source as agent-speed reads them from this computer's files (QUOTAS 3-5); null when it has none.
    internal global::AgentSpeed.Core.Quota.QuotaSnapshot? SpeedQuotaOf(string sourceId) =>
        SpeedKind(sourceId) is { } kind ? _speedQuota?.Snapshot(kind) : null;

    // What the estimate says of one window of a source (QUOTAS 10.6); null until it has something to say.
    internal global::AgentSpeed.Core.Quota.Estimate.QuotaWindowEstimate? SpeedEstimateOf(string sourceId, global::AgentSpeed.Core.Quota.QuotaWindow window) =>
        SpeedKind(sourceId) is { } kind ? _speedQuota?.EstimateOf(kind, window) : null;

    // The status line bridge of Claude Code (QUOTAS 5.2): its settings edit, backup and restore.
    private AgentSpeed.Core.Quota.ClaudeCliBridge? _speedBridge;
    internal AgentSpeed.Core.Quota.ClaudeCliBridge SpeedBridge => _speedBridge ??= Native.StatuslineHelperSetup.Create(
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeckIsland"));

    internal int SpeedFound(string sourceId) => _speedWatcher?.FoundSource(sourceId, sourceId switch
    {
        SpeedSources.Codex => PortFamily.Codex,
        SpeedSources.ClaudeCode or SpeedSources.ClaudeDesktop => PortFamily.Claude,
        SpeedSources.OpenCode => PortFamily.OpenCode,
        SpeedSources.Gemini => PortFamily.Gemini,
        SpeedSources.Antigravity => PortFamily.Antigravity,
        SpeedSources.Kimi => PortFamily.Kimi,
        SpeedSources.GrokBuild => PortFamily.GrokBuild,
        _ => throw new ArgumentOutOfRangeException(nameof(sourceId))
    }) ?? 0;

    internal HashSet<string> AvailableSpeedSources() => SpeedSources.Catalog.Select(source => source.Id)
        .Where(id => !Settings.SpeedDisabled.Contains(id) && SpeedFound(id) > 0).ToHashSet();

    internal int SpeedFilesWatched => _speedWatcher?.FilesWatched ?? 0;

    internal bool WantsSpeed => ShownSettings.Any(settings => settings.ShowsAgentSpeed(CompactStyle.Notch) || settings.ShowsAgentSpeed(CompactStyle.Capsule));

    internal void EnsureSpeedWatcher() { EnsureSpeedHistory(); _speedWatcher ??= new SpeedFeed(Speed, family => Settings.SpeedFolders.TryGetValue(family, out var folders) ? folders : null, _speedPrices, _speedEstimator);
        _speedQuota ??= new global::AgentSpeed.Core.Quota.QuotaMonitor(() => _speedWatcher!.CodexQuota.Snapshot, id => !Settings.SpeedDisabled.Contains(id), _speedEstimator, SpeedBridge.Paths.QuotaFile);
    }

    // ---- the daily history (agent-speed's history store, METRICS 8) ----

    private HistoryService? _speedHistory;
    private System.Windows.Threading.DispatcherTimer? _peakTimer;

    // What the history analysis publishes: the days of the sources DeckIsland reads, with the speed, peak and cost of each.
    internal HistoryHub SpeedHistoryHub { get; } = new(SynchronizationContext.Current);

    internal SourceKind? SpeedKind(string id) => id switch
    {
        SpeedSources.Codex => SourceKind.Codex, SpeedSources.ClaudeCode => SourceKind.ClaudeCode, SpeedSources.ClaudeDesktop => SourceKind.ClaudeDesktop,
        SpeedSources.OpenCode => SourceKind.OpenCode, SpeedSources.Gemini => SourceKind.Gemini, SpeedSources.Antigravity => SourceKind.Antigravity,
        SpeedSources.Kimi => SourceKind.Kimi, SpeedSources.GrokBuild => SourceKind.GrokBuild, _ => null
    };

    // The sources not turned off in settings and the folders they are read from.
    private MonitorConfiguration SpeedHistoryConfiguration() => new(
        SpeedSources.Catalog.Where(c => !Settings.SpeedDisabled.Contains(c.Id)).Select(c => SpeedKind(c.Id)).OfType<SourceKind>().ToHashSet(),
        family => Settings.SpeedFolders.TryGetValue(SpeedFeed.Key(family), out var folders) ? folders : PortMonitor.DefaultRoots(family));

    // The price table the history, the live spend of the quota estimate and the day bindings share (METRICS 9.7), and the estimate (QUOTAS 10).
    private global::AgentSpeed.Core.Network.PriceCatalogSync? _speedPriceSync;
    internal global::AgentSpeed.Core.Pricing.PriceTable SpeedPriceTable => _speedPrices?.Current ?? global::AgentSpeed.Core.Pricing.PriceBook.Bundled;
    internal global::AgentSpeed.Core.Network.PriceCatalogSync? SpeedPriceSync => _speedPriceSync;

    internal async Task CheckSpeedPricesAsync(bool force)
    {
        if (_speedPriceSync is { } sync && await sync.CheckAsync(force, Lifetime.Token))
            _speedHistory?.Refresh();
    }

    private global::AgentSpeed.Core.Pricing.PriceBook? _speedPrices;
    private global::AgentSpeed.Core.Quota.Estimate.QuotaEstimator? _speedEstimator;

    internal void EnsureSpeedHistory()
    {
        if (_speedHistory is not null) return;
        EnsureSpeedTraffic();
        // The helper copy stays current while the status line quota is on (the app may have been updated since).
        if (Settings.SpeedClaudeStatusLine) SpeedBridge.EnsureHelper();
        var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeckIsland");
        _speedPrices ??= new global::AgentSpeed.Core.Pricing.PriceBook();
        _speedPriceSync ??= new global::AgentSpeed.Core.Network.PriceCatalogSync(Path.Combine(folder, "agent-speed-prices.json"), _speedPrices);
        _speedPriceSync.Load();
        try { _speedEstimator ??= new global::AgentSpeed.Core.Quota.Estimate.QuotaEstimator(folder, _speedPrices, global::AgentSpeed.Core.Quota.QuotaSignIn.Files()); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _speedEstimator = null; }
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeckIsland", "agent-speed-history.sqlite");
        _speedHistory = new HistoryService(SpeedHistoryHub, SpeedHistoryConfiguration(), path, _speedPrices);
        if (_speedEstimator is { } estimator) _speedHistory.EstimateUpdated = estimator.HistoryUpdated;
        SpeedHistoryHub.RefreshHandler = () => _speedHistory?.Refresh();
        _speedHistory.Start();
        // Today's peak is kept with the day: only a day watched live has one.
        _peakTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        _peakTimer.Tick += (_, _) =>
        {
            var snapshot = Speed.Snapshot(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), new DateTimeOffset(DateTime.Today).ToUnixTimeMilliseconds(), null, "history");
            _speedHistory?.ObservePeak(snapshot.TodayPeak);
            UpdateTrafficAgents(snapshot);
            if (Settings.SpeedSyncPrices) _ = CheckSpeedPricesAsync(force: false);
        };
        _peakTimer.Start();
    }

    // Sources or folders changed in settings: the history is analysed again.
    // Clear History: the store is forgotten and computed again from the logs that still exist.
    internal void ClearSpeedHistory() { EnsureSpeedHistory(); _speedHistory?.Clear(); }

    internal void SpeedHistorySettingsChanged() { _speedHistory?.Update(SpeedHistoryConfiguration()); EnsureSpeedTraffic(); }

    private long _speedPreviewUntil;
    internal long SpeedPreviewRemainingMs => Math.Max(0, _speedPreviewUntil - Environment.TickCount64);

    internal void PreviewSpeed()
    {
        if (SpeedPreviewRemainingMs > 0) return;
        var decks = Decks.ToArray();
        if (decks.Length == 0) return;
        _speedPreviewUntil = Environment.TickCount64 + (long)(SpeedDemo.Seconds * 1000);
        foreach (var deck in decks) deck.StartSpeedDemo();
    }

    private void StopSpeed() { _speedWatcher?.Dispose(); _speedWatcher = null; _peakTimer?.Stop(); StopSpeedTraffic(); _speedQuota?.Dispose(); _speedQuota = null; _speedEstimator?.Flush(); _speedEstimator = null; _speedHistory?.Dispose(); _speedHistory = null; }

    // The record's cost in USD, or null for a model without a price. A SpeedResponse counts every input token together; the
    // price table wants the categories apart.
    private decimal? SpeedPrice(SpeedResponse r)
    {
        var uncached = Math.Max(0, r.Input - r.CacheRead - r.CacheWrite);
        var entry = new TokenEntry(r.Key, DateTimeOffset.FromUnixTimeMilliseconds(r.EndMs), r.Model, uncached, r.CacheRead, r.CacheWrite - r.CacheWrite1h, r.CacheWrite1h, r.Output);
        return Prices?.Estimate(entry);
    }

    // Money per second in the Converter's base currency; USD with a "$" when no rate is known.
    internal (decimal Amount, string Symbol) SpeedMoney(double usd, string baseCode)
    {
        if (baseCode != "USD" && Rates?.Convert((decimal)usd, "USD", baseCode) is { } converted) return (converted, SpeedSymbol(baseCode));
        return ((decimal)usd, "$");
    }

    internal static string SpeedAmount(string amount, string symbol) => symbol == "lei" ? amount + " lei" : symbol + amount;

    internal static string SpeedSymbol(string code) => code switch { "EUR" => "€", "USD" => "$", "GBP" => "£", "JPY" or "CNY" => "¥", "RON" => "lei", _ => code };
}
