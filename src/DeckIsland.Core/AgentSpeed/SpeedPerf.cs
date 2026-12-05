// The performance score of agent-speed (METRICS 6.9, MIT, © 2026 zoefix; see THIRD-PARTY-NOTICES): a weighted geometric mean of
// seven components against fixed reference values, 1000 being the reference level with no upper limit.
// shortcut: no 14-day baseline ("vs usual") and no history records; the card shows the live score only. Add them with the History store.
namespace DeckIsland.Core.AgentSpeed;

// T output throughput, L first-content latency, N tool calls per active minute, R reasoning throughput, H cache hit rate,
// U tool time, S tool success: the order the sums run in.
public enum PerfPart { T, L, N, R, H, U, S }

public enum PerfAbsence { None, NotRecorded, FewSamples }

public enum PerfForm { None, Resting, Live }

public readonly record struct PerfComponent(PerfPart Part, PerfAbsence Reason, int Samples, double? Measure, double? Ratio)
{
    public bool Present => Reason == PerfAbsence.None;
    public double? SubScore => Ratio is { } r ? 1000 * r : null;
}

// One tool call of an agent: when it was made, when its first result came, and whether that result said it failed (null: unknown).
public sealed record SpeedAction(string Id, long AtMs, long? ResultMs = null, bool? Failed = null)
{
    // For the work signals: the tool, a digest of its input and whether it was read while seeding.
    public string Tool { get; init; } = "";
    public ulong Digest { get; init; }
    public bool Seeded { get; init; }
}

// The last 64 actions of one file, shared between the parser that writes them and the engine that reads them.
public sealed class SpeedActions
{
    public const int Cap = 64;
    private readonly object _gate = new();
    private readonly List<SpeedAction> _list = [];

    public void Call(string id, long atMs)
    {
        lock (_gate)
        {
            if (_list.Any(a => a.Id == id)) return;
            _list.Add(new SpeedAction(id, atMs));
            if (_list.Count > Cap) _list.RemoveAt(0);
        }
    }

    // Only the first result of a call counts; a result for an unknown call is ignored.
    public void Result(string id, long atMs, bool? failed)
    {
        lock (_gate)
        {
            var i = _list.FindIndex(a => a.Id == id);
            if (i >= 0 && _list[i].ResultMs is null) _list[i] = _list[i] with { ResultMs = atMs, Failed = failed };
        }
    }

    // The agent's whole list as its parser keeps it (the last 64 actions, oldest first).
    public void Replace(IEnumerable<SpeedAction> actions) { lock (_gate) { _list.Clear(); _list.AddRange(actions.TakeLast(Cap)); } }

    public List<SpeedAction> Copy() { lock (_gate) return [.. _list]; }
}

public sealed record SpeedPerf(PerfForm Form, double? Score, int N, int Tools, long ActiveMs, string? Model, IReadOnlyList<PerfComponent> Components, IReadOnlyList<long> Latencies)
{
    public int? Shown => Score is { } s ? Round(s) : null;
    // Fewer than 10 timed requests.
    public bool Provisional => Score is not null && N < SpeedPerfMath.ProvisionalBelow;
    public PerfComponent Part(PerfPart part) => Components[(int)part];
    public static int Round(double v) { var s = v >= 0 ? Math.Floor(v + 0.5) : -Math.Floor(-v + 0.5); return double.IsNaN(s) ? 0 : (int)Math.Clamp(s, -int.MaxValue, int.MaxValue); }
}

public static class SpeedPerfMath
{
    public const int SampleSize = 20, MinSamples = 3, ProvisionalBelow = 10, ToolCap = 64;
    public const long WindowMs = 30 * 60_000, ToolMaxMs = 15 * 60_000, ToolFloorMs = 50;
    private static readonly PerfPart[] Order = [PerfPart.T, PerfPart.L, PerfPart.N, PerfPart.R, PerfPart.H, PerfPart.U, PerfPart.S];

    public static double Weight(PerfPart part) => part switch { PerfPart.T => 0.30, PerfPart.L => 0.20, PerfPart.N => 0.15, PerfPart.R => 0.10, PerfPart.H => 0.10, PerfPart.U => 0.10, _ => 0.05 };

    private static double RawRatio(PerfPart part, double m) => part switch
    {
        PerfPart.T => m / 50, PerfPart.L => 5000 / Math.Max(m, 250), PerfPart.N => m / 3, PerfPart.R => m / 20, PerfPart.H => m / 0.95, PerfPart.U => 400 / m, _ => m / 0.95,
    };

    // T has a floor and no upper bound; every other ratio is clamped to [0.05, 20].
    private static double Clamp(PerfPart part, double ratio) => part == PerfPart.T ? Math.Max(0.01, ratio) : Math.Min(20, Math.Max(0.05, ratio));

    // Only Claude and Codex write when a response's first content came and which tools were called (METRICS 6.9); a source that does not
    // never has L, N, U or S. Every source here counts reasoning and cache reads when it logs them.
    private static bool NotRecorded(PerfPart part, string source) => part is PerfPart.L or PerfPart.N or PerfPart.U or PerfPart.S
        && source is not (SpeedSources.Codex or SpeedSources.ClaudeCode or SpeedSources.ClaudeDesktop);

