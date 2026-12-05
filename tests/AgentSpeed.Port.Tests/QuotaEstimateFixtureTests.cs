using System.Text.Json;
using System.Text.Json.Nodes;
using AgentSpeed.Core.Quota;
using AgentSpeed.Core.Quota.Estimate;
using AgentSpeed.Core.Remote;
using static AgentSpeed.Core.Tests.Quota.Estimate.EstimateFixture;

namespace AgentSpeed.Core.Tests.Quota.Estimate;

/// <summary>The unit cases of spec/fixtures/quota-estimate-cases.json (QUOTAS 10, REPORTING-EXTENSIONS 11).</summary>
public sealed class QuotaEstimateFixtureTests
{
    [Fact]
    public void ConstantsMatchTheReference()
    {
        var c = Root.GetProperty("constants");
        Assert.Equal(EstimateLimits.LagMs, c.GetProperty("lagMs").GetInt64());
        Assert.Equal(EstimateLimits.HiPenalty, c.GetProperty("hiPenalty").GetDouble());
        Assert.Equal(EstimateLimits.FullStep, c.GetProperty("fullStep").GetDouble());
        Assert.Equal(EstimateLimits.MinWeight, c.GetProperty("minWeight").GetDouble());
        Assert.Equal(EstimateLimits.IncrementStep, c.GetProperty("incrementStep").GetDouble());
        Assert.Equal(EstimateLimits.SegmentsPerInstance, c.GetProperty("segmentsPerInstance").GetInt32());
        Assert.Equal(EstimateLimits.InstancesPerClass, c.GetProperty("instancesPerClass").GetInt32());
        Assert.Equal(EstimateLimits.HighWidth, c.GetProperty("highWidth").GetDouble());
        Assert.Equal(EstimateLimits.PrecisionFloor, c.GetProperty("precisionFloor").GetDouble());
        Assert.Equal(EstimateLimits.SendEveryMs, c.GetProperty("sendEveryMs").GetInt64());
    }

    [Fact]
    public void Resolutions()
    {
        foreach (var c in Root.GetProperty("resolution").EnumerateArray())
        {
            Assert.Equal(c.GetProperty("expected").GetDouble(), QuotaObservation.Resolution(c.GetProperty("p").GetDouble()));
        }
    }

    [Fact]
    public void AccountKeysPlansAndChains()
    {
        var accounts = Root.GetProperty("accounts");
        var salt = Convert.FromHexString(accounts.GetProperty("salt").GetString()!);
        Assert.Equal(3, accounts.GetProperty("keys").GetArrayLength());
        foreach (var k in accounts.GetProperty("keys").EnumerateArray())
        {
            var (vendor, id) = (k.GetProperty("vendor").GetString()!, k.GetProperty("id").GetString()!);
            Assert.Equal(k.GetProperty("expected").GetString(), AccountKeys.Key(salt, vendor, id));
            Assert.Equal(k.GetProperty("expected").GetString(), AccountKeys.Key(AccountKeys.Salt, vendor, id));
        }

        foreach (var p in accounts.GetProperty("plans").EnumerateArray())
        {
            var value = p.GetProperty("value");
            var text = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
            Assert.Equal(OptionalString(p, "expected"), AccountKeys.CleanPlan(text));
        }

        var chains = new CodexChains();
        var names = new Dictionary<string, string>();
        var roots = accounts.GetProperty("chains").GetProperty("lines").EnumerateArray()
            .Select(l => chains.Link([.. l.EnumerateArray().Select(t => t.GetString()!)])).ToList();
        var got = roots.Select(r => chains.Find(r)).Select(r => names.TryGetValue(r, out var n) ? n : names[r] = "chain" + names.Count).ToList();
        Assert.Equal(accounts.GetProperty("chains").GetProperty("expected").EnumerateArray().Select(e => e.GetString()), got);
    }

    /// <summary>The account salt is the SHA-256 of its text, the same in every install, and what remote hosts receive.</summary>

    /// <summary>An account without an id is the pair (this computer or one of its hosts, source) keyed with the install id.</summary>
    [Fact]
    public void AccountsWithoutAnIdArePairsOfTheInstall()
    {
        var accounts = Root.GetProperty("accounts");
        var salt = Convert.FromHexString(accounts.GetProperty("salt").GetString()!);
        var pairs = accounts.GetProperty("pairs").EnumerateArray().ToList();
        Assert.Equal(3, pairs.Count);
        foreach (var c in pairs)
        {
            Assert.Equal(c.GetProperty("expected").GetString(), AccountKeys.PairKey(salt, c.GetProperty("install").GetString()!,
                c.GetProperty("machine").GetString()!, c.GetProperty("source").GetString()!));
        }

        // The model keys this computer's and a host's sources that name no account so (the third case's source is only a name).
        var install = pairs[0].GetProperty("install").GetString()!;
        var model = EstimateModel.Build(new EstimateInput(), salt, install, 8);
        Assert.Equal((AccountKeys.LocalMachine, "kimi"), (pairs[0].GetProperty("machine").GetString(), pairs[0].GetProperty("source").GetString()));
        Assert.Equal(pairs[0].GetProperty("expected").GetString(), model.AccountOf(SourceKind.Kimi, T0));
        Assert.Equal("kimi", pairs[1].GetProperty("source").GetString());
        Assert.Equal(pairs[1].GetProperty("expected").GetString(), model.HostAccountOf(pairs[1].GetProperty("machine").GetString()!, SourceKind.Kimi, T0));
        Assert.NotEqual(model.AccountOf(SourceKind.Kimi, T0), EstimateModel.Build(new EstimateInput(), salt, "another", 8).AccountOf(SourceKind.Kimi, T0));
    }

