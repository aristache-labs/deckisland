using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using AgentSpeed.Core.Parsing;
using AgentSpeed.Core.Work;

namespace AgentSpeed.Core.Tests;

/// <summary>Work signals (METRICS 6.10) against <c>spec/fixtures/work-signal-cases.json</c>.</summary>
public sealed class WorkSignalCaseTests
{
    private static readonly Lazy<JsonElement> Document = new(() =>
        JsonDocument.Parse(File.ReadAllBytes(FixtureLocator.PathOf("work-signal-cases.json"))).RootElement);

    public static TheoryData<int> DigestIndexes() => Indexes("digests");

    public static TheoryData<string> SignalNames() => Names("signals");

    public static TheoryData<string> FileNames() => Names("files");

    [Theory]
    [MemberData(nameof(DigestIndexes))]
    public void DigestMatches(int index)
    {
        var item = Document.Value.GetProperty("digests")[index];
        var input = item.GetProperty("input");
        var stored = input.ValueKind == JsonValueKind.String ? Encoding.UTF8.GetBytes(input.GetString()!) : Compact(input);
        Assert.Equal(item.GetProperty("expect").GetString(), ActionDigest.Hex(ActionDigest.Of(stored)));
    }



    [Fact]
    public void ToolLinesKeepTheirResponsesAndAnUndecodableEscapeNeverFailsTheLine()
    {
        var call = CodexLines.Envelope(CodexLines.T0, "response_item",
            """{"type":"custom_tool_call","call_id":"c1","name":"exec","input":"bad \ud800 escape"}""");
        var output = CodexLines.Envelope(CodexLines.T0 + 10, "response_item",
            """{"type":"custom_tool_call_output","call_id":"c1","output":"{\"exit_code\":1,\"note\":\"\ud800\"}"}""");
        Assert.Equal(LineStatus.Valid, CodexLineReader.Read(Encoding.UTF8.GetBytes(call)).Status);
        Assert.Equal("exec", CodexLineReader.Read(Encoding.UTF8.GetBytes(call)).Tools.Calls![0].Tool);
        Assert.Equal(LineStatus.Valid, CodexLineReader.Read(Encoding.UTF8.GetBytes(output)).Status);
        Assert.Null(CodexLineReader.Read(Encoding.UTF8.GetBytes(output)).Tools.Outcomes![0].Failed);
    }

    /// <summary>The compact JSON text the fixture's lines stand for (as <c>json.dumps(..., ensure_ascii=False)</c> writes it).</summary>
    private static byte[] Compact(JsonElement element)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer, new JsonWriterOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            element.WriteTo(writer);
        }

        return buffer.ToArray();
    }

    private static int? OptionalInt(JsonElement element, string name) =>
        element.GetProperty(name).ValueKind == JsonValueKind.Null ? null : element.GetProperty(name).GetInt32();

    private static TheoryData<int> Indexes(string group)
    {
        var data = new TheoryData<int>();
        for (var i = 0; i < Document.Value.GetProperty(group).GetArrayLength(); i++)
        {
            data.Add(i);
        }

        return data;
    }

    private static TheoryData<string> Names(string group)
    {
        var data = new TheoryData<string>();
        foreach (var item in Document.Value.GetProperty(group).EnumerateArray())
        {
            data.Add(item.GetProperty("name").GetString()!);
        }

        return data;
    }

    private static JsonElement Case(string group, string name) =>
        Document.Value.GetProperty(group).EnumerateArray().Single(c => c.GetProperty("name").GetString() == name);
}
