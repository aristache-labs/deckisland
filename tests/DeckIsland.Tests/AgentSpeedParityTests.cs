using AgentSpeed.Core;
using AgentSpeed.Core.Monitoring;
using DeckIsland.Core.AgentSpeed;

// One Claude Code transcript read by the live monitor and by the history analysis: the same local day must come out the same, before
// formatting. It holds a duplicate, a streaming response made final, a fast-mode response, an unknown model, and one crossing midnight.
internal static class AgentSpeedParityTests
{
    private static readonly DateTime Day = new(2026, 11, 30);

    private static long Ms(DateTime local) => new DateTimeOffset(local).ToUnixTimeMilliseconds();

    private static string Line(string type, DateTime at, string body) =>
        "{\"cwd\":\"C:\\\\work\\\\nova\",\"sessionId\":\"parity\",\"version\":\"2.1.300\",\"entrypoint\":\"cli\",\"type\":\"" + type + "\",\"uuid\":\"u"
        + Ms(at) + type + "\",\"timestamp\":\"" + new DateTimeOffset(at).ToString("o") + "\"" + body + "}";

    private static string User(DateTime at) => Line("user", at, ",\"message\":{\"role\":\"user\",\"content\":\"go\"}");

    private static string Assistant(DateTime at, string id, string model, int output, bool final, bool fast = false) => Line("assistant", at,
        ",\"requestId\":\"req_" + id + "\",\"message\":{\"id\":\"" + id + "\",\"type\":\"message\",\"role\":\"assistant\",\"model\":\"" + model
        + "\",\"content\":[{\"type\":\"text\"}],\"stop_reason\":" + (final ? "\"end_turn\"" : "null") + ",\"usage\":{\"input_tokens\":100,"
        + "\"cache_creation_input_tokens\":0,\"cache_read_input_tokens\":900,\"output_tokens\":" + output + (fast ? ",\"speed\":\"fast\"" : "") + "}}");

    private static IEnumerable<string> Transcript()
    {
        DateTime At(int h, int m, int s) => Day.AddHours(h).AddMinutes(m).AddSeconds(s);
        yield return User(Day.AddSeconds(-4));
        yield return Assistant(Day.AddSeconds(3), "msg_M", "claude-opus-5-5", 500, true);          // crosses midnight
        yield return User(At(10, 0, 0));
        yield return Assistant(At(10, 0, 5), "msg_A", "claude-opus-5-5", 400, true);
        yield return Assistant(At(10, 0, 5), "msg_A", "claude-opus-5-5", 400, true);               // duplicate
        yield return User(At(11, 0, 0));
        yield return Assistant(At(11, 0, 3), "msg_B", "claude-opus-5-5", 10, false);               // streaming…
        yield return Assistant(At(11, 0, 6), "msg_B", "claude-opus-5-5", 300, true);               // …made final
        yield return User(At(12, 0, 0));
        yield return Assistant(At(12, 0, 4), "msg_C", "claude-opus-5-5", 200, true, fast: true);   // fast prices
        yield return User(At(13, 0, 0));
        yield return Assistant(At(13, 0, 4), "msg_U", "claude-made-up-9", 100, true);              // no price
    }

