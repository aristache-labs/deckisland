using DeckIsland.Core.AgentSpeed;

internal static class AgentSpeedTests
{
    private const long T0 = 1_800_000_000_000;

    private static string Iso(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms).ToString("o");

    private static string ClaudeLine(string type, long ms, string extra = "") => $$"""{"type":"{{type}}","timestamp":"{{Iso(ms)}}"{{extra}}}""";

    private static string Assistant(long ms, string id, int output, string? stop, string content = "[]") =>
        ClaudeLine("assistant", ms, ",\"message\":{\"id\":\"" + id + "\",\"model\":\"claude-x\",\"stop_reason\":" + (stop is null ? "null" : "\"" + stop + "\"")
            + ",\"content\":" + content + ",\"usage\":{\"input_tokens\":10,\"cache_read_input_tokens\":90,\"cache_creation_input_tokens\":0,\"output_tokens\":" + output + "}}");

    private static string CodexLine(long ms, string type, string payload) =>
        "{\"timestamp\":\"" + Iso(ms) + "\",\"type\":\"" + type + "\",\"payload\":" + payload + "}";

    internal static void Run(Action<string, bool> check)
    {
        // Performance score: every component at its reference value is 1000; components without samples are left out.
        var sample = Enumerable.Range(0, 3).Select(i => new SpeedResponse("p" + i, SpeedSources.ClaudeCode, "a", "m", T0 + i * 20_000, T0 + i * 20_000 + 2000, 100, 95, 0, 0, 100, true) { FirstMs = T0 + i * 20_000 + 500 }).ToList();
        var perf = SpeedPerfMath.Evaluate(SpeedSources.ClaudeCode, false, sample, [], T0 + 60_000);
        check("Throughput and cache give a score, absent parts are left out", perf.Score is { } sc && sc > 0 && perf.Part(PerfPart.N).Reason == PerfAbsence.FewSamples && perf.Part(PerfPart.R).Reason == PerfAbsence.FewSamples);
        check("Fewer than three timed requests give no score", SpeedPerfMath.Evaluate(SpeedSources.Codex, false, sample.Take(2).ToList(), [], T0 + 60_000).Score is null);
        var tools = new SpeedActions();
        foreach (var i in new[] { 1, 2, 3 }) { tools.Call("t" + i, T0 + i * 1000); tools.Result("t" + i, T0 + i * 1000 + 400, i == 3 ? true : false); }
        var withTools = SpeedPerfMath.Evaluate(SpeedSources.ClaudeCode, true, sample, tools.Copy(), T0 + 60_000);
        check("Tool calls give pace, time and success; idle with a score is resting", withTools.Part(PerfPart.S).Measure is { } ok && Math.Abs(ok - 2.0 / 3) < 1e-9 && withTools.Form == PerfForm.Resting);
        tools.Result("t1", T0 + 99_999, true);
        check("Only a call's first result counts", tools.Copy()[0].ResultMs == T0 + 1400 && tools.Copy()[0].Failed == false);

        // Effort and tool actions from the logs.
        var effortEngine = new SpeedEngine();
        var effortFile = new ClaudeSpeedFile(effortEngine, "e");
        effortFile.Feed(ClaudeLine("api-request", T0));
        effortFile.Feed(ClaudeLine("assistant", T0 + 3000, ",\"effort\":\"high\",\"message\":{\"id\":\"m9\",\"model\":\"claude-x\",\"stop_reason\":\"tool_use\",\"content\":[{\"type\":\"tool_use\",\"id\":\"tu1\",\"name\":\"Bash\"}],\"usage\":{\"input_tokens\":1,\"output_tokens\":50}}"));
        effortFile.Feed(ClaudeLine("user", T0 + 4000, ",\"message\":{\"content\":[{\"type\":\"tool_result\",\"tool_use_id\":\"tu1\",\"is_error\":true}]}"));
        var effortSnap = effortEngine.Snapshot(T0 + 5000, T0 - 1000);
        check("Claude effort comes from the assistant line", effortSnap.Rows.Count == 1 && effortSnap.Rows[0].Effort == "high");

        // Claude: a finished 10 s response of 1000 tokens is 100 tok/s while it overlaps the 3 s window.
        var engine = new SpeedEngine();
        var file = new ClaudeSpeedFile(engine, "a");
        file.Feed(ClaudeLine("api-request", T0));
        file.Feed(Assistant(T0 + 10_000, "m1", 1000, "end_turn"));
        var snap = engine.Snapshot(T0 + 10_500, T0 - 1000);
        check("Claude measured response gives its output over its duration", Math.Abs(snap.Live - 100 * 2.5 / 3) < 0.5);
        check("Claude input counts cache reads", snap.Today.Input == 100 && snap.Today.Output == 1000 && snap.Today.Requests == 1);
        check("An idle agent is not counted as generating", snap.Generating == 0 && snap.InTools == 0);

        // Repeated lines of one message merge with max and do not double count.
        file = new ClaudeSpeedFile(engine = new SpeedEngine(), "a");
        file.Feed(ClaudeLine("api-request", T0));
        file.Feed(Assistant(T0 + 4_000, "m1", 100, null));
        file.Feed(Assistant(T0 + 8_000, "m1", 800, "end_turn"));
        snap = engine.Snapshot(T0 + 9_000, T0 - 1000);
        check("A repeated message merges to its largest output", snap.Today.Requests == 1 && snap.Today.Output == 800);

        // tool_use puts the agent in tools; a request in flight is generating with an estimate from earlier responses.
        file = new ClaudeSpeedFile(engine = new SpeedEngine(), "a");
        file.Feed(ClaudeLine("api-request", T0));
        file.Feed(Assistant(T0 + 10_000, "m1", 1000, "tool_use"));
        check("tool_use sets the tools phase", engine.Snapshot(T0 + 11_000, T0 - 1000).InTools == 1);
        file.Feed(ClaudeLine("api-request", T0 + 12_000));
        snap = engine.Snapshot(T0 + 16_000, T0 - 1000);
        check("A request in flight is generating", snap.Generating == 1);
        check("An in-flight agent is estimated from its last responses", snap.Live > 90 && snap.Live < 110 && snap.EstimatedShare > 0.99);

        // An interrupted request ends the turn.
        file.Feed(ClaudeLine("user", T0 + 15_000, """,\"message":{"content":"[Request interrupted by user]"}""".Replace("\\\"", "\"")));
        check("An interrupted request leaves generating", engine.Snapshot(T0 + 15_500, T0 - 1000).Generating == 0);

        // A key first seen in another file is ignored.
        var other = new ClaudeSpeedFile(engine, "b");
        other.Feed(ClaudeLine("api-request", T0 + 20_000));
        other.Feed(Assistant(T0 + 21_000, "m1", 5000, "end_turn"));
        check("A message copied into another file is not counted twice", engine.Snapshot(T0 + 22_000, T0 - 1000).Today.Output == 1000);

        // Claude Desktop is told apart by its entrypoint.
        file = new ClaudeSpeedFile(engine = new SpeedEngine(), "d");
        file.Feed(ClaudeLine("api-request", T0, ",\"entrypoint\":\"claude-desktop\""));
        file.Feed(Assistant(T0 + 5_000, "d1", 500, "end_turn"));
        check("claude-desktop entrypoint selects the Desktop source", engine.Snapshot(T0 + 6_000, T0 - 1000).TodayBySource.ContainsKey(SpeedSources.ClaudeDesktop));

        // Codex: modern usage record after an output line.
        var codex = new CodexSpeedFile(engine = new SpeedEngine(), "c");
        codex.Feed(CodexLine(T0, "event_msg", "{\"type\":\"task_started\"}"));
        codex.Feed(CodexLine(T0 + 2_000, "response_item", "{\"type\":\"reasoning\"}"));
        codex.Feed(CodexLine(T0 + 10_000, "token_usage_record", "{\"response_id\":\"r1\",\"usage\":{\"input_tokens\":100,\"cached_input_tokens\":50,\"output_tokens\":500}}"));
        snap = engine.Snapshot(T0 + 10_500, T0 - 1000);
        check("Codex usage record is a measured response", snap.Today.Output == 500 && snap.TodayBySource.ContainsKey(SpeedSources.Codex));
        check("Codex between requests is in tools", snap.InTools == 1);
        codex.Feed(CodexLine(T0 + 10_100, "token_usage_record", "{\"response_id\":\"r1\",\"usage\":{\"output_tokens\":500}}"));
        check("A repeated Codex response id is not counted twice", engine.Snapshot(T0 + 11_000, T0 - 1000).Today.Requests == 1);

        // Responses without a start time count in totals but never in speed.
        file = new ClaudeSpeedFile(engine = new SpeedEngine(), "n");
        file.Feed(Assistant(T0, "x", 300, "end_turn"));
        snap = engine.Snapshot(T0 + 100, T0 - 1000);
        check("A response without a start counts in totals but not in speed", snap.Today.Output == 300 && snap.Live == 0);

        // Cost rate and its known share.
        engine = new SpeedEngine(r => r.Model == "claude-x" ? r.Output * 0.00001m : null);
        file = new ClaudeSpeedFile(engine, "p");
        file.Feed(ClaudeLine("api-request", T0));
        file.Feed(Assistant(T0 + 10_000, "p1", 1000, "end_turn"));
        snap = engine.Snapshot(T0 + 10_500, T0 - 1000);
        check("Cost per second follows the same window as tokens", Math.Abs(snap.CostPerSecondUsd - snap.Live * 0.00001) < 1e-6 && snap.CostKnownShare > 0.995);
        engine = new SpeedEngine(_ => null);
        file = new ClaudeSpeedFile(engine, "q");
        file.Feed(ClaudeLine("api-request", T0));
        file.Feed(Assistant(T0 + 10_000, "q1", 1000, "end_turn"));
        check("An unpriced model lowers the known share", engine.Snapshot(T0 + 10_500, T0 - 1000).CostKnownShare < 0.995);

        // Buckets are one second of tokens per second, oldest first.
        file = new ClaudeSpeedFile(engine = new SpeedEngine(), "b");
        file.Feed(ClaudeLine("api-request", T0));
        file.Feed(Assistant(T0 + 10_000, "b1", 1000, "end_turn"));
        snap = engine.Snapshot(T0 + 20_000, T0 - 1000);
        check("There are 300 buckets", snap.Buckets.Count == 300);
        check("A bucket inside the response holds its speed", Math.Abs(snap.Buckets[299 - 15].Measured - 100) < 1);
        check("A bucket outside the response is empty", snap.Buckets[299].Measured == 0);

        var peakEngine = new SpeedEngine();
        var peakResponse = new SpeedResponse("peak", SpeedSources.Codex, "agent", "model",
            T0, T0 + 3000, 0, 0, 0, 0, 1083, true);
        peakEngine.Upsert(peakResponse);
        var peak = peakEngine.Snapshot(T0 + 3600000, T0);
        check("Today's peak includes a measured burst from before the dashboard opened",
            peak.Live == 0 && peak.TodayPeak == 361 && peak.TodayPeakAtMs == T0 + 3000);
        peakEngine.Upsert(peakResponse with { Output = 600 });
        check("Replacing a measured response recalculates the day's peak",
            peakEngine.Snapshot(T0 + 3600000, T0).TodayPeak == 200);

        Heat(check);
    }

