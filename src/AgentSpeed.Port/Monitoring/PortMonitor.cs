// A lean live monitor over the ported parsers: it finds the transcript files of the families below, tails them and reports each
// response and each agent's state. It follows agent-speed's MonitorCore and TrackedFile (MIT, © 2026 zoefix) but polls instead of
// watching, and leaves out the sources, history, remote hosts and quotas the host app does not use.
// shortcut: polls (1 s for changed files, 10 s for discovery) instead of a FileSystemWatcher; switch to one if the poll shows up in profiling.
using AgentSpeed.Core.Antigravity;
using AgentSpeed.Core.IO;
using AgentSpeed.Core.OpenCode;
using AgentSpeed.Core.Parsing;
using AgentSpeed.Core.Pricing;
using AgentSpeed.Core.Quota.Estimate;
using AgentSpeed.Core.Work;

namespace AgentSpeed.Core.Monitoring;

public enum PortFamily { Codex, Claude, Gemini, Antigravity, Kimi, GrokBuild, OpenCode }

// What the monitor reports, in plain types: the parsers' own are internal.
public sealed record PortResponse(string Key, string Source, string AgentId, string? Model, long? StartMs, long EndMs, long Input, long CacheRead,
    long CacheWrite, long CacheWrite1h, long Output, long Reasoning, bool Final, long? FirstMs, long? CostMicroUsd, long Requests)
{
    // The provider the agent says it used and whether it ran in fast mode: what the price was chosen from (METRICS 3.2).
    public string? Provider { get; init; }
    public bool Fast { get; init; }
}

public sealed record PortAction(long AtMs, long? ResultMs, bool? Failed)
{
    // What the work signals need: which tool, a digest of its input (never the input), and whether the action was read while seeding.
    public string Tool { get; init; } = "";
    public ulong Digest { get; init; }
    public bool Seeded { get; init; }
}

// The signals of an agent's actions at a time (METRICS 6.10): looping, repeating, novelty, failed and recovered.
public static class PortWork
{
    public static WorkSignals Signals(IEnumerable<PortAction> actions, long nowMs) =>
        WorkSignals.Of([.. actions.Select(a => new WorkAction(a.AtMs, a.Tool, a.Digest, a.Failed) { ResultMs = a.ResultMs, Seeded = a.Seeded })], nowMs);
}

public sealed record PortAgent(string Id, string Source, string? Project, string? Model, bool IsSubagent, string Phase, long? InFlightStartMs,
    long? LastLineMs, string? Effort, IReadOnlyList<PortAction> Actions)
{
    // The effort is a value only a config file holds (EXECUTION-MODES, Current values), and the speed the agent runs at ("fast", "standard"...).
    public bool EffortConfigured { get; init; }
    public string? Speed { get; init; }
}

public sealed class PortMonitor : IDisposable
{
    private const long BacklogWindowMs = 15 * 60_000, LargeFileBytes = 256L * 1024 * 1024, LargeFileTailBytes = 64L * 1024 * 1024;
    private static readonly TimeSpan ActiveWindow = TimeSpan.FromMinutes(30);

    private readonly Func<PortFamily, IReadOnlyList<string>> _roots;
    private readonly Func<string, bool> _enabled;
    private readonly Deduper _deduper = new();
    private readonly Dictionary<string, Tracked> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly AntigravityConnections _connections = new();
    private readonly Collector _collector = new();
    private readonly ConfiguredValues _configured = new();
    private readonly PriceBook? _pricing;
    private readonly QuotaEstimator? _estimator;

    // What the Codex rollouts say about the account's rate limits (QUOTAS 3); read by the quota monitor.
    public Quota.CodexQuotaCollector CodexQuota { get; } = new();
    private readonly Timer _timer;
    private readonly CancellationTokenSource _stop = new();
    private OpenCodeSourceSet? _openCode;
    private string _openCodeRoots = "";
    private bool _openCodeSeeded;
    private DateTime _lastScan = DateTime.MinValue;
    private int _running;

