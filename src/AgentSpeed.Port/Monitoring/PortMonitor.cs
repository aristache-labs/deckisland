// A lean live monitor over the ported parsers: it finds the transcript files of the families below, tails them and reports each
// response and each agent's state. It follows agent-speed's MonitorCore and TrackedFile (MIT, © 2026 zoefix) but polls instead of
// watching, and leaves out the sources, history, remote hosts and quotas the host app does not use.
// shortcut: polls (1 s for changed files, 10 s for discovery) instead of a FileSystemWatcher; switch to one if the poll shows up in profiling.
using AgentSpeed.Core.Antigravity;
using AgentSpeed.Core.IO;
using AgentSpeed.Core.Parsing;
using AgentSpeed.Core.Work;

namespace AgentSpeed.Core.Monitoring;

public enum PortFamily { Codex, Claude, Gemini, Antigravity, Kimi, GrokBuild }

// What the monitor reports, in plain types: the parsers' own are internal.
public sealed record PortResponse(string Key, string Source, string AgentId, string? Model, long? StartMs, long EndMs, long Input, long CacheRead,
    long CacheWrite, long CacheWrite1h, long Output, long Reasoning, bool Final, long? FirstMs, long? CostMicroUsd, long Requests);

public sealed record PortAction(long AtMs, long? ResultMs, bool? Failed);

public sealed record PortAgent(string Id, string Source, string? Project, string? Model, bool IsSubagent, string Phase, long? InFlightStartMs,
    long? LastLineMs, string? Effort, IReadOnlyList<PortAction> Actions);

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
    private readonly Timer _timer;
    private readonly CancellationTokenSource _stop = new();
    private DateTime _lastScan = DateTime.MinValue;
    private int _running;

    // Raised on the monitor's thread. The bool of a response is true while the files read at startup are replayed.
    public event Action<PortResponse, bool, bool>? Response;
    public event Action<PortAgent>? Agent;
    public event Action<string>? AgentRemoved;

    private sealed class Tracked(PortFamily family, TranscriptTailer tailer, TranscriptParser parser)
    {
        public PortFamily Family { get; } = family;
        public TranscriptTailer Tailer { get; } = tailer;
        public TranscriptParser Parser { get; } = parser;
        public DateTime Modified { get; set; }
        public int PushedVersion { get; set; } = -1;
    }

    // roots: the folders to read for a family; enabled: whether a source id (see SourceId) is read at all.
    public PortMonitor(Func<PortFamily, IReadOnlyList<string>> roots, Func<string, bool> enabled)
    {
        _roots = roots;
        _enabled = enabled;
        _timer = new Timer(_ => Poll(), null, TimeSpan.Zero, TimeSpan.FromSeconds(1));
    }

    public int Found(PortFamily family) { lock (_files) return _files.Values.Count(t => t.Family == family); }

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
        PortFamily.Codex => new CodexParser(path, _deduper),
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

        foreach (var family in Enum.GetValues<PortFamily>())
        {
            if (!Wants(family, _enabled)) continue;
            foreach (var root in _roots(family))
            {
                if (!Directory.Exists(root)) continue;
                foreach (var file in TranscriptDiscovery.Enumerate(root, Naming(family), _stop.Token))
                {
                    lock (_files) if (_files.ContainsKey(file.Path)) continue;
                    var tracked = new Tracked(family, Tailer(family, file.Path), Parser(family, file.Path)) { Modified = file.LastWriteUtc };
                    lock (_files) _files[file.Path] = tracked;
                    var modifiedMs = new DateTimeOffset(DateTime.SpecifyKind(file.LastWriteUtc, DateTimeKind.Utc)).ToUnixTimeMilliseconds();
                    if (modifiedMs < todayStartMs - BacklogWindowMs) StartAtEnd(tracked, file);
                    else
                    {
                        // A big file is entered 64 MiB before its end, at a line start.
                        if (file.Length > LargeFileBytes && tracked.Tailer is FileTailer) tracked.Tailer.StartAt(file.Length - LargeFileTailBytes, StartAlignment.SkipToNextLine);
                        else tracked.Tailer.StartAt(0);
                        Read(tracked, seeded: true);
                    }
                }
            }
        }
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
            if (_enabled(PortMonitor.SourceId(response.Item1.Source))) Response?.Invoke(ToPort(response.Item1), response.Item2, seeded);
    }

    private void PushAgent(Tracked tracked)
    {
        var parser = tracked.Parser;
        if (parser.LastLineMs is null || !_enabled(SourceId(parser.Source))) return;
        var effort = ExecutionModes.Current(ExecutionModeKind.Effort, parser.Modes, parser.SessionModes, ExecutionModes.Empty);
        Agent?.Invoke(new PortAgent(parser.AgentId, SourceId(parser.Source), parser.Project, parser.Model, parser.IsSubagent, parser.Phase.ToString(),
            parser.InFlightStartMs, parser.LastLineMs, effort.IsKnown ? effort.Mode : null,
            [.. parser.WorkActions.Select(a => new PortAction(a.AtMs, a.ResultMs, a.Failed))]));
    }

    private static PortResponse ToPort(ParsedResponse r) => new(r.Key, SourceId(r.Source), r.AgentId, r.Model, r.StartMs, r.EndMs, r.Tokens.Input, r.Tokens.CachedInput,
        r.Tokens.CacheWriteInput, r.Tokens.CacheWrite1hInput, r.Tokens.Output, r.Tokens.Reasoning, r.Final, r.FirstMs, r.CostMicroUsd, r.Requests);

    public void Dispose() { _stop.Cancel(); _timer.Dispose(); _connections.CloseAll(); }

    private sealed class Collector : IResponseSink, ICallSink
    {
        public List<(ParsedResponse, bool)> Items { get; } = [];
        public void OnResponse(ParsedResponse response, bool isCompletion) => Items.Add((response, isCompletion));
        public void OnCallResult(string agentId, SourceKind source, WorkAction action) { }
    }
}
