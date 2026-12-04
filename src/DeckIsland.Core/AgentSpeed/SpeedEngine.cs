// Live token-speed engine. The windowing, estimate and bucket rules follow agent-speed's METRICS spec
// (https://github.com/zoefix/agent-speed, MIT, © 2026 zoefix); see THIRD-PARTY-NOTICES.
namespace DeckIsland.Core.AgentSpeed;

public static class SpeedSources
{
    public const string ClaudeCode = "claude-code", ClaudeDesktop = "claude-desktop", Codex = "codex";
}

public enum SpeedPhase { Idle, Generating, Tools }

// One model response. Times are Unix milliseconds. StartMs is when the request was sent (null when the log does not say).
public sealed record SpeedResponse(string Key, string Source, string AgentKey, string Model, long? StartMs, long EndMs,
    long Input, long CacheRead, long CacheWrite, long CacheWrite1h, long Output, bool Final)
{
    private const long MaxIntervalMs = 15 * 60_000, MinDurationMs = 500;

    public bool HasInterval => StartMs is { } s && EndMs >= s && EndMs - s <= MaxIntervalMs;
    public long EffectiveStartMs => Math.Min(StartMs ?? EndMs, EndMs - MinDurationMs);
    public long DurationMs => EndMs - EffectiveStartMs;
    // Final with a valid interval: counts as a measured speed. Not final with a valid interval: its time is estimated.
    public bool Measured => Final && HasInterval;
    public bool Unmeasured => !Final && HasInterval;
}

public sealed record SpeedAgent(string Key, string Source, string Project, string Model, SpeedPhase Phase, long PhaseSinceMs, long? InFlightStartMs, long LastLineMs);

public sealed record SpeedBucket(double Measured, double Estimated);

public sealed record SpeedTotals(long Requests, long Input, long Output)
{
    public static readonly SpeedTotals Empty = new(0, 0, 0);
}

public sealed record SpeedSnapshot(double Live, double EstimatedShare, double CostPerSecondUsd, double CostKnownShare,
    int Generating, int InTools, double TodayPeak, IReadOnlyList<SpeedBucket> Buckets,
    SpeedTotals Today, double AverageSpeed, IReadOnlyDictionary<string, double> LiveBySource,
    IReadOnlyDictionary<string, SpeedTotals> TodayBySource, IReadOnlyList<SpeedAgent> Agents)
{
    // Today's cost of the priced responses, in USD, in all and per source; and when today's peak was set (Unix ms, 0 before any).
    public double TodayCostUsd { get; init; }
    public IReadOnlyDictionary<string, double> TodayCostBySource { get; init; } = new Dictionary<string, double>();
    public long TodayPeakAtMs { get; init; }

    // A made-up reading for Preview Effects.
    public static SpeedSnapshot Demo(double live) => new(live, 0, live * 0.00001, 1, live > 0 ? 1 : 0, 0, live, [], SpeedTotals.Empty, live,
        new Dictionary<string, double>(), new Dictionary<string, SpeedTotals>(), []);
}

public static class SpeedDemo
{
    public const double Seconds = 20;
    private static readonly (double At, double Fraction)[] Curve = [(0, 0), (3, 0.12), (6, 0.3), (9, 0.6), (12, 1.3), (15, 1.05), (18, 0.3), (20, 0)];

    // A speed sweeping every tier in 20 s: fractions of the redline, with a small wobble.
    public static double Value(double seconds, double redline)
    {
        seconds = Math.Clamp(seconds, 0, Seconds);
        for (var i = 1; i < Curve.Length; i++)
        {
            if (seconds > Curve[i].At) continue;
            var (a, b) = (Curve[i - 1], Curve[i]);
            var fraction = a.Fraction + (b.Fraction - a.Fraction) * (seconds - a.At) / (b.At - a.At);
            return Math.Max(0, fraction * redline * (1 + 0.04 * Math.Sin(seconds * 5)));
        }
        return 0;
    }
}

public sealed class SpeedEngine(Func<SpeedResponse, decimal?>? priceUsd = null)
{
    public const long WindowMs = 3000;
    public const int BucketCount = 300;
    private const long RecentAgentMs = 10 * 60_000, FallbackMs = 30 * 60_000, StaleAgentMs = 300_000;