    // Raised on the monitor's thread. The bool of a response is true while the files read at startup are replayed.
    public event Action<PortResponse, bool, bool>? Response;
    public event Action<PortAgent>? Agent;
    public event Action<string>? AgentRemoved;

    private sealed class Tracked(PortFamily family, TranscriptTailer tailer, TranscriptParser parser, string root)
    {
        public string Root { get; } = root;
        public PortFamily Family { get; } = family;
        public TranscriptTailer Tailer { get; } = tailer;
        public TranscriptParser Parser { get; } = parser;
        public DateTime Modified { get; set; }
        // A session found: its file was read (it changed since the start, or when it was found), not one skipped as old.
        public bool Counted { get; set; }
        public int PushedVersion { get; set; } = -1;
    }

    // roots: the folders to read for a family; enabled: whether a source id (see SourceId) is read at all.
    // pricing and estimator: the price table the spend of the quota estimate is priced from (METRICS 9.7) and the estimate itself (QUOTAS 10).
    public PortMonitor(Func<PortFamily, IReadOnlyList<string>> roots, Func<string, bool> enabled, PriceBook? pricing = null, QuotaEstimator? estimator = null)
    {
        _pricing = pricing;
        _estimator = estimator;
        if (estimator is not null) CodexQuota.LineRead = estimator.CodexLine;
        _roots = roots;
        _enabled = enabled;
        _timer = new Timer(_ => Poll(), null, TimeSpan.Zero, TimeSpan.FromSeconds(1));
    }

    // Sessions of one source: Claude Code and Claude Desktop share a folder and are told apart by what their files say, so a file counts
    // for one of them once its first lines were read; every other source has a folder of its own.
    public int FoundSource(string sourceId, PortFamily family)
    {
        if (family != PortFamily.Claude) return Found(family);
        lock (_files) return _files.Values.Count(t => t.Family == family && t.Counted && t.Parser.SourceDecided && SourceId(t.Parser.Source) == sourceId);
    }

    public int Found(PortFamily family)
    {
        if (family == PortFamily.OpenCode) return _openCode?.Agents.Count() ?? 0;
        lock (_files) return _files.Values.Count(t => t.Family == family && t.Counted);
    }

    // The folders each family is read from when settings name none (METRICS 2, 2.1).
    public static IReadOnlyList<string> DefaultRoots(PortFamily family)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        static string? Env(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : null;
        var gemini = Path.Combine(Env("GEMINI_CLI_HOME") ?? home, ".gemini");
        return family switch
        {
            PortFamily.Codex => [Path.Combine(Env("CODEX_HOME") ?? Path.Combine(home, ".codex"), "sessions")],
            PortFamily.Claude => [Path.Combine(Env("CLAUDE_CONFIG_DIR") ?? Path.Combine(home, ".claude"), "projects")],
            PortFamily.Gemini => [Path.Combine(gemini, "tmp")],
            PortFamily.Antigravity => [.. AntigravityPaths.DefaultStores(gemini)],
            // The folder of opencode.db: $XDG_DATA_HOME/opencode, else ~/.local/share/opencode.
            PortFamily.OpenCode => [Path.Combine(Env("XDG_DATA_HOME") ?? Path.Combine(home, ".local", "share"), "opencode")],
            PortFamily.Kimi => [Path.Combine(Env("KIMI_CODE_HOME") ?? Path.Combine(home, ".kimi-code"), "sessions")],
            _ => [Path.Combine(Env("GROK_HOME") ?? Path.Combine(home, ".grok"), "sessions")],
        };
    }

    public static string SourceId(SourceKind source) => source switch
    {
        SourceKind.Codex => "codex", SourceKind.ClaudeCode => "claude-code", SourceKind.ClaudeDesktop => "claude-desktop", SourceKind.OpenCode => "opencode",
        SourceKind.Gemini => "gemini", SourceKind.Antigravity => "antigravity", SourceKind.Kimi => "kimi", SourceKind.GrokBuild => "grok-build",
        _ => source.ToString().ToLowerInvariant(),
    };