    private static void Heat(Action<string, bool> check)
    {
        check("Heat of zero is zero and the redline is one", SpeedHeat.Heat(0, 2000) == 0 && SpeedHeat.Heat(2000, 2000) == 1 && SpeedHeat.Heat(5000, 2000) == 1);
        check("Overdrive starts beyond the redline", SpeedHeat.Overdrive(2000, 2000) == 0 && SpeedHeat.Overdrive(3000, 2000) == 0.5);
        check("The title ladder spans OFF DUTY to 10X DEV", SpeedHeat.Title(0.1, 2000) == "OFF DUTY" && SpeedHeat.Title(0.5, 2000) == "INTERN" && SpeedHeat.Title(2000, 2000) == "10X DEV" && SpeedHeat.Title(1400, 2000) == "LEGEND");
        check("Tier thresholds scale with the redline", SpeedHeat.RawTier(0.2, 400) == SpeedTier.Idle && SpeedHeat.RawTier(1, 400) == SpeedTier.Cruise && SpeedHeat.RawTier(60, 400) == SpeedTier.Boost && SpeedHeat.RawTier(150, 400) == SpeedTier.Overdrive && SpeedHeat.RawTier(300, 400) == SpeedTier.Redline);
        check("The redline is clamped and stepped", SpeedHeat.ClampRedline(10) == 50 && SpeedHeat.ClampRedline(99999) == 2000 && SpeedHeat.ClampRedline(430) == 450);

        var tracker = new SpeedTierTracker();
        tracker.Update(100, 400, 0);
        check("A tier must hold before it takes effect", tracker.Tier == SpeedTier.Idle);
        tracker.Update(100, 400, 900);
        check("A tier takes effect after the hold", tracker.Tier == SpeedTier.Boost);
        tracker.Update(58, 400, 1000);
        tracker.Update(58, 400, 2000);
        check("A tier is kept down to 90 % of its threshold", tracker.Tier == SpeedTier.Boost);
        tracker.Update(40, 400, 3000);
        tracker.Update(40, 400, 3900);
        check("A tier is left below 90 % of its threshold", tracker.Tier == SpeedTier.Cruise);

        var peak = new SpeedPeakDetector();
        check("A speed under 20 tok/s is no peak", !peak.Update(10, 0));
        check("A first speed of 50 tok/s is a peak", peak.Update(50, 1000));
        check("A new peak within the cooldown is ignored", !peak.Update(80, 5000));
        check("A new peak after the cooldown fires", peak.Update(90, 70_000));
    }
}