    /// <summary>One account's tag differs per service, and two accounts' tags differ for one service.</summary>
    [Fact]
    public void ReportTagsDifferPerService()
    {
        var tags = Root.GetProperty("accounts").GetProperty("reportTags").EnumerateArray().ToList();
        Assert.Equal(3, tags.Count);
        foreach (var c in tags)
        {
            Assert.Equal(c.GetProperty("expected").GetString(), AccountKeys.ReportTag(c.GetProperty("origin").GetString()!, c.GetProperty("key").GetString()!));
        }

        Assert.Equal(3, tags.Select(t => t.GetProperty("expected").GetString()).Distinct().Count());
        Assert.All(tags, t => Assert.True(AccountKeys.IsKey(t.GetProperty("expected").GetString())));
    }

    /// <summary>QUOTAS 10.2 <i>Inferred plan</i>: the shape rule, then the 5-hour ratio to the anchors.</summary>
    [Fact]
    public void InferPlan()
    {
        var cases = Root.GetProperty("accounts").GetProperty("inferPlan").EnumerateArray().ToList();
        Assert.Equal(10, cases.Count);
        static CapEstimate? Estimate(JsonElement e) => e.ValueKind != JsonValueKind.Object
            ? null
            : new CapEstimate(e.GetProperty("confidence").GetString() switch
            {
                "high" => EstimateConfidence.High,
                "medium" => EstimateConfidence.Medium,
                "low" => EstimateConfidence.Low,
                _ => EstimateConfidence.None,
            }, OptionalDouble(e, "cap"), null, null, 0);
        foreach (var c in cases)
        {
            var kinds = c.GetProperty("kinds").EnumerateArray().Select(k => EstimateNames.ParseKind(k.GetString())!.Value).ToList();
            var anchors = c.GetProperty("anchors").EnumerateArray()
                .Select(a => new PlanAnchor(a.GetProperty("plan").GetString()!, OptionalString(a, "tier"), Estimate(a.GetProperty("estimate"))!)).ToList();
            var got = PlanInference.Infer(kinds, Estimate(c.GetProperty("own")), anchors);
            var actual = new JsonObject
            {
                ["plan"] = got?.Plan,
                ["tier"] = got?.Tier,
                ["rule"] = got is null ? null : PlanInference.Name(got.Rule),
            };
            AssertSame(c.GetProperty("expected"), ToElement(actual), c.GetProperty("why").GetString()!);
        }
    }

    [Fact]
    public void FingerprintsAndMerges()
    {
        var accounts = Root.GetProperty("accounts");
        static List<WindowPoint> Points(JsonElement list) =>
            [.. list.EnumerateArray().Select(x => new WindowPoint(x[0].GetInt64(), x[1].GetString()!, x[2].GetInt64(), x[3].GetInt32()))];
        foreach (var f in accounts.GetProperty("fingerprints").EnumerateArray())
        {
            var why = f.GetProperty("why").GetString();
            var expected = f.GetProperty("expected");
            bool? want = expected.ValueKind == JsonValueKind.Null ? null : expected.GetBoolean();
            Assert.True(want == AccountMerge.Fingerprint(Points(f.GetProperty("a")), Points(f.GetProperty("b")), f.GetProperty("at").GetInt64()), why);
        }

        foreach (var m in accounts.GetProperty("desktopMerge").EnumerateArray())
        {
            var fp = m.GetProperty("fingerprint");
            bool? fingerprint = fp.ValueKind == JsonValueKind.Null ? null : fp.GetBoolean();
            Assert.Equal(m.GetProperty("expected").GetBoolean(),
                AccountMerge.DesktopSharesCli(OptionalString(m, "desktopOrg"), OptionalString(m, "cliOrg"), OptionalString(m, "cliOrgType"), fingerprint));
        }

        foreach (var k in accounts.GetProperty("keysShare").EnumerateArray())
        {
            var fp = k.GetProperty("fingerprint");
            Assert.Equal(k.GetProperty("expected").GetBoolean(), AccountMerge.KeysShare(fp.ValueKind == JsonValueKind.Null ? null : fp.GetBoolean()));
        }
    }
}
