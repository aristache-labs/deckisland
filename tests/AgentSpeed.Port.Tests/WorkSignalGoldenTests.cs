using System.Globalization;
using System.Text.Json;
using AgentSpeed.Core.Monitoring;

namespace AgentSpeed.Core.Tests;

// The work signals (METRICS 6.10) against agent-speed's own cases: looping, repeating, novelty, failed and recovered.
public sealed class WorkSignalGoldenTests
{
    [Fact]
    public void SignalsMatchTheCases()
    {
        using var document = JsonDocument.Parse(File.ReadAllBytes(FixtureLocator.PathOf("work-signal-cases.json")));
        var cases = document.RootElement.GetProperty("signals").EnumerateArray().ToList();
        Assert.NotEmpty(cases);
        foreach (var c in cases)
        {
            var actions = c.GetProperty("actions").EnumerateArray().Select(a => new PortAction(a.GetProperty("at").GetInt64(),
                a.TryGetProperty("result", out var r) && r.ValueKind == JsonValueKind.Number ? r.GetInt64() : null,
                a.TryGetProperty("failed", out var f) && f.ValueKind != JsonValueKind.Null ? f.GetBoolean() : null)
            {
                Tool = a.GetProperty("tool").GetString()!, Digest = ulong.Parse(a.GetProperty("digest").GetString()!, NumberStyles.HexNumber, CultureInfo.InvariantCulture),
                Seeded = a.TryGetProperty("seeded", out var s) && s.GetBoolean()
            });
            var got = PortWork.Signals(actions, c.GetProperty("nowMs").GetInt64());
            var e = c.GetProperty("expect");
            int? Int(string name) => e.GetProperty(name).ValueKind == JsonValueKind.Null ? null : e.GetProperty(name).GetInt32();
            var name = c.GetProperty("name").GetString();
            Assert.True(Int("looping") == got.Looping && Int("repeating") == got.Repeating && Int("failed") == got.Failed && Int("recovered") == got.Recovered, name);
            if (e.GetProperty("novelty").ValueKind == JsonValueKind.Null) Assert.True(got.Novelty is null, name);
            else Assert.True(got.Novelty is { } n && Math.Abs(n - e.GetProperty("novelty").GetDouble()) < 1e-9, name);
        }
    }
}