    public static (PerfComponent[] Components, double? Score) Combine(string source, ReadOnlySpan<(double? Measure, int Samples)> measures)
    {
        var components = new PerfComponent[7];
        double logSum = 0, weights = 0;
        for (var i = 0; i < 7; i++)
        {
            var part = Order[i];
            var (measure, samples) = measures[i];
            if (measure is not { } value)
            {
                components[i] = new PerfComponent(part, NotRecorded(part, source) ? PerfAbsence.NotRecorded : PerfAbsence.FewSamples, samples, null, null);
                continue;
            }
            var ratio = Clamp(part, RawRatio(part, value));
            components[i] = new PerfComponent(part, PerfAbsence.None, samples, value, ratio);
            logSum += Weight(part) * Math.Log(ratio);
            weights += Weight(part);
        }
        return (components, weights > 0 ? 1000 * Math.Exp(logSum / weights) : null);
    }

    // The agent's measured responses of the last 30 minutes, the newest 20.
    public static List<SpeedResponse> Sample(IEnumerable<SpeedResponse> responses, long nowMs) =>
        [.. responses.Where(r => r.Measured && r.EndMs >= nowMs - WindowMs && r.EndMs <= nowMs)
            .OrderByDescending(r => r.EndMs).ThenBy(r => r.Key, StringComparer.Ordinal).Take(SampleSize)];

    public static long? LatencyMs(SpeedResponse r) => r.FirstMs is { } first && r.StartMs is { } start && first >= start ? first - start : null;

    public static SpeedPerf Evaluate(string source, bool idle, IReadOnlyList<SpeedResponse> sample, IReadOnlyList<SpeedAction> actions, long nowMs)
    {
        var n = sample.Count;
        var intervals = sample.Select(r => (Start: r.EffectiveStartMs, End: r.EndMs)).ToList();
        long? spanStart = n > 0 ? sample.Min(r => r.EffectiveStartMs) : null;
        var calls = n >= MinSamples && spanStart is { } span ? Calls(actions, span, nowMs) : [];
        intervals.AddRange(calls.Select(c => (c.AtMs, c.ResultMs!.Value)));
        var active = UnionLength(intervals);

        var measures = new (double? Measure, int Samples)[7];
        var latencies = sample.Select(LatencyMs).OfType<long>().ToList();
        if (n >= MinSamples)
        {
            long output = 0, duration = 0, reason = 0, reasonMs = 0, cachedSum = 0, inputSum = 0;
            int thought = 0, cached = 0;
            foreach (var r in sample)
            {
                output += r.Output; duration += r.DurationMs;
                var reasoning = Math.Min(r.Reasoning, r.Output);
                if (reasoning > 0) { thought++; reason += reasoning; reasonMs += r.DurationMs; }
                if (r.Input > 0) { cached++; cachedSum += r.CacheRead; inputSum += r.Input; }
            }
            measures[(int)PerfPart.T] = (output / (duration / 1000.0), n);
            measures[(int)PerfPart.L] = (latencies.Count >= MinSamples ? Median(latencies) : null, latencies.Count);
            measures[(int)PerfPart.R] = (thought >= MinSamples ? reason / (reasonMs / 1000.0) : null, thought);
            measures[(int)PerfPart.H] = (cached >= MinSamples ? (double)cachedSum / inputSum : null, cached);
            var k = calls.Count;
            if (k >= MinSamples)
            {
                double logs = 0; var failed = 0;
                foreach (var c in calls) { logs += Math.Log(Math.Max(c.ResultMs!.Value - c.AtMs, ToolFloorMs)); failed += c.Failed == true ? 1 : 0; }
                measures[(int)PerfPart.N] = (active > 0 ? k / (active / 60_000.0) : null, k);
                measures[(int)PerfPart.U] = (Math.Exp(logs / k), k);
                measures[(int)PerfPart.S] = (1 - (double)failed / k, k);
            }
            else { measures[(int)PerfPart.N] = measures[(int)PerfPart.U] = measures[(int)PerfPart.S] = (null, k); }
        }
        else measures[(int)PerfPart.T] = (null, n);

        var (components, score) = Combine(source, measures);
        var form = score is null ? PerfForm.None : idle ? PerfForm.Resting : PerfForm.Live;
        return new SpeedPerf(form, score, n, calls.Count, active, n > 0 ? sample[0].Model : null, components, latencies);
    }

    private static List<SpeedAction> Calls(IReadOnlyList<SpeedAction> actions, long spanStart, long nowMs) =>
        [.. actions.Skip(Math.Max(0, actions.Count - ToolCap)).Where(a => a.ResultMs is { } r && a.AtMs >= spanStart && r <= nowMs && r - a.AtMs >= 0 && r - a.AtMs <= ToolMaxMs)];

    private static long UnionLength(List<(long Start, long End)> intervals)
    {
        intervals.Sort();
        long total = 0; long? start = null, end = null;
        foreach (var (s, e) in intervals)
        {
            if (e <= s) continue;
            if (end is not { } current || s > current) { if (start is { } open) total += end!.Value - open; start = s; end = e; }
            else end = Math.Max(current, e);
        }
        return total + (start is { } last ? end!.Value - last : 0);
    }

    private static double Median(List<long> values)
    {
        values.Sort();
        var mid = values.Count / 2;
        return values.Count % 2 == 1 ? values[mid] : (values[mid - 1] + values[mid]) / 2.0;
    }
}
