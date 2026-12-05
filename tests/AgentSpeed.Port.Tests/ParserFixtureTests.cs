using System.Text.Json;
using AgentSpeed.Core.Gemini;
using AgentSpeed.Core.IO;
using AgentSpeed.Core.Monitoring;
using AgentSpeed.Core.Parsing;

namespace AgentSpeed.Core.Tests;

public sealed class ParserFixtureTests
{
    private static readonly Lazy<JsonDocument> ExpectedDocument = new(() =>
        JsonDocument.Parse(File.ReadAllBytes(Path.Combine(FixtureLocator.FixturesDirectory, "parser-expected.json"))));


    internal static JsonElement Expected => ExpectedDocument.Value.RootElement;

    public static TheoryData<string> FileNames()
    {
        var data = new TheoryData<string>();
        foreach (var name in Expected.GetProperty("order").EnumerateArray())
        {
            data.Add(name.GetString()!);
        }

        return data;
    }



    /// <summary>
    /// The actions of METRICS 6.10 (<c>actions</c>, listed for the files that have them): tool, digest, call time, the first
    /// result's time and outcome, and the model of the response that issued the call.
    /// </summary>
    internal static void AssertActions(JsonElement expected, string label, IReadOnlyList<AgentSpeed.Core.Work.WorkAction> actions)
    {
        if (!expected.TryGetProperty("actions", out var list))
        {
            return;
        }

        Assert.True(list.GetArrayLength() == actions.Count, $"{label}: expected {list.GetArrayLength()} actions, got {actions.Count}");
        var i = 0;
        foreach (var e in list.EnumerateArray())
        {
            var a = actions[i];
            var at = $"{label} action {i++}";
            Assert.Equal(e.GetProperty("tool").GetString(), a.Tool);
            Assert.True(e.GetProperty("digest").GetString() == AgentSpeed.Core.Work.ActionDigest.Hex(a.Digest), $"{at} digest");
            Assert.True(e.GetProperty("callMs").GetInt64() == a.AtMs, $"{at} callMs: got {a.AtMs}");
            Assert.True(NullableLong(e.GetProperty("resultMs")) == a.ResultMs, $"{at} resultMs: got {a.ResultMs}");
            bool? failed = e.GetProperty("failed").ValueKind == JsonValueKind.Null ? null : e.GetProperty("failed").GetBoolean();
            Assert.True(failed == a.Failed, $"{at} failed: got {a.Failed}");
            Assert.True(e.GetProperty("model").GetString() == a.Model, $"{at} model: got {a.Model}");
        }
    }



    internal static string SourceName(SourceKind source) => source switch
    {
        SourceKind.Codex => "codex",
        SourceKind.ClaudeCode => "claudeCode",
        SourceKind.ClaudeDesktop => "claudeDesktop",
        SourceKind.DeepSeek => "deepseek",
        SourceKind.OpenCode => "opencode",
        SourceKind.Gemini => "gemini",
        SourceKind.Omp => "omp",
        SourceKind.Antigravity => "antigravity",
        SourceKind.WorkBuddy => "workbuddy",
        SourceKind.WorkBuddyAi => "workbuddyAi",
        SourceKind.Pi => "pi",
        SourceKind.OpenClaw => "openclaw",
        SourceKind.Droid => "droid",
        SourceKind.QoderCli => "qoderCli",
        SourceKind.CodeBuddyCode => "codebuddyCode",
        _ => throw new ArgumentOutOfRangeException(nameof(source)),
    };

    internal static string PhaseName(AgentPhase phase) => phase switch
    {
        AgentPhase.Generating => "generating",
        AgentPhase.Tools => "tools",
        AgentPhase.Idle => "idle",
        _ => throw new ArgumentOutOfRangeException(nameof(phase)),
    };

