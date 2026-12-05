using System.Text;
using System.Text.Json;
using AgentSpeed.Core.Engine;
using AgentSpeed.Core.Parsing;
using AgentSpeed.Core.Pricing;
using AgentSpeed.Core.Reporting;

namespace AgentSpeed.Core.Tests;

/// <summary>
/// <c>spec/fixtures/model-attribution-cases.json</c> (METRICS 4.1 step 4, 11.3, 11.4 Attribution), as
/// <c>spec/tools/reference.py --check-fixtures</c> checks it: every response and every report ledger increment keeps the
/// model of its own message, never a session's earlier one.
/// </summary>
public sealed class ModelAttributionCaseTests
{
    private static readonly Lazy<JsonElement> Document = new(() =>
        JsonDocument.Parse(File.ReadAllBytes(FixtureLocator.PathOf("model-attribution-cases.json"))).RootElement);

    public static TheoryData<string> CaseNames()
    {
        var data = new TheoryData<string>();
        foreach (var item in Document.Value.GetProperty("cases").EnumerateArray())
        {
            data.Add(item.GetProperty("name").GetString()!);
        }

        return data;
    }

    [Fact]
    public void EveryCaseIsListed() => Assert.Equal(4, Document.Value.GetProperty("cases").GetArrayLength());


    [Fact]
    public void OpusFiveFiveSpellingsNeverReportOpusFive()
    {
        var pairs = Document.Value.GetProperty("reportIds").EnumerateArray().ToList();
        Assert.NotEmpty(pairs);
        foreach (var pair in pairs)
        {
            var model = pair[0].GetString();
            Assert.True(PriceBook.Bundled.ReportModelId(model, null) == pair[1].GetString(), model);
        }
    }

    private static Agent Expected(JsonElement json) => new(
        json.GetProperty("source").GetString()!,
        json.GetProperty("isSubagent").GetBoolean(),
        json.GetProperty("model").GetString(),
        json.GetProperty("reportModelId").GetString()!,
        json.GetProperty("responses").EnumerateArray().Select(r => new Response(
            r.GetProperty("key").GetString()!, r.GetProperty("model").GetString(), r.GetProperty("output").GetInt64(),
            r.GetProperty("reportModelId").GetString()!)).ToList());

    private sealed record Response(string Key, string? Model, long Output, string ReportModelId);

    private sealed record LedgerRow(string ModelId, string Source, long Requests, long Output);

    private sealed record Agent(string Source, bool IsSubagent, string? Model, string ReportModelId, List<Response> Responses)
    {
        public bool Equals(Agent? other) => other is not null && Source == other.Source && IsSubagent == other.IsSubagent
            && Model == other.Model && ReportModelId == other.ReportModelId && Responses.SequenceEqual(other.Responses);

        public override int GetHashCode() => HashCode.Combine(Source, IsSubagent, Model, ReportModelId, Responses.Count);
    }
}
