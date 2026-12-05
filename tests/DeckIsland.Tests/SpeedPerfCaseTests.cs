using System.Text.Json;
using DeckIsland.Core.AgentSpeed;

// The live performance score against agent-speed's own cases (METRICS 6.9, spec/fixtures/perf-score-cases.json): the agents of the
// Claude and Codex sources, whose responses carry first-content times and tool calls.
internal static class SpeedPerfCaseTests
{
    private static string? Locate()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var path = Path.Combine(dir.FullName, "tests", "AgentSpeed.Port.Tests", "spec", "fixtures", "perf-score-cases.json");
            if (File.Exists(path)) return path;
        }
        return null;
    }

    private static string Id(string source) => source switch { "claudeCode" => SpeedSources.ClaudeCode, "claudeDesktop" => SpeedSources.ClaudeDesktop, _ => source };

    internal static void Run(Action<string, bool> check)
    {
        var path = Locate();
        if (path is null) { check("perf-score-cases.json is found", false); return; }
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        foreach (var testCase in document.RootElement.GetProperty("agents").EnumerateArray())
        {
            var name = testCase.GetProperty("name").GetString();
            var agents = testCase.GetProperty("agents").EnumerateArray().ToDictionary(a => a.GetProperty("id").GetString()!, a => a);
            var responses = testCase.GetProperty("responses").EnumerateArray().Select(r => new SpeedResponse(r.GetProperty("key").GetString()!, Id(r.GetProperty("source").GetString()!),
                r.GetProperty("agentId").GetString()!, r.GetProperty("model").GetString() ?? "", r.TryGetProperty("startMs", out var st) && st.ValueKind == JsonValueKind.Number ? st.GetInt64() : null,
                r.GetProperty("endMs").GetInt64(), r.GetProperty("input").GetInt64(), r.GetProperty("cachedInput").GetInt64(), 0, 0, r.GetProperty("output").GetInt64(), r.GetProperty("final").GetBoolean())
            { FirstMs = r.TryGetProperty("firstMs", out var fm) && fm.ValueKind == JsonValueKind.Number ? fm.GetInt64() : null, Reasoning = r.TryGetProperty("reasoning", out var re) ? re.GetInt64() : 0 }).ToList();
            foreach (var query in testCase.GetProperty("queries").EnumerateArray())
            {
                var now = query.GetProperty("nowMs").GetInt64();
                foreach (var expected in query.GetProperty("expect").EnumerateObject())
                {
                    var agent = agents[expected.Name];
                    var source = Id(agent.GetProperty("source").GetString()!);
                    // DeepSeek Harness and Hermes Agent are sources DeckIsland does not read.
                    if (source is "deepseek" or "hermes") continue;
                    var actions = new List<SpeedAction>();
                    if (testCase.GetProperty("actions").TryGetProperty(expected.Name, out var list))
                        foreach (var a in list.EnumerateArray())
                            actions.Add(new SpeedAction("c" + actions.Count, a.GetProperty("callMs").GetInt64(), a.GetProperty("resultMs").ValueKind == JsonValueKind.Number ? a.GetProperty("resultMs").GetInt64() : null,
                                a.GetProperty("failed").ValueKind == JsonValueKind.Null ? null : a.GetProperty("failed").GetBoolean()));
                    var idle = agent.GetProperty("phase").GetString() == "idle" || now - agent.GetProperty("lastLineMs").GetInt64() > 300_000;
                    var sample = SpeedPerfMath.Sample(responses.Where(r => r.AgentKey == expected.Name), now);
                    var perf = SpeedPerfMath.Evaluate(source, idle, sample, actions, now);
                    var e = expected.Value;
                    var form = e.GetProperty("form").GetString();
                    check($"{name}: {expected.Name} form", form == (perf.Form == PerfForm.None ? "none" : perf.Form == PerfForm.Live ? "live" : "resting"));
                    if (e.GetProperty("score").ValueKind == JsonValueKind.Number)
                        check($"{name}: {expected.Name} score", perf.Score is { } sc && Math.Abs(sc - e.GetProperty("score").GetDouble()) < 1e-6);
                    else check($"{name}: {expected.Name} has no score", perf.Score is null);
                    check($"{name}: {expected.Name} n, tools, active", perf.N == e.GetProperty("n").GetInt32() && perf.Tools == e.GetProperty("tools").GetInt32() && perf.ActiveMs == e.GetProperty("activeMs").GetInt64());
                    foreach (var c in e.GetProperty("components").EnumerateArray())
                    {
                        var part = (PerfPart)"TLNRHUS".IndexOf(c.GetProperty("id").GetString()![0]);
                        var got = perf.Part(part);
                        var reason = c.GetProperty("reason").GetString();
                        check($"{name}: {expected.Name} {part} presence and reason", got.Present == c.GetProperty("present").GetBoolean()
                            && (got.Present || (reason == "notRecorded" ? PerfAbsence.NotRecorded : PerfAbsence.FewSamples) == got.Reason) && got.Samples == c.GetProperty("samples").GetInt32());
                        if (got.Present) check($"{name}: {expected.Name} {part} measure", Math.Abs(got.Measure!.Value - c.GetProperty("measure").GetDouble()) < 1e-6);
                    }
                }
            }
        }
    }
}