    /// <summary>
    /// The current <c>effort</c> and <c>speed</c> (EXECUTION-MODES, Current values) and each response's <c>responseModes</c>
    /// (Native rules); entries without these keys are not checked.
    /// </summary>
    internal static void AssertModes(JsonElement expected, string label, ExecutionModes current, IEnumerable<ParsedResponse> responses,
        ExecutionModes? session = null, ExecutionModes? configured = null)
    {
        ExecutionModeAttribution? Current(ExecutionModeKind kind) =>
            ExecutionModes.Current(kind, current, session ?? ExecutionModes.Empty, configured ?? ExecutionModes.Empty) is { IsKnown: true } known ? known : null;
        if (expected.TryGetProperty("effort", out var effort))
            Assert.True(Attribution(effort) == View(Current(ExecutionModeKind.Effort)), $"{label} effort: got {Current(ExecutionModeKind.Effort)}");
        if (expected.TryGetProperty("speed", out var speed))
            Assert.True(Attribution(speed) == View(Current(ExecutionModeKind.Speed)), $"{label} speed: got {Current(ExecutionModeKind.Speed)}");
        if (!expected.TryGetProperty("responseModes", out var byKey)) return;
        var latest = responses.GroupBy(r => r.Key).ToDictionary(g => g.Key, g => g.Last().Modes, StringComparer.Ordinal);
        Assert.Equal(byKey.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal), latest.Keys.Order(StringComparer.Ordinal));
        foreach (var item in byKey.EnumerateObject())
        {
            var modes = latest[item.Name];
            Assert.True(Attribution(item.Value.GetProperty("effort")) == View(EffortAndSpeed.Effort(modes)),
                $"{label} {item.Name} effort: got {EffortAndSpeed.Effort(modes)}");
            Assert.True(Attribution(item.Value.GetProperty("speed")) == View(EffortAndSpeed.Speed(modes)),
                $"{label} {item.Name} speed: got {EffortAndSpeed.Speed(modes)}");
        }
    }

    /// <summary>
    /// The session-current and configured facts of a fixture agent, read by the app's own readers from the homes the fixture
    /// folders play, like the reference's <c>fixture_context</c>.
    /// </summary>

    private static (string, string, string?)? Attribution(JsonElement value) => value.ValueKind == JsonValueKind.Null ? null
        : (value.GetProperty("mode").GetString()!, value.GetProperty("evidence").GetString()!,
            value.TryGetProperty("provider", out var provider) ? provider.GetString() : null);

    private static (string, string, string?)? View(ExecutionModeAttribution? value) =>
        value is { } known ? (known.Mode, known.Evidence, known.Provider) : null;

    internal static long? NullableLong(JsonElement element) =>
        element.ValueKind == JsonValueKind.Null ? null : element.GetInt64();

    /// <summary>Parses one fixture file completely, or its first <paramref name="maxLines"/> physical lines.</summary>

    /// <summary>Newline-terminated lines with their byte offsets, as the reference's <c>droid_lines</c> yields them.</summary>
    internal static IEnumerable<(long Offset, byte[] Line)> PositionedLines(byte[] content)
    {
        var start = 0;
        int newline;
        while ((newline = Array.IndexOf(content, (byte)'\n', start)) >= 0)
        {
            yield return (start, content.AsSpan(start, newline - start).ToArray());
            start = newline + 1;
        }
    }

    private static TranscriptParser FeedLines<TLine>(TranscriptParser<TLine> parser, byte[] content, IResponseSink sink, int? maxLines)
        where TLine : struct
    {
        var lines = maxLines is { } count ? PhysicalLines(content).Take(count) : Feed.SplitJsonl(content);
        foreach (var line in lines)
        {
            parser.Feed(line, sink);
        }

        return parser;
    }

    /// <summary>Newline-terminated lines, blank ones included, as the reference's <c>read_lines</c> counts them.</summary>
    private static IEnumerable<byte[]> PhysicalLines(byte[] content)
    {
        var start = 0;
        int newline;
        while ((newline = Array.IndexOf(content, (byte)'\n', start)) >= 0)
        {
            yield return content.AsSpan(start, newline - start).ToArray();
            start = newline + 1;
        }
    }


    private sealed record FileResult(TranscriptParser Parser, RecordingSink Sink);
}
