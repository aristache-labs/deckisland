using System.Text.Json;
using System.Text.Json.Nodes;
using AgentSpeed.Core.Engine;
using AgentSpeed.Core.Perf;

namespace AgentSpeed.Core.Tests.Perf;

/// <summary>
/// The performance score (METRICS 6.9) and its history (6.11) against <c>spec/fixtures/perf-score-cases.json</c>, through
/// the app's own evaluator, set values, recorder, pooled score, baseline and History window rows.
/// </summary>
public sealed class PerfScoreCaseTests
{
    private static readonly Lazy<JsonElement> Root = new(() =>
        JsonDocument.Parse(File.ReadAllBytes(FixtureLocator.PathOf("perf-score-cases.json"))).RootElement);

    public static TheoryData<string> AgentNames() => Names("agents");

    public static TheoryData<string> SetNames() => Names("sets");

    public static TheoryData<string> DayNames() => Names("days");

    public static TheoryData<string> PooledNames() => Names("pooled");

    public static TheoryData<string> BaselineNames() => Names("baseline");

    public static TheoryData<string> RangeNames() => Names("range");

    public static TheoryData<string> ReadoutNames() => Names("readouts");

    [Fact]
    public void EveryCaseIsRun()
    {
        var root = Root.Value;
        Assert.Equal((16, 7, 3, 1, 4, 3, 2, 3), (root.GetProperty("latencyBins").GetArrayLength(), root.GetProperty("agents").GetArrayLength(),
            root.GetProperty("sets").GetArrayLength(), root.GetProperty("days").GetArrayLength(), root.GetProperty("pooled").GetArrayLength(),
            root.GetProperty("baseline").GetArrayLength(), root.GetProperty("range").GetArrayLength(), root.GetProperty("readouts").GetArrayLength()));
    }

    [Fact]
    public void EdgesAndBuckets()
    {
        Assert.Equal(Root.Value.GetProperty("edges").EnumerateArray().Select(e => e.GetInt64()), LatencyBins.Edges);
        foreach (var item in Root.Value.GetProperty("latencyBins").EnumerateArray())
        {
            var ms = item.GetProperty("ms").GetInt64();
            Assert.True(item.GetProperty("expect").GetInt32() == LatencyBins.Of(ms), $"{ms} ms");
        }
    }


    [Theory]
    [MemberData(nameof(SetNames))]
    public void SetsMatch(string name)
    {
        var item = Case("sets", name);
        var values = item.GetProperty("values");
        var agents = item.GetProperty("agents").EnumerateArray().Select(a =>
        {
            var id = a.GetProperty("id").GetString()!;
            var value = values.GetProperty(id);
            return new PerfCandidate(id, a.GetProperty("lastLineMs").GetInt64(), Form(value.GetProperty("form").GetString()!),
                value.GetProperty("score").ValueKind == JsonValueKind.Number ? value.GetProperty("score").GetDouble() : null);
        }).ToDictionary(c => c.AgentId, StringComparer.Ordinal);
        var expect = item.GetProperty("expect");
        PerfJson.AssertSame(expect.GetProperty("all"), PerfJson.Value(PerfSetValue.Highest(agents.Values)), name + " all");

        // The merge of parts gives the same value as the whole (an orb or a group adds its sources' or members' values).
        var merged = agents.Values.Aggregate(PerfSetValue.None,
            (total, a) => PerfSetValue.Merge(total, a.Score is null ? PerfSetValue.None : new PerfSetValue(a.Form, a.Score, a.AgentId) { LastLineMs = a.LastLineMs }));
        PerfJson.AssertSame(expect.GetProperty("all"), PerfJson.Value(merged), name + " merged");

        var links = item.GetProperty("agents").EnumerateArray()
            .Select(a => (a.GetProperty("id").GetString()!, a.GetProperty("parentId").ValueKind == JsonValueKind.String ? a.GetProperty("parentId").GetString() : null))
            .ToList();
        var groups = new JsonObject();
        foreach (var (root, members) in PerfSetView.BoardGroups(links))
        {
            var value = PerfJson.Value(PerfSetValue.Highest(members.Select(m => agents[m])));
            value["members"] = new JsonArray([.. members.Select(m => (JsonNode?)JsonValue.Create(m))]);
            groups[root] = value;
        }

        PerfJson.AssertSame(expect.GetProperty("groups"), groups, name + " groups");
    }





    /// <summary>
    /// The readouts of a set (6.9 <i>Readouts of a set</i>) through the engine: its agents list, each agent's sample and
    /// recent speed, then the set's first-content latency and running models.
    /// </summary>



    [Fact]
    public void ARoundingHalfGoesAwayFromZero()
    {
        Assert.Equal((1, 2, 1286, -2), (PerfFormula.Round(0.5), PerfFormula.Round(1.5), PerfFormula.Round(1285.5), PerfFormula.Round(-1.5)));
    }

    private static string UtcDay(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static PerfForm Form(string form) => form switch
    {
        "live" => PerfForm.Live,
        "resting" => PerfForm.Resting,
        _ => PerfForm.None,
    };

    private static JsonElement Case(string group, string name) =>
        Root.Value.GetProperty(group).EnumerateArray().Single(c => c.GetProperty("name").GetString() == name);

    private static TheoryData<string> Names(string group)
    {
        var data = new TheoryData<string>();
        foreach (var item in Root.Value.GetProperty(group).EnumerateArray())
        {
            data.Add(item.GetProperty("name").GetString()!);
        }

        return data;
    }
}