    private static TranscriptNaming Naming(PortFamily family) => family switch
    {
        PortFamily.Codex => TranscriptNaming.CodexRollout,
        PortFamily.Gemini => TranscriptNaming.GeminiSession,
        PortFamily.Antigravity => TranscriptNaming.AntigravityDatabase,
        PortFamily.Kimi => TranscriptNaming.KimiSession,
        PortFamily.GrokBuild => TranscriptNaming.GrokBuildSession,
        _ => TranscriptNaming.Jsonl,
    };

    private TranscriptParser Parser(PortFamily family, string path) => family switch
    {
        PortFamily.Codex => new CodexParser(path, _deduper) { Quota = CodexQuota },
        PortFamily.Gemini => new Gemini.GeminiParser(path, _deduper),
        PortFamily.Antigravity => new AntigravityParser(path, _deduper),
        PortFamily.Kimi => new Kimi.KimiParser(path, _deduper),
        PortFamily.GrokBuild => new GrokBuild.GrokParser(path, _deduper),
        _ => new ClaudeParser(path, _deduper),
    };

    private static TranscriptTailer Tailer(PortFamily family, string path) => family switch
    {
        PortFamily.Antigravity => new AntigravityTailer(path),
        PortFamily.GrokBuild => new GrokBuild.GrokTailer(path),
        _ => TranscriptTailer.For(path),
    };

    private static bool Wants(PortFamily family, Func<string, bool> enabled) => family switch
    {
        PortFamily.Claude => enabled("claude-code") || enabled("claude-desktop"),
        PortFamily.GrokBuild => enabled("grok-build"),
        PortFamily.OpenCode => enabled("opencode"),
        _ => enabled(family.ToString().ToLowerInvariant()),
    };