    private readonly object _gate = new();
    private readonly Dictionary<string, SpeedResponse> _responses = [];
    private readonly Dictionary<string, SpeedAgent> _agents = [];
    private long _peakDay;
    // Today's peak per caller (each orb and the page count their own sources), and when it was set.
    private readonly Dictionary<string, (double Value, long At)> _peaks = [];

    // Insert or replace the response with this key. A key already seen under another agent is ignored: forks and resumes copy history.
    public bool Upsert(SpeedResponse response)
    {
        lock (_gate)
        {
            if (_responses.TryGetValue(response.Key, out var old) && old.AgentKey != response.AgentKey) return false;
            _responses[response.Key] = response;
            return true;
        }
    }

    public bool OwnedElsewhere(string key, string agentKey)
    {
        lock (_gate) return _responses.TryGetValue(key, out var old) && old.AgentKey != agentKey;
    }

    public void SetAgent(SpeedAgent agent) { lock (_gate) _agents[agent.Key] = agent; }

    // Drop what can no longer reach today's totals or any estimate window.
    public void Prune(long nowMs, long todayStartMs)
    {
        var floor = Math.Min(todayStartMs, nowMs - FallbackMs) - 3_600_000;
        lock (_gate)
        {
            foreach (var key in _responses.Where(p => p.Value.EndMs < floor).Select(p => p.Key).ToList()) _responses.Remove(key);
            foreach (var key in _agents.Where(p => p.Value.LastLineMs < floor).Select(p => p.Key).ToList()) _agents.Remove(key);
        }
    }

    // peakKey names the caller whose peak this is: snapshots of different sources keep different peaks.
    public SpeedSnapshot Snapshot(long nowMs, long todayStartMs, Func<string, bool>? source = null, string peakKey = "")
    {
        lock (_gate)
        {
            bool Wanted(string s) => source is null || source(s);
            double Tokens(SpeedResponse r) => r.Output;
            double Cost(SpeedResponse r) => priceUsd?.Invoke(r) is { } usd ? (double)usd : 0;
            var segments = Segments(nowMs, Tokens, Wanted);
            var (measured, estimated) = Sum(segments, nowMs - WindowMs, nowMs);
            var live = (measured + estimated) / (WindowMs / 1000.0);
            var share = measured + estimated > 0 ? estimated / (measured + estimated) : 0;
            var costSegments = Segments(nowMs, Cost, Wanted);
            var (costM, costE) = Sum(costSegments, nowMs - WindowMs, nowMs);
            var costRate = (costM + costE) / (WindowMs / 1000.0);

            var bySource = new Dictionary<string, double>();
            foreach (var s in _responses.Values.Select(r => r.Source).Concat(_agents.Values.Select(a => a.Source)).Distinct())
            {
                var (m, e) = Sum(Segments(nowMs, Tokens, x => x == s), nowMs - WindowMs, nowMs);
                bySource[s] = (m + e) / (WindowMs / 1000.0);
            }

            var day = todayStartMs;
            if (day != _peakDay) { _peakDay = day; _peaks.Clear(); }
            var peak = _peaks.GetValueOrDefault(peakKey);
            if (live > peak.Value) _peaks[peakKey] = peak = (live, nowMs);

            var buckets = new List<SpeedBucket>(BucketCount);
            var lastSecond = nowMs / 1000;
            for (var k = BucketCount - 1; k >= 0; k--)
            {
                var from = (lastSecond - k) * 1000;
                var (m, e) = Sum(segments, from, Math.Min(from + 1000, nowMs));
                buckets.Add(new SpeedBucket(m, e));
            }

            var agents = _agents.Values.Where(a => Wanted(a.Source) && a.Phase != SpeedPhase.Idle && nowMs - a.LastLineMs <= StaleAgentMs).ToList();
            var today = _responses.Values.Where(r => r.EndMs >= todayStartMs && Wanted(r.Source)).ToList();
            var perSource = today.GroupBy(r => r.Source).ToDictionary(g => g.Key, g => Totals(g));
            var measuredToday = today.Where(r => r.Measured).ToList();
            var duration = measuredToday.Sum(r => r.DurationMs / 1000.0);
            var known = costSegments.Count == 0 ? 1 : KnownShare(nowMs, Wanted);
            var costBySource = today.GroupBy(r => r.Source).ToDictionary(g => g.Key, g => g.Sum(Cost));
            return new SpeedSnapshot(live, share, costRate, known,
                agents.Count(a => a.Phase == SpeedPhase.Generating), agents.Count(a => a.Phase == SpeedPhase.Tools),
                peak.Value, buckets, Totals(today), duration > 0 ? measuredToday.Sum(r => r.Output) / duration : 0, bySource, perSource, agents)
            { TodayCostUsd = costBySource.Values.Sum(), TodayCostBySource = costBySource, TodayPeakAtMs = peak.At };
        }
    }

