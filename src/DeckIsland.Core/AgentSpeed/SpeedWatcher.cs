// Tails the Claude and Codex transcripts and feeds SpeedEngine. Only appended bytes are read.
// shortcut: polls (1 s for recently changed files, 10 s for discovery) instead of a FileSystemWatcher; switch to one if the poll shows up in profiling.
using System.Text;

namespace DeckIsland.Core.AgentSpeed;

public sealed class SpeedWatcher : IDisposable
{
    private static readonly TimeSpan ActiveWindow = TimeSpan.FromMinutes(30), StartBackfill = TimeSpan.FromMinutes(15);
    private readonly SpeedEngine _engine;
    private readonly Func<string, IReadOnlyList<string>> _roots;
    private readonly string[] _defaultClaude, _defaultCodex;
    private readonly Timer _timer;
    private readonly object _gate = new();
    private readonly Dictionary<string, Tail> _files = new(StringComparer.OrdinalIgnoreCase);
    private DateTime _lastScan = DateTime.MinValue;
    private int _running;
    private readonly DateTime _startTime = DateTime.Now;

    private sealed class Tail(Action<string> feed, long start)
    {
        public readonly Action<string> Feed = feed;
        public long Offset = start;
        public DateTime Modified;
        public string Partial = "";
        public string Format = "";
    }

    public const string ClaudeFormat = "claude", CodexFormat = "codex";

    // The folders a format is read from by default.
    public static IReadOnlyList<string> DefaultFolders(DataLocations locations, string format) => format == CodexFormat
        ? [Path.Combine(locations.CodexHome, "sessions")]
        : new[] { locations.ClaudeHome, locations.CodeAgentHome }.Where(p => !string.IsNullOrEmpty(p)).Select(p => Path.Combine(p, "projects")).ToArray();

    // custom: the folders chosen in settings for a format, or null for its default folders; asked again at every scan.
    public SpeedWatcher(SpeedEngine engine, DataLocations locations, Func<string, IReadOnlyList<string>?>? custom = null)
    {
        _engine = engine;
        _defaultClaude = [.. DefaultFolders(locations, ClaudeFormat)];
        _defaultCodex = [.. DefaultFolders(locations, CodexFormat)];
        _roots = format => custom?.Invoke(format) ?? (format == CodexFormat ? _defaultCodex : _defaultClaude);
        _timer = new Timer(_ => Poll(), null, TimeSpan.Zero, TimeSpan.FromSeconds(1));
    }

    public int FilesWatched { get { lock (_gate) return _files.Count; } }

    // Transcripts of one format found in its folders.
    public int Found(string format) { lock (_gate) return _files.Values.Count(t => t.Format == format); }

    private void Poll()
    {
        if (Interlocked.Exchange(ref _running, 1) == 1) return;
        try
        {
            if (DateTime.UtcNow - _lastScan > TimeSpan.FromSeconds(10)) { Discover(); _lastScan = DateTime.UtcNow; }
            List<KeyValuePair<string, Tail>> active;
            lock (_gate) active = _files.Where(p => DateTime.UtcNow - p.Value.Modified < ActiveWindow || p.Value.Modified == default).ToList();
            foreach (var (path, tail) in active) Read(path, tail);
            _engine.Prune(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), new DateTimeOffset(DateTime.Today).ToUnixTimeMilliseconds());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        finally { Interlocked.Exchange(ref _running, 0); }
    }

    // New files are read from the start when they changed since local midnight minus 15 minutes, so a restart keeps today's totals.
    private void Discover()
    {
        var since = DateTime.Today - StartBackfill;
        // Files of a folder that was removed in settings stop being read.
        lock (_gate)
            foreach (var gone in _files.Where(f => !_roots(f.Value.Format).Any(r => f.Key.StartsWith(r, StringComparison.OrdinalIgnoreCase))).Select(f => f.Key).ToList()) _files.Remove(gone);
        foreach (var root in _roots(ClaudeFormat)) Scan(root, "*.jsonl", since, path => new ClaudeSpeedFile(_engine, path, path.Contains(Path.DirectorySeparatorChar + "subagents" + Path.DirectorySeparatorChar)).Feed, ClaudeFormat);
        foreach (var root in _roots(CodexFormat)) Scan(root, "*.jsonl", since, path => new CodexSpeedFile(_engine, path).Feed, CodexFormat);
    }

    private void Scan(string root, string pattern, DateTime since, Func<string, Action<string>> make, string format)
    {
        if (!Directory.Exists(root)) return;
        try
        {
            foreach (var path in Directory.EnumerateFiles(root, pattern, SearchOption.AllDirectories))
            {
                lock (_gate) if (_files.ContainsKey(path)) continue;
                var modified = File.GetLastWriteTime(path);
                // An old file is read to its end without feeding, so only changes after startup count.
                lock (_gate) _files[path] = new Tail(modified >= since ? make(path) : _ => { }, modified >= since ? 0 : new FileInfo(path).Length) { Modified = modified.ToUniversalTime(), Format = format };
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static void Read(string path, Tail tail)
    {
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) return;
            if (info.Length < tail.Offset) tail.Offset = 0;
            tail.Modified = info.LastWriteTimeUtc;
            if (info.Length == tail.Offset) return;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            stream.Seek(tail.Offset, SeekOrigin.Begin);
            var buffer = new byte[(int)Math.Min(info.Length - tail.Offset, 8 << 20)];
            var read = stream.Read(buffer, 0, buffer.Length);
            var text = tail.Partial + Encoding.UTF8.GetString(buffer, 0, read);
            var end = text.LastIndexOf('\n');
            // Offset counts bytes; a partial last line is held back until its newline arrives.
            var complete = end < 0 ? "" : text[..end];
            tail.Partial = end < 0 ? text : text[(end + 1)..];
            tail.Offset += read;
            foreach (var line in complete.Split('\n', StringSplitOptions.RemoveEmptyEntries)) tail.Feed(line);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    public void Dispose() => _timer.Dispose();
}