    private void Poll()
    {
        if (Interlocked.Exchange(ref _running, 1) == 1) return;
        try
        {
            if (DateTime.UtcNow - _lastScan > TimeSpan.FromSeconds(10)) { Discover(); _lastScan = DateTime.UtcNow; }
            List<Tracked> active;
            lock (_files) active = _files.Values.Where(t => DateTime.UtcNow - t.Modified < ActiveWindow).ToList();
            foreach (var tracked in active)
            {
                if (_stop.IsCancellationRequested) return;
                Read(tracked, seeded: false);
            }
            _connections.CloseIdle();
            RefreshOpenCode();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        finally { Interlocked.Exchange(ref _running, 0); }
    }

    // New files are read from the start when they changed since local midnight minus 15 minutes, so a restart keeps today's totals.
    private void Discover()
    {
        var todayStartMs = new DateTimeOffset(DateTime.Today).ToUnixTimeMilliseconds();
        var gone = new List<string>();
        lock (_files)
            foreach (var (path, tracked) in _files)
                if (!Wants(tracked.Family, _enabled) || !_roots(tracked.Family).Any(r => path.StartsWith(r, StringComparison.OrdinalIgnoreCase))) gone.Add(path);
        foreach (var path in gone) Forget(path);

        if (_configured.Refresh()) foreach (var tracked in _files.Values.ToList()) PushAgent(tracked);
        DiscoverOpenCode(todayStartMs);
        foreach (var family in Enum.GetValues<PortFamily>())
        {
            if (family == PortFamily.OpenCode || !Wants(family, _enabled)) continue;
            foreach (var root in _roots(family))
            {
                var scan = family == PortFamily.Antigravity ? AntigravityPaths.ConversationsOf(root) : root;
                if (!Directory.Exists(scan)) continue;
                foreach (var file in TranscriptDiscovery.Enumerate(scan, Naming(family), _stop.Token))
                {
                    lock (_files) if (_files.ContainsKey(file.Path)) continue;
                    var tracked = new Tracked(family, Tailer(family, file.Path), Parser(family, file.Path), root) { Modified = file.LastWriteUtc };
                    lock (_files) _files[file.Path] = tracked;
                    var modifiedMs = new DateTimeOffset(DateTime.SpecifyKind(file.LastWriteUtc, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
                    if (modifiedMs < todayStartMs - BacklogWindowMs) StartAtEnd(tracked, file);
                    else
                    {
                        tracked.Counted = true;
                        // A big file is entered 64 MiB before its end, at a line start.
                        if (file.Length > LargeFileBytes && tracked.Tailer is FileTailer) tracked.Tailer.StartAt(file.Length - LargeFileTailBytes, StartAlignment.SkipToNextLine);
                        else tracked.Tailer.StartAt(0);
                        Read(tracked, seeded: true);
                    }
                }
            }
        }
    }

    // OpenCode keeps one SQLite database: it is seeded once from today's sessions, rediscovered every 10 s and re-read when it changes.
    private void DiscoverOpenCode(long todayStartMs)
    {
        var roots = Wants(PortFamily.OpenCode, _enabled) ? _roots(PortFamily.OpenCode) : [];
        var key = string.Join('|', roots);
        if (key != _openCodeRoots)
        {
            if (_openCode is not null) foreach (var agent in _openCode.Agents.ToList()) AgentRemoved?.Invoke(agent.Id);
            _openCode?.Dispose();
            _openCode = roots.Count > 0 ? new OpenCodeSourceSet(roots, _deduper) : null;
            _openCodeRoots = key; _openCodeSeeded = false;
        }
        if (_openCode is null) return;
        _openCode.CheckExists();
        if (!_openCodeSeeded)
        {
            foreach (var update in _openCode.Seed(todayStartMs).Updates) ApplyOpenCode(update, seeded: true);
            _openCodeSeeded = true;
        }
        else
            foreach (var update in _openCode.Rediscover(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), todayStartMs)) ApplyOpenCode(update, seeded: update.Reset);
    }

    private void RefreshOpenCode()
    {
        if (_openCode is null || !_openCodeSeeded) return;
        foreach (var update in _openCode.RefreshIfChanged()) ApplyOpenCode(update, seeded: false);
    }

    private void ApplyOpenCode(OpenCodeUpdate update, bool seeded)
    {
        foreach (var id in update.Removed) AgentRemoved?.Invoke(id);
        foreach (var state in update.Agents.Values)
        {
            if (state.LastLineMs is null) continue;
            var effort = ExecutionModes.Current(ExecutionModeKind.Effort, state.Modes, ExecutionModes.Empty, ExecutionModes.Empty);
            Agent?.Invoke(new PortAgent(state.Id, SourceId(SourceKind.OpenCode), state.Project, state.Model, state.IsSubagent, state.Phase.ToString(),
                state.InFlightStartMs, state.LastLineMs, effort.IsKnown ? effort.Mode : null, []));
        }
        foreach (var (response, isCompletion) in update.Responses) { Response?.Invoke(ToPort(response), isCompletion, seeded); SpentOf(response); }
    }

    private static void StartAtEnd(Tracked tracked, DiscoveredFile file)
    {
        if (tracked.Tailer is WholeFileTailer whole) whole.StartAtEnd(file.Length, file.LastWriteUtc);
        else if (tracked.Tailer is AntigravityTailer database) database.StartAtEnd(file.Length, file.LastWriteUtc);
        else tracked.Tailer.StartAt(file.Length, StartAlignment.SkipPartialLine);
    }

    private void Forget(string path)
    {
        Tracked? tracked;
        lock (_files) { if (!_files.Remove(path, out tracked)) return; }
        AgentRemoved?.Invoke(tracked.Parser.AgentId);
    }

    private void Read(Tracked tracked, bool seeded)
    {
        try
        {
            var batch = tracked.Parser.NewBatch();
            tracked.Parser.PrepareBatch(batch, tracked.Tailer.Offset);
            var result = tracked.Tailer.ReadAppended(batch, _stop.Token);
            if (result.WasReset) tracked.Parser.Reset();
            if (result.BytesRead > 0) tracked.Counted = true;
            tracked.Modified = result.LastWriteUtc;
            _collector.Items.Clear();
            tracked.Parser.Seeding = seeded;
            tracked.Parser.CallSink = _collector;
            try { batch.ApplyTo(_collector); }
            finally { tracked.Parser.Seeding = false; tracked.Parser.CallSink = null; }
            if (tracked.Tailer is AntigravityTailer database) _connections.Touch(database);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException) { return; }

        PushAgent(tracked);
        foreach (var response in _collector.Items)
        {
            if (!_enabled(PortMonitor.SourceId(response.Item1.Source))) continue;
            Response?.Invoke(ToPort(response.Item1), response.Item2, seeded);
            SpentOf(response.Item1);
        }
    }

    private void PushAgent(Tracked tracked)
    {
        var parser = tracked.Parser;
        if (parser.LastLineMs is null || !_enabled(SourceId(parser.Source))) return;
        // What a config file sets (Codex's config.toml, Gemini's settings, Antigravity's config) is the effort of last resort.
        var configured = _configured.Of(parser.Source, tracked.Root, parser.AgentId, parser.Model);
        var effort = ExecutionModes.Current(ExecutionModeKind.Effort, parser.Modes, parser.SessionModes, configured);
        var speed = ExecutionModes.Current(ExecutionModeKind.Speed, parser.Modes, parser.SessionModes, configured);
        Agent?.Invoke(new PortAgent(parser.AgentId, SourceId(parser.Source), parser.Project, parser.Model, parser.IsSubagent, parser.Phase.ToString(),
            parser.InFlightStartMs, parser.LastLineMs, effort.IsKnown ? effort.Mode : null,
            [.. parser.WorkActions.Select(a => new PortAction(a.AtMs, a.ResultMs, a.Failed) { Tool = a.Tool, Digest = a.Digest, Seeded = a.Seeded })])
        { EffortConfigured = effort.IsKnown && effort.IsConfigured, Speed = speed.IsKnown ? speed.Mode : null });
    }

    // A response the estimate counts as spent, priced from its day's table; the estimate itself drops what the history already holds.
    private void SpentOf(ParsedResponse response)
    {
        if (_estimator is null) return;
        _estimator.Spent(Priced(response));
    }

    // Priced from the table bound to the response's local day, as the history prices it (METRICS 9.7); the current table stands in
    // for a day not yet bound. Without a price book the parser's own cost is kept.
    private ParsedResponse Priced(ParsedResponse response)
    {
        if (_pricing is null) return response;
        var day = DateTimeOffset.FromUnixTimeMilliseconds(response.EndMs).ToLocalTime().ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        return response with { CostMicroUsd = _pricing.Cost(response, day) };
    }

    private PortResponse ToPort(ParsedResponse response)
    {
        var r = Priced(response);
        return new(r.Key, SourceId(r.Source), r.AgentId, r.Model, r.StartMs, r.EndMs, r.Tokens.Input, r.Tokens.CachedInput,
            r.Tokens.CacheWriteInput, r.Tokens.CacheWrite1hInput, r.Tokens.Output, r.Tokens.Reasoning, r.Final, r.FirstMs, r.CostMicroUsd, r.Requests)
        { Provider = r.Provider, Fast = r.Fast };
    }

    public void Dispose() { _stop.Cancel(); _timer.Dispose(); _connections.CloseAll(); _openCode?.Dispose(); }

    private sealed class Collector : IResponseSink, ICallSink
    {
        public List<(ParsedResponse, bool)> Items { get; } = [];
        public void OnResponse(ParsedResponse response, bool isCompletion) => Items.Add((response, isCompletion));
        public void OnCallResult(string agentId, SourceKind source, WorkAction action) { }
    }
}
