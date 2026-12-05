using System.Text;
using System.Text.Json;
using AgentSpeed.Core.History;
using AgentSpeed.Core.Engine;
using AgentSpeed.Core.IO.Sqlite;
using AgentSpeed.Core.Monitoring;
using AgentSpeed.Core.OpenCode;
using AgentSpeed.Core.Parsing;

namespace AgentSpeed.Core.Tests;

public sealed class ExecutionModeTests
{
    public static IEnumerable<object[]> NormalizationCases() => Cases("normalization");
    public static IEnumerable<object[]> AttributionCases() => Cases("attribution");
    public static IEnumerable<object[]> SpeedCases() => Cases("speed");
    public static IEnumerable<object[]> CurrentCases() => Cases("current");
    public static IEnumerable<object[]> LedgerCases() => Cases("ledger");
    public static IEnumerable<object[]> AntigravityEffortCases() => Cases("antigravityEffort");
    private static IEnumerable<object[]> Cases(string group)
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(FixtureLocator.PathOf("execution-mode-cases.json")));
        return document.RootElement.GetProperty(group).EnumerateArray()
            .Select(c => new object[] { (c.TryGetProperty("id", out var id) ? id : c.GetProperty("value")).GetString()!, c.Clone() }).ToArray();
    }

    [Theory]
    [MemberData(nameof(NormalizationCases))]
    public void SharedNormalization(string id, JsonElement data)
    {
        var raw = String(data, "rawValue");
        var evidence = Enum.Parse<ExecutionModeEvidence>(String(data, "evidence")!, true);
        var scope = Enum.Parse<ExecutionModeScope>(String(data, "scope")!, true);
        var provider = String(data, "provider");
        var modes = String(data, "adapter") switch
        {
            "claudeSpeed" => ExecutionModeNative.ClaudeSpeed(raw),
            "kimiModel" => ExecutionModeNative.KimiModel(raw),
            "routing" => ExecutionModeNative.Routing(raw),
            "workflow" => ExecutionModeNative.Workflow(raw),
            "effort" => ExecutionModes.Of(ExecutionModeNative.Effort(raw, evidence, scope)),
            "zcodeModel" => ExecutionModeNative.ZCodeModel(raw),
            "zcodeProvider" => ExecutionModeNative.ZCodeProvider(raw),
            "droidModel" => ExecutionModeNative.DroidModel(raw),
            "ompTier" => ExecutionModeNative.OmpTier(raw, provider, evidence, scope),
            "hermesEffort" => ExecutionModeNative.HermesEffort(raw, evidence, scope),
            "hermesServiceTier" => ExecutionModeNative.HermesServiceTier(raw, evidence, scope),
            _ when provider == "google" => ExecutionModeNative.GoogleTier(raw, evidence, scope),
            _ => ExecutionModeNative.OpenAiTier(raw, evidence, scope, provider),
        };
        var expected = data.GetProperty("expected");
        if (expected.ValueKind == JsonValueKind.Null) Assert.Empty(modes.Facts);
        else Assert.Equal(Fact(expected), Assert.Single(modes.Facts));
        Assert.False(string.IsNullOrEmpty(id));
    }

    [Theory]
    [MemberData(nameof(AttributionCases))]
    public void SharedAttribution(string id, JsonElement data)
    {
        var modes = new ExecutionModes(data.GetProperty("facts").EnumerateArray().Select(Fact));
        var value = modes.Attribute(Enum.Parse<ExecutionModeKind>(String(data, "kind")!, true));
        var expected = data.GetProperty("expected");
        Assert.Equal((String(expected, "mode"), String(expected, "evidence"), String(expected, "provider")),
            (value.Mode, value.Evidence, value.Provider));
        Assert.False(string.IsNullOrEmpty(id));
    }

    [Theory]
    [MemberData(nameof(SpeedCases))]
    public void SharedSpeed(string id, JsonElement data)
    {
        var modes = new ExecutionModes(data.GetProperty("facts").EnumerateArray().Select(Fact));
        var value = modes.Attribute(ExecutionModeKind.Speed);
        var expected = data.GetProperty("expected");
        Assert.Equal((String(expected, "mode"), String(expected, "evidence"), String(expected, "provider")),
            (value.Mode, value.Evidence, value.Provider));
        Assert.Equal(value.IsKnown ? value : null, EffortAndSpeed.Speed(modes));
        Assert.False(string.IsNullOrEmpty(id));
    }

    [Theory]
    [MemberData(nameof(CurrentCases))]
    public void SharedCurrentValue(string id, JsonElement data)
    {
        ExecutionModes Layer(string name) => new(data.TryGetProperty(name, out var facts) ? facts.EnumerateArray().Select(Fact) : []);
        var value = ExecutionModes.Current(Enum.Parse<ExecutionModeKind>(String(data, "kind")!, true), Layer("facts"), Layer("session"), Layer("configured"));
        var expected = data.GetProperty("expected");
        Assert.Equal((String(expected, "mode"), String(expected, "evidence"), String(expected, "provider")), (value.Mode, value.Evidence, value.Provider));
        Assert.False(string.IsNullOrEmpty(id));
    }

    [Theory]
    [MemberData(nameof(LedgerCases))]
    public void SharedLedgerEffort(string id, JsonElement data)
    {
        static ExecutionModeAttribution Value(JsonElement item) =>
            new(ExecutionModeKind.Effort, String(item, "mode")!, String(item, "evidence")!, String(item, "provider"));
        var value = ExecutionModes.LedgerEffort(Value(data.GetProperty("response")), Value(data.GetProperty("current")));
        Assert.Equal(Value(data.GetProperty("expected")), value);

        // The frozen facts say the same, so a report's effort row follows this rule.
        var response = data.GetProperty("response");
        var facts = String(response, "mode") == "unknown" ? ExecutionModes.Empty : ExecutionModes.Of(new(ExecutionModeKind.Effort, String(response, "mode")!,
            String(response, "mode")!, Enum.Parse<ExecutionModeEvidence>(String(response, "evidence")!, true), Scope: ExecutionModeScope.Request));
        Assert.Equal(value, facts.WithLedgerEffort(Value(data.GetProperty("current"))).Attribute(ExecutionModeKind.Effort));
        Assert.False(string.IsNullOrEmpty(id));
    }

    private static ExecutionModeFact Fact(JsonElement item) => new(Enum.Parse<ExecutionModeKind>(String(item, "kind")!, true),
        String(item, "value")!, String(item, "rawValue")!, Enum.Parse<ExecutionModeEvidence>(String(item, "evidence")!, true),
        String(item, "provider"), Enum.Parse<ExecutionModeScope>(String(item, "scope")!, true));

    private static string? String(JsonElement item, string name) => item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
}
