// Live token-speed engine. The windowing, estimate and bucket rules follow agent-speed's METRICS spec
// (https://github.com/zoefix/agent-speed, MIT, © 2026 zoefix); see THIRD-PARTY-NOTICES.
namespace DeckIsland.Core.AgentSpeed;

public static class SpeedSources
{
    public const string ClaudeCode = "claude-code", ClaudeDesktop = "claude-desktop", Codex = "codex", OpenCode = "opencode", Gemini = "gemini",
        Antigravity = "antigravity", Kimi = "kimi", GrokBuild = "grok-build";

    // The sources the page, the orbs and the settings know, with their colours.
    public static readonly (string Id, string Name, string Colour)[] Catalog =
    [
        (Codex, "Codex", "#34D399"), (ClaudeCode, "Claude Code", "#FB923C"), (ClaudeDesktop, "Claude Desktop", "#A78BFA"),
        (OpenCode, "OpenCode", "#F5B041"), (Gemini, "Gemini CLI", "#38BDF8"), (Antigravity, "Antigravity", "#EC4899"),
        (Kimi, "Kimi Code CLI", "#E5707E"), (GrokBuild, "Grok Build", "#8892A4")
    ];
}

public enum SpeedPhase { Idle, Generating, Tools }

// One model response. Times are Unix milliseconds. StartMs is when the request was sent (null when the log does not say).
public sealed record SpeedResponse(string Key, string Source, string AgentKey, string Model, long? StartMs, long EndMs,
    long Input, long CacheRead, long CacheWrite, long CacheWrite1h, long Output, bool Final)
{
    private const long MaxIntervalMs = 15 * 60_000, MinDurationMs = 500;

    // When the response's first content was written (null when the log does not say), and its reasoning tokens (already inside Output).
    public long? FirstMs { get; init; }
    public long Reasoning { get; init; }
    // The requests the response stands for (an agent may batch several) and its price in integer micro-USD from the day's price
    // table; null when no price is known. A response without one is priced by the engine's fallback, if it has one.
    public long Requests { get; init; } = 1;
    public long? CostMicroUsd { get; init; }
    public bool HasInterval => StartMs is { } s && EndMs >= s && EndMs - s <= MaxIntervalMs;
    public long EffectiveStartMs => Math.Min(StartMs ?? EndMs, EndMs - MinDurationMs);
    public long DurationMs => EndMs - EffectiveStartMs;
    // Final with a valid interval: counts as a measured speed. Not final with a valid interval: its time is estimated.
    public bool Measured => Final && HasInterval;
    public bool Unmeasured => !Final && HasInterval;
}