    internal static void Run(Action<string, bool> check)
    {
        TrafficReadouts(check);
        var temp = Path.Combine(Path.GetTempPath(), "deckisland-parity-" + Guid.NewGuid().ToString("N"));
        var projects = Path.Combine(temp, "projects");
        Directory.CreateDirectory(Path.Combine(projects, "C--work-nova"));
        File.WriteAllLines(Path.Combine(projects, "C--work-nova", "parity.jsonl"), Transcript());
        IReadOnlyList<string> Roots(PortFamily family) => family == PortFamily.Claude ? [projects] : [];
        var pricing = new global::AgentSpeed.Core.Pricing.PriceBook();
        try
        {
            // History first: it binds the day to a price table, which the live side then uses too.
            var hub = new HistoryHub(null);
            using var history = new HistoryService(hub, new MonitorConfiguration(new HashSet<SourceKind> { SourceKind.ClaudeCode }, Roots),
                Path.Combine(temp, "history.sqlite"), pricing);
            history.Start();
            Wait(() => hub.State.Kind == HistoryStateKind.Ready);
            var row = hub.Days.Single(d => d.Day == "2026-11-30" && d.Source == SourceKind.ClaudeCode);

            // A burst before the page opened: the engine sees the whole day at its first reading.
            var engine = new SpeedEngine();
            using var feed = new SpeedFeed(engine, family => family == SpeedFeed.Key(PortFamily.Claude) ? [projects] : [], pricing);
            var (start, now) = (Ms(Day), Ms(Day.AddHours(23)));
            Wait(() => engine.Snapshot(now, start).Today.Requests >= row.Totals.Requests);
            var live = engine.Snapshot(now, start);

            check("Parity: requests (duplicate once, replaced once, midnight on its end day)", live.Today.Requests == row.Totals.Requests && row.Totals.Requests == 5);
            check("Parity: input and output tokens", live.Today.Input == row.Totals.Input && live.Today.Output == row.Totals.Output && row.Totals.Output == 1500);
            check("Parity: cost in micro-USD from the same day's table, the unknown model unpriced",
                Math.Round(live.TodayCostUsd * 1_000_000) == row.Cost?.CostMicroUsd && row.Cost?.UnpricedRequests == 1);
            var historySpeed = row.MeasuredMs > 0 ? row.MeasuredOutput / (row.MeasuredMs / 1000.0) : 0;
            check("Parity: measured average speed", Math.Abs(live.AverageSpeed - historySpeed) < 1e-9 && historySpeed > 0);

            engine.CountsCost = _ => false;
            var excluded = engine.Snapshot(now, start);
            check("A left-out subscription has no cost, live or in total, and counts as priced", excluded.TodayCostUsd == 0 && excluded.CostPerSecondUsd == 0);
            engine.CountsCost = _ => true;

            check("The measured peak of a burst before the page opened has its time on the day", live.TodayPeak > 0 && live.TodayPeakAtMs >= start && live.TodayPeakAtMs < Ms(Day.AddDays(1)));
            history.ObservePeak(live.TodayPeak, live.TodayPeakAtMs);
            history.Refresh();
            Wait(() => hub.Days.Any(d => d.Day == "2026-11-30" && d.PeakAtMs == live.TodayPeakAtMs));
            var stored = hub.Days.First(d => d.Day == "2026-11-30");
            check("The live peak is kept with its day and time", stored.Peak == live.TodayPeak && stored.PeakAtMs == live.TodayPeakAtMs);
        }
        finally
        {
            try { Directory.Delete(temp, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    // A source row's live traffic: off, helper unavailable, waiting for a sample, and a measured rate (a zero included), with or without tools.
    private static void TrafficReadouts(Action<string, bool> check)
    {
        var running = new global::AgentSpeed.Core.Traffic.TrafficSnapshot
        {
            Enabled = true, ProcessState = global::AgentSpeed.Core.Traffic.ProcessTrafficState.Running(2), MachineLive = new(10, 10),
            Sources = new Dictionary<SourceKind, global::AgentSpeed.Core.Traffic.SourceTraffic>
            {
                [SourceKind.Codex] = new(SourceKind.Codex, default, default, new(3000, 1000), new(1000, 0)),
                [SourceKind.Gemini] = new(SourceKind.Gemini, default, default, null, null),
            }
        };
        TrafficReadout Of(global::AgentSpeed.Core.Traffic.TrafficSnapshot s, SourceKind k, bool tools = true) => SpeedTrafficReadout.For(s, k, tools, false);
        check("Traffic off reads as off", Of(global::AgentSpeed.Core.Traffic.TrafficSnapshot.Off, SourceKind.Codex).State == TrafficReadoutState.Off);
        check("A missing helper reads as unavailable", Of(running with { ProcessState = global::AgentSpeed.Core.Traffic.ProcessTrafficState.Unavailable(global::AgentSpeed.Core.Traffic.TrafficUnavailableReason.HelperMissing) }, SourceKind.Codex).State == TrafficReadoutState.Unavailable);
        check("No sample pair yet reads as waiting", Of(running, SourceKind.Gemini).State == TrafficReadoutState.Waiting
            && Of(running with { ProcessState = global::AgentSpeed.Core.Traffic.ProcessTrafficState.Starting }, SourceKind.Kimi).State == TrafficReadoutState.Waiting);
        check("A sampled source without traffic is a measured zero", Of(running, SourceKind.Kimi) is { State: TrafficReadoutState.Measured } zero && zero.Text.Contains('0'));
        check("Include tools picks the rate", Of(running, SourceKind.Codex).Text != Of(running, SourceKind.Codex, tools: false).Text);
        check("Bits change the unit", SpeedTrafficReadout.For(running, SourceKind.Codex, true, true).Text != Of(running, SourceKind.Codex).Text);
    }

    private static void Wait(Func<bool> done)
    {
        var until = DateTime.UtcNow.AddSeconds(20);
        while (!done())
        {
            if (DateTime.UtcNow > until) throw new TimeoutException("Parity: timed out waiting for the reading");
            Thread.Sleep(100);
        }
    }
}
