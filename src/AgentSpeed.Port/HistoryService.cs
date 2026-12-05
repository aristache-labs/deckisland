// Runs the daily-history analysis on a background thread and publishes it to a HistoryHub. It follows agent-speed's HistoryService
// (MIT, © 2026 zoefix) without its remote hosts: a run at start, then every 10 minutes, at local midnight and on request.
using System.Diagnostics;
using AgentSpeed.Core.History;
using AgentSpeed.Core.IO.Sqlite;
using AgentSpeed.Core.Monitoring;
using AgentSpeed.Core.Pricing;

namespace AgentSpeed.Core;

public sealed class HistoryService : IDisposable
{
    private static readonly TimeSpan RunInterval = TimeSpan.FromMinutes(10), RetryDelay = TimeSpan.FromMinutes(1);

    private readonly HistoryHub _hub;
    private readonly string _storePath;
    private readonly object _gate = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly Dictionary<string, HistoryStore.DayPeak> _livePeaks = new(StringComparer.Ordinal);
    private readonly CancellationTokenSource _stop = new();
    private MonitorConfiguration _configuration;
    private Thread? _thread;
    private bool _disposed;
    private bool _clearRequested;

    /// <param name="storePath">The SQLite file of the history; created on first use.</param>
    /// <param name="pricing">Shared with whatever prices live responses (METRICS 9.7); null uses the bundled table.</param>
    public HistoryService(HistoryHub hub, MonitorConfiguration configuration, string storePath, PriceBook? pricing = null)
    {
        _hub = hub;
        _configuration = configuration;
        _storePath = Path.GetFullPath(storePath);
        Pricing = pricing ?? new PriceBook();
    }

    public PriceBook Pricing { get; }

    // The quota estimate's share of the history after each complete run (QUOTAS 10.3), on the history thread.
    public Action<AgentSpeed.Core.Quota.Estimate.EstimateHistory>? EstimateUpdated { get; set; }

    public void Start()
    {
        lock (_gate)
        {
            if (_disposed || _thread is not null) return;
            _thread = new Thread(Run) { Name = "History", IsBackground = true, Priority = ThreadPriority.BelowNormal };
            _thread.Start();
        }
    }

    // The sources or folders changed: analyse again right away.
    public void Update(MonitorConfiguration configuration)
    {
        lock (_gate) _configuration = configuration;
        _wake.Set();
    }

    public void Refresh() => _wake.Set();

    // Forgets the whole store and analyses the logs that still exist again (days whose logs were deleted are gone).
    public void Clear()
    {
        lock (_gate) _clearRequested = true;
        _wake.Set();
    }

    // Today's peak speed as the live monitor saw it; it is stored with the next run (METRICS 8: peak only for days seen live).
    // atMs is when it was set (Unix ms); its local day is the day the peak belongs to, so a burst seen before the page opened keeps its day.
    public void ObservePeak(double tokensPerSecond, long? atMs = null)
    {
        if (!double.IsFinite(tokensPerSecond) || tokensPerSecond <= 0) return;
        var when = atMs is { } ms and > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime : DateTime.Now;
        var day = when.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        lock (_livePeaks)
            if (tokensPerSecond > _livePeaks.GetValueOrDefault(day).Value) _livePeaks[day] = new HistoryStore.DayPeak(tokensPerSecond, atMs is > 0 ? atMs : null);
    }

    private Dictionary<string, HistoryStore.DayPeak> LivePeaks() { lock (_livePeaks) return new(_livePeaks, StringComparer.Ordinal); }

    private void Run()
    {
        HistoryStore? store = null;
        HistoryAnalyzer? analyzer = null;
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var delay = RunInterval;
                bool clear;
                lock (_gate) { clear = _clearRequested; _clearRequested = false; }
                try
                {
                    if (clear)
                    {
                        store?.Dispose(); store = null; analyzer = null;
                        Pricing.ClearBindings();
                        lock (HistoryStore.FileGate) HistoryStore.Delete(_storePath);
                        lock (_livePeaks) _livePeaks.Clear();
                        _hub.Publish(HistoryState.NotLoaded, []);
                    }

                    if (analyzer is null)
                    {
                        store = HistoryStore.Open(_storePath);
                        analyzer = new HistoryAnalyzer(store, new HistoryOptions(), Pricing);
                    }

                    Analyze(analyzer);
                }
                catch (OperationCanceledException) when (_stop.IsCancellationRequested) { break; }
                catch (Exception e)
                {
                    // Never let the background thread take the app down; report and retry later.
                    store?.Dispose(); store = null; analyzer = null;
                    _hub.Publish(HistoryState.Failed(e.GetType().Name + ": " + e.Message));
                    delay = RetryDelay;
                }

                var untilMidnight = DateTime.Today.AddDays(1).AddSeconds(5) - DateTime.Now;
                WaitHandle.WaitAny([_wake, _stop.Token.WaitHandle], untilMidnight < delay ? untilMidnight : delay);
            }
        }
        finally
        {
            try { analyzer?.RecordPeaks(LivePeaks()); } catch (SqliteException) { }
            store?.Dispose();
        }
    }

    private void Analyze(HistoryAnalyzer analyzer)
    {
        MonitorConfiguration configuration;
        lock (_gate) configuration = _configuration;
        var enabled = configuration.EnabledSources;
        var zone = TimeZoneInfo.Local;
        _hub.Publish(HistoryState.Analyzing(0, 0, 0), analyzer.Days(enabled, LivePeaks()), analyzer.PerfRecords().Where(r => enabled.Contains(r.Source)).ToList());
        var lastPublish = Stopwatch.GetTimestamp();
        var report = analyzer.Run(SourceLocations.Resolve(configuration), enabled, zone, _stop.Token, progress =>
        {
            // The window is usable while the analysis runs: days appear as they come in.
            if (Stopwatch.GetElapsedTime(lastPublish) < TimeSpan.FromMilliseconds(700)) return;
            lastPublish = Stopwatch.GetTimestamp();
            _hub.Publish(HistoryState.Analyzing(progress.Fraction, progress.FilesDone, progress.FilesTotal), analyzer.Days(enabled, LivePeaks()));
        });
        if (report.Cancelled) return;
        analyzer.RecordPeaks(LivePeaks());
        if (analyzer.EstimateHistory is { } share) EstimateUpdated?.Invoke(share);
        _hub.Publish(HistoryState.Ready(DateTimeOffset.Now), analyzer.Days(enabled, LivePeaks()), analyzer.PerfRecords().Where(r => enabled.Contains(r.Source)).ToList());
    }

    public void Dispose()
    {
        lock (_gate) { if (_disposed) return; _disposed = true; }
        _stop.Cancel();
        _wake.Set();
        _thread?.Join(TimeSpan.FromSeconds(5));
    }
}