    private static SpeedTotals Totals(IEnumerable<SpeedResponse> responses) =>
        responses.Aggregate(SpeedTotals.Empty, (t, r) => new SpeedTotals(t.Requests + 1, t.Input + r.Input, t.Output + r.Output));

    // The share of the window's in-flight estimate whose model has a price; below 0.995 the orb shows a "≥" prefix.
    private double KnownShare(long nowMs, Func<string, bool> wanted)
    {
        var recent = _responses.Values.Where(r => wanted(r.Source) && r.EndMs >= nowMs - WindowMs).ToList();
        if (recent.Count == 0) return 1;
        var total = recent.Sum(r => (double)r.Output);
        if (total <= 0) return 1;
        return recent.Where(r => priceUsd?.Invoke(r) is not null).Sum(r => (double)r.Output) / total;
    }

    // value per millisecond over [from, to]: measured, or estimated from a reference speed.
    private readonly record struct Segment(long From, long To, double PerMs, bool Estimated);

    private List<Segment> Segments(long nowMs, Func<SpeedResponse, double> value, Func<string, bool> wanted)
    {
        var list = new List<Segment>();
        foreach (var r in _responses.Values)
        {
            if (!wanted(r.Source) || r.EndMs < nowMs - 20 * 60_000) continue;
            if (r.Measured) list.Add(new Segment(r.EffectiveStartMs, r.EndMs, value(r) / r.DurationMs, false));
            else if (r.Unmeasured && Reference(r.AgentKey, r.Model, r.Source, nowMs, value) is { } speed)
                list.Add(new Segment(r.EffectiveStartMs, r.EndMs, speed / 1000, true));
        }
        foreach (var a in _agents.Values)
        {
            if (!wanted(a.Source) || a.Phase != SpeedPhase.Generating || a.InFlightStartMs is not { } start || nowMs - a.LastLineMs > StaleAgentMs) continue;
            var lastEnd = _responses.Values.Where(r => r.AgentKey == a.Key).Select(r => r.EndMs).DefaultIfEmpty(0).Max();
            if (Reference(a.Key, a.Model, a.Source, nowMs, value) is { } speed)
                list.Add(new Segment(Math.Max(start, lastEnd), nowMs, speed / 1000, true));
        }
        return list;
    }

    // Σ value / Σ duration of measured responses: the agent's last 3 within 10 min, else the model's last 10 within 30 min, else the source's.
    private double? Reference(string agent, string model, string source, long nowMs, Func<SpeedResponse, double> value)
    {
        double? Speed(IEnumerable<SpeedResponse> pool, int take, long within)
        {
            var picked = pool.Where(r => r.Measured && r.EndMs >= nowMs - within).OrderByDescending(r => r.EndMs).Take(take).ToList();
            var seconds = picked.Sum(r => r.DurationMs / 1000.0);
            return seconds > 0 ? picked.Sum(value) / seconds : null;
        }
        return Speed(_responses.Values.Where(r => r.AgentKey == agent), 3, RecentAgentMs)
            ?? Speed(_responses.Values.Where(r => r.Model == model), 10, FallbackMs)
            ?? Speed(_responses.Values.Where(r => r.Source == source), 10, FallbackMs);
    }

    private static (double Measured, double Estimated) Sum(List<Segment> segments, long from, long to)
    {
        double m = 0, e = 0;
        foreach (var s in segments)
        {
            var overlap = Math.Min(to, s.To) - Math.Max(from, s.From);
            if (overlap <= 0) continue;
            if (s.Estimated) e += s.PerMs * overlap; else m += s.PerMs * overlap;
        }
        // One-second buckets report tokens per second, so the per-window sums above are divided by the caller; a bucket is 1 s wide.
        return (m, e);
    }
}
