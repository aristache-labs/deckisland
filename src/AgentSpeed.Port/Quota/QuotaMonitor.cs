// Reads the quota snapshots of this computer without any network: Codex's from its rollouts (QUOTAS 3), Claude Desktop's from its Chromium
// cache (QUOTAS 4), Claude Code's from the usage cache of ~/.claude.json (QUOTAS 5.6). It follows agent-speed's QuotaService (MIT, © 2026 zoefix)
// without its vendor readers, sign-in checks and status-line bridge.
using System.Diagnostics;
using AgentSpeed.Core.Quota.Estimate;

namespace AgentSpeed.Core.Quota;

public sealed class QuotaMonitor : IDisposable
{
    private const long TickMs = 5_000;

    private readonly QuotaEstimator? _estimator;
    private readonly ClaudeCliQuotaReader? _statusLine;
    private readonly Func<QuotaSnapshot?> _codex;
    private readonly Func<string, bool> _enabled;
    private readonly DesktopQuotaReader _desktop = new(DesktopCacheFolders);
    private readonly ClaudeCodeUsageCache _claudeCode = ClaudeCodeUsageCache.ForThisComputer();
    private readonly Dictionary<SourceKind, QuotaSnapshot> _snapshots = [];
    private readonly object _gate = new();
    private readonly Timer _timer;
    private long _runningCheckedMs;
    private bool _desktopRunning;
    private int _running;

    // codex: the collector the Codex parsers feed; enabled: whether a source id is read at all.
    public QuotaMonitor(Func<QuotaSnapshot?> codex, Func<string, bool> enabled, QuotaEstimator? estimator = null, string? statusLineQuotaFile = null)
    {
        if (statusLineQuotaFile is not null) _statusLine = new ClaudeCliQuotaReader(statusLineQuotaFile);
        _estimator = estimator;
        _codex = codex;
        _enabled = enabled;
        _timer = new Timer(_ => Tick(), null, TimeSpan.Zero, TimeSpan.FromMilliseconds(TickMs));
    }

    // Raised on the monitor's thread when a source's snapshot changed.
    public event Action<QuotaSnapshot>? Changed;

    // The organization whose usage the Claude Desktop snapshot came from (the key of its account in the estimate).
    public string? DesktopOrganization => _desktop.Organization;

    public QuotaSnapshot? Snapshot(SourceKind source) { lock (_gate) return _snapshots.GetValueOrDefault(source); }

    private void Tick()
    {
        if (Interlocked.Exchange(ref _running, 1) == 1) return;
        try
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (_enabled("codex")) Update(SourceKind.Codex, _codex());
            // Claude Code and Claude Desktop share one Anthropic plan (5h / 7d). Each keeps its own cache, so the
            // rows used to disagree when one was fresher; their windows are joined the same way as the CLI bridge
            // and ~/.claude.json (higher percent within a window, newer period otherwise).
            var wantCode = _enabled("claude-code");
            var wantDesktop = _enabled("claude-desktop");
            QuotaSnapshot? desktopSnap = null;
            if (wantDesktop || wantCode)
            {
                // Desktop's cache is only trusted while the app runs: its process is looked for once a minute.
                // Polled for Claude Code too, so a fresher Desktop value reaches the Code row.
                if (now - _runningCheckedMs > 60_000)
                {
                    _runningCheckedMs = now;
                    var running = Process.GetProcessesByName("claude").Length > 0 || Process.GetProcessesByName("Claude").Length > 0;
                    if (running && !_desktopRunning) _desktop.DesktopStarted();
                    _desktopRunning = running;
                }

                _desktop.Poll(_desktopRunning);
                desktopSnap = _desktop.Snapshot;
            }

            QuotaSnapshot? codeSnap = null;
            if (wantCode)
            {
                _claudeCode.Poll();
                _statusLine?.Poll();
                codeSnap = ClaudeCodeRoutes.Join(_statusLine?.Snapshot, _claudeCode.Snapshot);
            }

            if (codeSnap is not null && desktopSnap is not null)
            {
                var joined = ClaudeCodeRoutes.Join(codeSnap, new QuotaSnapshot(SourceKind.ClaudeCode, desktopSnap.ObservedMs, desktopSnap.Windows));
                if (wantCode) Update(SourceKind.ClaudeCode, joined);
                if (wantDesktop) Update(SourceKind.ClaudeDesktop, new QuotaSnapshot(SourceKind.ClaudeDesktop, joined!.ObservedMs, joined.Windows));
            }
            else
            {
                if (wantCode) Update(SourceKind.ClaudeCode, codeSnap);
                if (wantDesktop) Update(SourceKind.ClaudeDesktop, desktopSnap);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { }
        finally { Interlocked.Exchange(ref _running, 0); }
        Estimate();
    }

    // The estimate takes what was read, the sign-ins and the spend, and builds when it is due (QUOTAS 10).
    private void Estimate()
    {
        if (_estimator is not { } estimator) return;
        try
        {
            List<QuotaSnapshot> snapshots;
            lock (_gate) snapshots = [.. _snapshots.Values];
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            estimator.SetEnabled(snapshots.Select(s => s.Source));
            estimator.RefreshSignIns(now, snapshots.Any(s => s.Source == SourceKind.Codex), snapshots.Any(s => s.Source is SourceKind.ClaudeCode or SourceKind.ClaudeDesktop));
            foreach (var snapshot in snapshots) estimator.Snapshot(snapshot, snapshot.Source == SourceKind.ClaudeDesktop ? _desktop.Organization : null);
            estimator.BuildIfDue();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { }
    }

    // What the estimate says of a window of a source: its cap and range, the whole account's use, the confidence and the windows it rests on.
    public QuotaWindowEstimate? EstimateOf(SourceKind source, QuotaWindow window) =>
        _estimator?.Display(source, null, EstimateNames.WindowId(window), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

    private void Update(SourceKind source, QuotaSnapshot? snapshot)
    {
        lock (_gate)
        {
            if (snapshot is null) { _snapshots.Remove(source); return; }
            if (_snapshots.TryGetValue(source, out var known) && known.Equals(snapshot)) return;
            _snapshots[source] = snapshot;
        }

        Changed?.Invoke(snapshot);
    }

    // The folders Claude Desktop keeps its Chromium cache in: the classic profile, the Claude-Data profiles and the Store app's.
    private static IReadOnlyList<string> DesktopCacheFolders()
    {
        var folders = new List<string> { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Claude", "Cache", "Cache_Data") };
        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        try
        {
            var data = Path.Combine(local, "Claude-Data");
            if (Directory.Exists(data)) folders.AddRange(Directory.EnumerateDirectories(data, "claude_*").Select(p => Path.Combine(p, "Cache", "Cache_Data")));
            var packages = Path.Combine(local, "Packages");
            if (Directory.Exists(packages)) folders.AddRange(Directory.EnumerateDirectories(packages, "Claude_*").Select(p => Path.Combine(p, "LocalCache", "Roaming", "Claude", "Cache", "Cache_Data")));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return folders;
    }

    public void Dispose() => _timer.Dispose();
}