public sealed record SpeedAgent(string Key, string Source, string Project, string Model, SpeedPhase Phase, long PhaseSinceMs, long? InFlightStartMs, long LastLineMs)
{
    // The reasoning effort the agent last logged ("medium", "high", "xhigh"...); null when it logs none.
    public string? Effort { get; init; }
    // The effort comes from a config file only, not from what the agent logged; and the speed it runs at.
    public bool EffortConfigured { get; init; }
    public string? Speed { get; init; }
    // The key of the agent that started this sub-agent; null for an agent of its own.
    public string? ParentKey { get; init; }
}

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
    // One-second buckets of the live chart, one series per source that has activity in the window.
    public IReadOnlyDictionary<string, IReadOnlyList<SpeedBucket>> BucketsBySource { get; init; } = new Dictionary<string, IReadOnlyList<SpeedBucket>>();
    public long TodayPeakAtMs { get; init; }
    // Each working agent's live output speed, by agent key.
    public IReadOnlyDictionary<string, double> LiveByAgent { get; init; } = new Dictionary<string, double>();
    // Agents shown as rows: the working ones and those idle ones that still have a score; and each one's performance score by agent key.
    public IReadOnlyList<SpeedAgent> Rows { get; init; } = [];
    public IReadOnlyDictionary<string, SpeedPerf> Perf { get; init; } = new Dictionary<string, SpeedPerf>();
    // Each agent's work signals (METRICS 6.10): going in circles, repeating, how much is new, and what failed and recovered.
    public IReadOnlyDictionary<string, global::AgentSpeed.Core.Work.WorkSignals> Signals { get; init; } = new Dictionary<string, global::AgentSpeed.Core.Work.WorkSignals>();

    // A made-up reading of a whole session for Preview Effects on the page: the curve of SpeedDemo `seconds` into the demo, the five
    // minutes before it as the chart's history, three sources and four agents sharing the speed, and growing totals.
    public static SpeedSnapshot DemoFull(double seconds, double redline)
    {
        double At(double t) => t < 0 ? 0 : SpeedDemo.Value(t, redline);
        var live = At(seconds);
        var buckets = new List<SpeedBucket>(SpeedEngine.BucketCount);
        for (var k = SpeedEngine.BucketCount - 1; k >= 0; k--)
        {
            var v = At(seconds - k);
            // The newest seconds are the engine's estimate until the responses land.
            buckets.Add(k < 4 ? new SpeedBucket(v * 0.4, v * 0.6) : new SpeedBucket(v, 0));
        }
        (string Source, double Share, string Project, string Model, SpeedPhase Phase)[] shares =
        [
            (SpeedSources.Codex, 0.45, "rocket", "gpt-6.2-sol", SpeedPhase.Generating),
            (SpeedSources.ClaudeCode, 0.30, "nova", "claude-opus-5-5", SpeedPhase.Generating),
            (SpeedSources.ClaudeCode, 0.15, "nova", "claude-sonnet-5-5", SpeedPhase.Generating),
            (SpeedSources.ClaudeCode, 0.08, "nova", "claude-haiku-5-5", SpeedPhase.Generating),
            (SpeedSources.ClaudeDesktop, 0.10, "deckisland", "claude-opus-5-5", seconds > 9 ? SpeedPhase.Tools : SpeedPhase.Generating),
            (SpeedSources.Antigravity, 0, "halo", "gemini-3.1-pro", SpeedPhase.Tools),
            (SpeedSources.Gemini, 0, "quasar", "gemini-3.1-flash", SpeedPhase.Tools),
            (SpeedSources.Kimi, 0, "meridian", "kimi-k2.5", SpeedPhase.Tools)
        ];
        var agents = shares.Select((x, i) => new SpeedAgent("demo" + i, x.Source, x.Project, x.Model, x.Phase, 0, null, 0) { Speed = i == 0 ? "fast" : null, Effort = i == 0 ? "ultra" : i == 1 ? "high" : i == 2 ? "medium" : i == 3 ? "low" : "medium", ParentKey = i is 2 or 3 ? "demo1" : null }).ToList();
        // Made-up measures per agent, so the rows and the score card have something to show.
        var perf = agents.Select((a, i) =>
        {
            var m = new (double? Measure, int Samples)[] { (60 + 40 * i, 12), (3000 + 900 * i, 12), (2.5 + i, 9), a.Source == SpeedSources.Codex ? (30.0, 8) : (null, 0), (0.9, 12), (700 + 200 * i, 9), (0.95, 9) };
            var (components, score) = SpeedPerfMath.Combine(a.Source, m);
            return (a.Key, new SpeedPerf(PerfForm.Live, score, 12, 9, 60_000, a.Model, components, []));
        }).ToDictionary(x => x.Key, x => x.Item2);
        var byAgent = shares.Select((x, i) => ("demo" + i, live * x.Share)).ToDictionary(x => x.Item1, x => x.Item2);
        var bySource = shares.GroupBy(x => x.Source).ToDictionary(g => g.Key, g => live * g.Sum(x => x.Share));
        var grown = 1 + seconds / SpeedDemo.Seconds;
        var perSource = new Dictionary<string, SpeedTotals>
        {
            [SpeedSources.Codex] = new((long)(18 * grown), (long)(9_400_000 * grown), (long)(41_000 * grown)),
            [SpeedSources.ClaudeCode] = new((long)(12 * grown), (long)(7_100_000 * grown), (long)(26_000 * grown)),
            [SpeedSources.ClaudeDesktop] = new((long)(9 * grown), (long)(4_600_000 * grown), (long)(16_000 * grown)),
            [SpeedSources.OpenCode] = new((long)(5 * grown), (long)(900_000 * grown), (long)(2_400 * grown)),
            [SpeedSources.Gemini] = new((long)(7 * grown), (long)(1_300_000 * grown), (long)(3_100 * grown)),
            [SpeedSources.Antigravity] = new((long)(6 * grown), (long)(1_100_000 * grown), (long)(2_800 * grown)),
            [SpeedSources.Kimi] = new((long)(4 * grown), (long)(700_000 * grown), (long)(1_900 * grown)),
            [SpeedSources.GrokBuild] = new((long)(3 * grown), (long)(500_000 * grown), (long)(1_200 * grown))
        };
        var sourceShare = shares.GroupBy(x => x.Source).ToDictionary(g => g.Key, g => g.Sum(x => x.Share));
        var bucketsBySource = sourceShare.ToDictionary(p => p.Key, p => (IReadOnlyList<SpeedBucket>)buckets.Select(b =>
            new SpeedBucket(b.Measured * p.Value, b.Estimated * p.Value)).ToList());
        var cost = new Dictionary<string, double> { [SpeedSources.Codex] = 0.9 * grown, [SpeedSources.ClaudeCode] = 4.1 * grown, [SpeedSources.ClaudeDesktop] = 2.3 * grown };
        var total = new SpeedTotals(perSource.Values.Sum(t => t.Requests), perSource.Values.Sum(t => t.Input), perSource.Values.Sum(t => t.Output));
        var peak = Enumerable.Range(0, (int)seconds + 1).Max(t => At(t));
        return new SpeedSnapshot(live, 0.4, live * 0.00001, 1, agents.Count(a => a.Phase == SpeedPhase.Generating), agents.Count(a => a.Phase == SpeedPhase.Tools),
            peak, buckets, total, 118, bySource, perSource, agents)
        {
            Rows = agents, Perf = perf, Signals = new Dictionary<string, global::AgentSpeed.Core.Work.WorkSignals> { ["demo1"] = new(4, null, 0.25, 3, 1) }, TodayCostUsd = cost.Values.Sum(), TodayCostBySource = cost, BucketsBySource = bucketsBySource, TodayPeakAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), LiveByAgent = byAgent
        };
    }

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
    // Whether a source is read at all (Settings > Data sources); what a turned-off source already counted stays until the day ends.
    public Func<string, bool> Enabled { get; set; } = _ => true;
    // Whether a source's cost counts (Settings > Agent speed > Cost: a subscription is left out unless counted); one rule for the
    // totals, the live cost rate and the orbs. A left-out source counts as free, not as unpriced.
    public Func<string, bool> CountsCost { get; set; } = _ => true;
    private long _peakDay;
    private (double Value, long At)? _measuredPeak;
    // Today's peak per caller (each orb and the page count their own sources), and when it was set.
    private readonly Dictionary<string, (double Value, long At)> _peaks = [];

    // Insert or replace the response with this key. A key already seen under another agent is ignored: forks and resumes copy history.
    public bool Upsert(SpeedResponse response)
    {
        if (!Enabled(response.Source)) return false;
        lock (_gate)
        {
            if (_responses.TryGetValue(response.Key, out var old) && old.AgentKey != response.AgentKey) return false;
            _responses[response.Key] = response;
            _measuredPeak = null;
            return true;
        }
    }

    public bool OwnedElsewhere(string key, string agentKey)
    {
        lock (_gate) return _responses.TryGetValue(key, out var old) && old.AgentKey != agentKey;
    }

    private readonly Dictionary<string, SpeedActions> _actions = [];
    public void SetActions(string agentKey, SpeedActions actions) { lock (_gate) _actions[agentKey] = actions; }

    public void RemoveAgent(string key) { lock (_gate) { _agents.Remove(key); _actions.Remove(key); } }

    public void SetAgent(SpeedAgent agent) { if (Enabled(agent.Source)) lock (_gate) _agents[agent.Key] = agent; }

    // Drop what can no longer reach today's totals or any estimate window.
    public void Prune(long nowMs, long todayStartMs)
    {
        var floor = Math.Min(todayStartMs, nowMs - FallbackMs) - 3_600_000;
        lock (_gate)
        {
            foreach (var key in _responses.Where(p => p.Value.EndMs < floor).Select(p => p.Key).ToList()) _responses.Remove(key);
            foreach (var key in _agents.Where(p => p.Value.LastLineMs < floor).Select(p => p.Key).ToList()) { _agents.Remove(key); _actions.Remove(key); }
        }
    }

    // peakKey names the caller whose peak this is: snapshots of different sources keep different peaks.
    public SpeedSnapshot Snapshot(long nowMs, long todayStartMs, Func<string, bool>? source = null, string peakKey = "")
    {
        lock (_gate)
        {
            bool Wanted(string s) => source is null || source(s);
            double Tokens(SpeedResponse r) => r.Output;
            double Cost(SpeedResponse r) => CostUsd(r) ?? 0;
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
            if (day != _peakDay) { _peakDay = day; _peaks.Clear(); _measuredPeak = null; }
            var peak = _peaks.GetValueOrDefault(peakKey);
            if (live > peak.Value) _peaks[peakKey] = peak = (live, nowMs);

            var buckets = new List<SpeedBucket>(SpeedEngine.BucketCount);
            var lastSecond = nowMs / 1000;
            for (var k = SpeedEngine.BucketCount - 1; k >= 0; k--)
            {
                var from = (lastSecond - k) * 1000;
                var (m, e) = Sum(segments, from, Math.Min(from + 1000, nowMs));
                buckets.Add(new SpeedBucket(m, e));
            }
            var bucketsBySource = new Dictionary<string, IReadOnlyList<SpeedBucket>>();
            foreach (var id in bySource.Keys)
            {
                var sourceSegments = Segments(nowMs, Tokens, x => x == id);
                var list = new List<SpeedBucket>(SpeedEngine.BucketCount);
                for (var k = SpeedEngine.BucketCount - 1; k >= 0; k--)
                {
                    var from = (lastSecond - k) * 1000;
                    var (m, e) = Sum(sourceSegments, from, Math.Min(from + 1000, nowMs));
                    list.Add(new SpeedBucket(m, e));
                }
                bucketsBySource[id] = list;
            }

            var agents = _agents.Values.Where(a => Wanted(a.Source) && a.Phase != SpeedPhase.Idle && nowMs - a.LastLineMs <= StaleAgentMs).ToList();
            var today = _responses.Values.Where(r => r.EndMs >= todayStartMs && Wanted(r.Source)).ToList();
            var perSource = today.GroupBy(r => r.Source).ToDictionary(g => g.Key, g => Totals(g));
            var measuredToday = today.Where(r => r.Measured).ToList();
            if (source is null)
            {
                _measuredPeak ??= MeasuredDayPeak(measuredToday, todayStartMs);
                if (_measuredPeak.Value.Value >= peak.Value) peak = _measuredPeak.Value;
            }
            var duration = measuredToday.Sum(r => r.DurationMs / 1000.0);
            var known = costSegments.Count == 0 ? 1 : KnownShare(nowMs, Wanted);
            var costBySource = today.GroupBy(r => r.Source).ToDictionary(g => g.Key, g => g.Sum(Cost));
            var perf = new Dictionary<string, SpeedPerf>();
            var signals = new Dictionary<string, global::AgentSpeed.Core.Work.WorkSignals>();
            var rows = new List<SpeedAgent>();
            foreach (var a in _agents.Values.Where(a => Wanted(a.Source) && nowMs - a.LastLineMs <= SpeedPerfMath.WindowMs))
            {
                var idle = a.Phase == SpeedPhase.Idle || nowMs - a.LastLineMs > StaleAgentMs;
                var sample = SpeedPerfMath.Sample(_responses.Values.Where(r => r.AgentKey == a.Key), nowMs);
                var evaluation = SpeedPerfMath.Evaluate(a.Source, idle, sample, _actions.TryGetValue(a.Key, out var list) ? list.Copy() : [], nowMs);
                perf[a.Key] = evaluation;
                if (_actions.TryGetValue(a.Key, out var recent))
                    signals[a.Key] = global::AgentSpeed.Core.Monitoring.PortWork.Signals(recent.Copy().Select(x => new global::AgentSpeed.Core.Monitoring.PortAction(x.AtMs, x.ResultMs, x.Failed) { Tool = x.Tool, Digest = x.Digest, Seeded = x.Seeded }), nowMs);
                if (!idle || evaluation.Score is not null) rows.Add(a);
            }
            return new SpeedSnapshot(live, share, costRate, known,
                agents.Count(a => a.Phase == SpeedPhase.Generating), agents.Count(a => a.Phase == SpeedPhase.Tools),
                peak.Value, buckets, Totals(today), duration > 0 ? measuredToday.Sum(r => r.Output) / duration : 0, bySource, perSource, agents)
            { Rows = rows, Perf = perf, Signals = signals, TodayCostUsd = costBySource.Values.Sum(), TodayCostBySource = costBySource, BucketsBySource = bucketsBySource, TodayPeakAtMs = peak.At,
              LiveByAgent = agents.ToDictionary(a => a.Key, a => Sum(segments.Where(x => x.Agent == a.Key).ToList(), nowMs - WindowMs, nowMs) is var (m, e) ? (m + e) / (WindowMs / 1000.0) : 0) };
        }
    }

    private static (double Value, long At) MeasuredDayPeak(List<SpeedResponse> responses, long dayStartMs)
    {
        var buckets = new SortedDictionary<long, double>();
        foreach (var response in responses)
        {
            var start = Math.Max(dayStartMs, response.EffectiveStartMs);
            for (var second = start / 1000; second * 1000 < response.EndMs; second++)
            {
                var overlap = Math.Min((second + 1) * 1000, response.EndMs) - Math.Max(second * 1000, start);
                buckets[second] = buckets.GetValueOrDefault(second) + (double)response.Output * overlap / response.DurationMs;
            }
        }

        (double Value, long At) peak = default;
        foreach (var (second, tokens) in buckets)
        {
            var speed = (tokens + buckets.GetValueOrDefault(second - 1) + buckets.GetValueOrDefault(second - 2)) / 3;
            if (speed > peak.Value) peak = (speed, (second + 1) * 1000);
        }
        return peak;
    }

    private static SpeedTotals Totals(IEnumerable<SpeedResponse> responses) =>
        responses.Aggregate(SpeedTotals.Empty, (t, r) => new SpeedTotals(t.Requests + r.Requests, t.Input + r.Input, t.Output + r.Output));

    // The response's cost in USD: 0 for a source whose cost is left out, the priced micro-USD, else the fallback; null when unknown.
    private double? CostUsd(SpeedResponse r) =>
        !CountsCost(r.Source) ? 0 : r.CostMicroUsd is { } micro ? micro / 1_000_000.0 : priceUsd?.Invoke(r) is { } usd ? (double)usd : null;

    // The share of the window's in-flight estimate whose model has a price; below 0.995 the orb shows a "≥" prefix.
    private double KnownShare(long nowMs, Func<string, bool> wanted)
    {
        var recent = _responses.Values.Where(r => wanted(r.Source) && r.EndMs >= nowMs - WindowMs).ToList();
        if (recent.Count == 0) return 1;
        var total = recent.Sum(r => (double)r.Output);
        if (total <= 0) return 1;
        return recent.Where(r => CostUsd(r) is not null).Sum(r => (double)r.Output) / total;
    }

    // value per millisecond over [from, to]: measured, or estimated from a reference speed.
    private readonly record struct Segment(long From, long To, double PerMs, bool Estimated, string Agent = "");

    private List<Segment> Segments(long nowMs, Func<SpeedResponse, double> value, Func<string, bool> wanted)
    {
        var list = new List<Segment>();
        foreach (var r in _responses.Values)
        {
            if (!wanted(r.Source) || r.EndMs < nowMs - 20 * 60_000) continue;
            if (r.Measured) list.Add(new Segment(r.EffectiveStartMs, r.EndMs, value(r) / r.DurationMs, false, r.AgentKey));
            else if (r.Unmeasured && Reference(r.AgentKey, r.Model, r.Source, nowMs, value) is { } speed)
                list.Add(new Segment(r.EffectiveStartMs, r.EndMs, speed / 1000, true, r.AgentKey));
        }
        foreach (var a in _agents.Values)
        {
            if (!wanted(a.Source) || a.Phase != SpeedPhase.Generating || a.InFlightStartMs is not { } start || nowMs - a.LastLineMs > StaleAgentMs) continue;
            var lastEnd = _responses.Values.Where(r => r.AgentKey == a.Key).Select(r => r.EndMs).DefaultIfEmpty(0).Max();
            if (Reference(a.Key, a.Model, a.Source, nowMs, value) is { } speed)
                list.Add(new Segment(Math.Max(start, lastEnd), nowMs, speed / 1000, true, a.Key));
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
