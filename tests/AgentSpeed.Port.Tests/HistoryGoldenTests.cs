using System.Text.Json;
using System.Text.Json.Nodes;
using AgentSpeed.Core.History;
using AgentSpeed.Core.Monitoring;

namespace AgentSpeed.Core.Tests;

// The daily history of the fixtures of the sources DeckIsland reads, against agent-speed's history-expected.json (METRICS 8, 9.7).
public sealed class HistoryGoldenTests : IDisposable
{
    private readonly string _temp = Path.Combine(Path.GetTempPath(), "history-golden-" + Guid.NewGuid().ToString("N"));

    public void Dispose() { try { Directory.Delete(_temp, true); } catch (IOException) { } }

    private static readonly SourceKind[] Targets = [SourceKind.Codex, SourceKind.ClaudeCode, SourceKind.ClaudeDesktop, SourceKind.Gemini, SourceKind.Antigravity, SourceKind.OpenCode];

    private static void Copy(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from)) File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        foreach (var dir in Directory.GetDirectories(from)) Copy(dir, Path.Combine(to, Path.GetFileName(dir)));
    }

    [Fact]
    public void HistoryOfTheDeckIslandSourcesMatchesTheExpectation()
    {
        var copy = Path.Combine(_temp, "fixtures");
        Copy(FixtureLocator.FixturesDirectory, copy);
        foreach (var entry in ParserFixtureTests.Expected.GetProperty("mtimes").EnumerateObject())
        {
            var path = Path.Combine(copy, entry.Name.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(path)) File.SetLastWriteTimeUtc(path, DateTime.UnixEpoch.AddMilliseconds(entry.Value.GetInt64()));
        }

        IReadOnlyList<string> Roots(PortFamily family) => family switch
        {
            PortFamily.Codex => [Path.Combine(copy, "codex", "sessions")],
            PortFamily.Claude => [Path.Combine(copy, "claude", "projects")],
            PortFamily.Gemini => [Path.Combine(copy, "gemini", "tmp")],
            PortFamily.Antigravity => [.. Antigravity.AntigravityPaths.DefaultStores(Path.Combine(copy, "antigravity"))],
            PortFamily.OpenCode => [Path.Combine(copy, "opencode")],
            _ => [],
        };
        var configuration = new MonitorConfiguration(new HashSet<SourceKind>(Targets), Roots);
        var document = JsonNode.Parse(File.ReadAllText(Path.Combine(FixtureLocator.FixturesDirectory, "history-expected.json")))!;
        var prices = document["prices"]!;
        var tables = prices["tables"]!.AsArray().Select(t => Pricing.PriceTable.Load(File.ReadAllBytes(FixtureLocator.PathOf(t!.GetValue<string>()))).Table!).ToList();
        var bindings = prices["bindings"]!.AsObject().ToDictionary(b => b.Key, b => b.Value!.GetValue<int>());
        using var store = HistoryStore.Open(Path.Combine(_temp, "history.sqlite"));
        var analyzer = new HistoryAnalyzer(store, new HistoryOptions(), new Pricing.PriceBook(tables, bindings));

        var report = analyzer.Run(SourceLocations.Resolve(configuration), configuration.EnabledSources, TimeZoneInfo.Utc, CancellationToken.None);

        // Codex is left out of the exact comparison: its expected rows also count the Codex homes of the OpenClaw fixture, which is not ported.
        string[] names = ["claudeCode", "claudeDesktop", "gemini", "antigravity", "opencode"];
        var expected = document["days"]!.AsArray().Where(d => names.Contains(d!["source"]!.GetValue<string>()))
            .Select(d => Row(d!["date"]!.GetValue<string>(), d["source"]!.GetValue<string>(), d["requests"]!.GetValue<long>(), d["input"]!.GetValue<long>(),
                d["cachedInput"]!.GetValue<long>(), d["cacheWriteInput"]!.GetValue<long>(), d["output"]!.GetValue<long>(), d["reasoning"]!.GetValue<long>(),
                d["measuredOutput"]!.GetValue<long>(), d["measuredMs"]!.GetValue<long>(), d["unfinalized"]!.GetValue<long>(), d["agents"]!.GetValue<int>(),
                d["costMicroUsd"]!.GetValue<long>(), d["unpricedRequests"]!.GetValue<long>())).ToList();
        Assert.Contains(analyzer.Days(), d => d.Source == SourceKind.Codex && d.Totals.Requests > 0);
        var actual = analyzer.Days().Where(d => Targets.Contains(d.Source) && d.Source != SourceKind.Codex).Select(d => Row(d.Day, History.SourceNames.Of(d.Source), d.Totals.Requests, d.Totals.Input,
            d.Totals.CachedInput, d.Totals.CacheWriteInput, d.Totals.Output, d.Totals.Reasoning, d.MeasuredOutput, d.MeasuredMs, d.Unfinalized, d.Agents,
            d.Cost?.CostMicroUsd ?? 0, d.Cost?.UnpricedRequests ?? 0)).ToList();
        Assert.Equal(string.Join("\n", expected.OrderBy(x => x, StringComparer.Ordinal)), string.Join("\n", actual.OrderBy(x => x, StringComparer.Ordinal)));
        Assert.False(report.Cancelled, $"discovered {report.FilesDiscovered} planned {report.FilesPlanned} analyzed {report.FilesAnalyzed} unreadable {report.FilesUnreadable}");
    }

    private static string Row(string day, string source, params long[] values) => day + " " + source + " " + string.Join(',', values);
}

