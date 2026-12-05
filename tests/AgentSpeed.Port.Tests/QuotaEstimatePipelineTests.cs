using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AgentSpeed.Core.Quota;
using AgentSpeed.Core.Quota.Estimate;
using static AgentSpeed.Core.Tests.Quota.Estimate.EstimateFixture;

namespace AgentSpeed.Core.Tests.Quota.Estimate;

/// <summary>The <c>pipeline</c> cases of spec/fixtures/quota-estimate-cases.json: raw inputs to the outputs a port must match.</summary>
public sealed class QuotaEstimatePipelineTests
{
    public static TheoryData<string, int> PipelineCases()
    {
        var data = new TheoryData<string, int>();
        foreach (var group in Root.GetProperty("pipeline").EnumerateObject())
        {
            if (group.Value.ValueKind == JsonValueKind.Array)
            {
                for (var i = 0; i < group.Value.GetArrayLength(); i++)
                {
                    data.Add(group.Name, i);
                }
            }
        }

        return data;
    }


    [Fact]
    public void ReporterCadence()
    {
        var c = Root.GetProperty("pipeline").GetProperty("cadence");
        var e = c.GetProperty("entry");
        var w = e.GetProperty("window");
        var entry = new QuotaReportEntry(e.GetProperty("account").GetString()!, SourceKind.Codex,
            [.. e.GetProperty("sources").EnumerateArray().Select(s => Source(s.GetString()))],
            null, null, EstimateNames.ParseKind(w.GetProperty("kind").GetString())!.Value, OptionalString(w, "name"), w.GetProperty("minutes").GetInt32(),
            OptionalDouble(e, "usedPercent"), null, OptionalLong(e, "resetsInMs"), 0, false, e.GetProperty("usedMicroUsd").GetInt64(), null, 0,
            new QuotaEntryEstimate(null, null, null, EstimateConfidence.Medium, null, null, 0), [], 8);
        var reporter = new QuotaReportCadence();
        List<QuotaReportEntry> current = [entry];
        var got = new List<string>();
        foreach (var step in c.GetProperty("steps").EnumerateArray())
        {
            if (step.TryGetProperty("newRun", out var newRun) && newRun.GetBoolean())
            {
                reporter.NewRun();
            }

            var change = step.GetProperty("change").GetString();
            if (change == "set")
            {
                current = [.. current, current[0] with { Account = "fedcba9876543210" }];
            }
            else if (change != "none")
            {
                current = [Variant(change!, current[0]), .. current.Skip(1)];
            }

            var quotas = reporter.Step(step.GetProperty("at").GetInt64(), current, !step.TryGetProperty("switch", out var s) || s.GetBoolean(),
                step.TryGetProperty("leaving", out var l) && l.GetBoolean(), !step.TryGetProperty("fits", out var f) || f.GetBoolean());
            got.Add(quotas is null ? "absent" : quotas.Count == 0 ? "[]" : "entries");
        }

        Assert.Equal(c.GetProperty("expected").EnumerateArray().Select(x => x.GetString()), got);
    }

    private static QuotaReportEntry Variant(string change, QuotaReportEntry x) => change switch
    {
        "spend" => x with { UsedMicroUsd = x.UsedMicroUsd + 1 },
        "percent" => x with { UsedPercent = x.UsedPercent + 1 },
        "confidence" => x with
        {
            Estimate = x.Estimate with { Confidence = x.Estimate.Confidence != EstimateConfidence.High ? EstimateConfidence.High : EstimateConfidence.Medium },
        },
        "reset" => x with { ResetsInMs = x.ResetsInMs is not null ? null : 1_000_000, UsedPercent = null },
        _ => throw new InvalidDataException(change),
    };

    [Fact]
    public void EveryGroupIsCovered()
    {
        var groups = Root.GetProperty("pipeline").EnumerateObject().ToDictionary(g => g.Name, g => g.Value);
        Assert.Equal(["cadence", "chains", "classes", "claude", "inference", "keys", "ledger", "live", "loweredCap", "planChange", "report", "store", "tokens"],
            groups.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(6, groups["claude"].GetArrayLength());
        Assert.Equal(4, groups["inference"].GetArrayLength());
        Assert.Equal(6, groups["store"].GetArrayLength());
        Assert.Equal(2, groups["report"].GetArrayLength());
        Assert.Equal(10, groups["tokens"].GetArrayLength());
    }

    /// <summary>
    /// QUOTAS 10.2: Desktop's own account takes the plan its windows show (Ultra without a 5-hour window) in the entries of two
    /// Desktop cases, which carried none before.
    /// </summary>

    /// <summary>
    /// QUOTAS 10.2, 10.8: the display data marks an inferred plan, a plan the CLI names stays unmarked, and the inferred plan
    /// never forms a cap class.
    /// </summary>
    [Fact]
    public void TheDisplayMarksAnInferredPlan()
    {
        var week = EstimateNames.WindowId(QuotaWindowKind.SevenDay, null, 10_080);
        QuotaWindowEstimate? Shown(EstimateModel model, EstimateEvaluation evaluation, SourceKind source, string window, long now) =>
            model.AccountOf(source, now) is { } account && evaluation.EntryFor(account, window, now) is { } entry ? QuotaWindowEstimate.From(entry) : null;
        (EstimateModel, EstimateEvaluation, long) Build(string name)
        {
            var input = Case("inference", name).GetProperty("input");
            var (model, evaluation) = Evaluate(input);
            return (model, evaluation, input.GetProperty("now").GetInt64());
        }

        var (ultra, ultraEvaluation, ultraNow) = Build("Desktop without a 5-hour window");
        var shown = Shown(ultra, ultraEvaluation, SourceKind.ClaudeDesktop, week, ultraNow)!;
        Assert.Equal(((string?)PlanInference.Ultra, (string?)null, true), (shown.Plan, shown.Tier, shown.PlanInferred));
        Assert.Equal([PlanInferenceRule.Shape], ultraEvaluation.InferredPlans.Values.Select(p => p.Rule));
        Assert.All(ultraEvaluation.Instances, x => Assert.False(x.Class.IsPlan));

        var (team, teamEvaluation, teamNow) = Build("Desktop of a team organization");
        var plain = Shown(team, teamEvaluation, SourceKind.ClaudeDesktop, week, teamNow)!;
        Assert.Equal(((string?)null, false), (plain.Plan, plain.PlanInferred));
        Assert.Empty(teamEvaluation.InferredPlans);

        var (quarter, quarterEvaluation, quarterNow) = Build("Desktop at a quarter of the CLI's 5-hour cap");
        var own = Shown(quarter, quarterEvaluation, SourceKind.ClaudeDesktop, PlanInference.FiveHour, quarterNow)!;
        Assert.Equal(("claude_max", "default_claude_max_5x", true), (own.Plan, own.Tier, own.PlanInferred));
        var named = Shown(quarter, quarterEvaluation, SourceKind.ClaudeCode, PlanInference.FiveHour, quarterNow)!;
        Assert.Equal(("claude_max", "default_claude_max_20x", false), (named.Plan, named.Tier, named.PlanInferred));
        Assert.DoesNotContain(quarterEvaluation.Estimates.Keys, k => k.Tier == "default_claude_max_5x");
        Assert.Equal(PlanInferenceRule.Ratio, Assert.Single(quarterEvaluation.InferredPlans).Value.Rule);

        var (half, halfEvaluation, halfNow) = Build("Desktop at half the CLI's 5-hour cap");
        Assert.Empty(halfEvaluation.InferredPlans);
        Assert.False(Shown(half, halfEvaluation, SourceKind.ClaudeDesktop, PlanInference.FiveHour, halfNow)!.PlanInferred);
    }

    internal static JsonElement Case(string group, string name) =>
        Root.GetProperty("pipeline").GetProperty(group).EnumerateArray().Single(x => x.GetProperty("name").GetString() == name);

    /// <summary>
    /// Seen 2026-11-11: a service rejected two Codex accounts of one window, which a report could not tell apart. They are two
    /// entries with the same sources and window, told apart by their tags, two identities for the cadence, and ordered by
    /// their tags, so the order follows the service.
    /// </summary>

    /// <summary>The reference's <c>run</c>: builds the model from the events and writes the requested outputs.</summary>

    /// <summary>The model of a case's events and its evaluation at the case's <c>now</c>.</summary>
    internal static (EstimateModel Model, EstimateEvaluation Evaluation) Evaluate(JsonElement inp)
    {
        var salt = Convert.FromHexString(inp.GetProperty("salt").GetString()!);
        var input = new EstimateInput();
        foreach (var e in inp.GetProperty("events").EnumerateArray())
        {
            Add(input, salt, e);
        }

        if (inp.TryGetProperty("store", out var store))
        {
            input.Stored = EstimateStore.Parse(store);
        }

        if (inp.TryGetProperty("generatedStore", out var generated))
        {
            input.Stored = EstimateStore.Parse(Encoding.UTF8.GetBytes(GeneratedStore(generated).ToJsonString()));
        }

        var model = EstimateModel.Build(input, salt, inp.GetProperty("install").GetString()!, 8);
        return (model, EstimateEvaluation.Of(model, inp.GetProperty("now").GetInt64()));
    }


    private static void Add(EstimateInput input, byte[] salt, JsonElement e)
    {
        switch (e.GetProperty("type").GetString())
        {
            case "response":
                input.Responses.Add(new EstimateResponse(
                    Source(e.GetProperty("source").GetString()), OptionalString(e, "file"), OptionalLong(e, "startMs"), e.GetProperty("endMs").GetInt64(),
                    e.GetProperty("model").GetString()!, OptionalLong(e, "costMicroUsd"), OptionalLong(e, "tokens") ?? 0, OptionalString(e, "provider"),
                    OptionalString(e, "cloudRoute") is not null, Counts: Counts(e, "counts"), PublicModel: OptionalBool(e, "publicModel") ?? true));
                break;
            case "tokenCount":
                var ts = e.GetProperty("ts").GetInt64();
                var reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(e.GetProperty("rateLimits").GetRawText()));
                reader.Read();
                var limits = CodexRateLimits.Read(ref reader)!;
                input.CodexLines.Add(new CodexTokenLine(e.GetProperty("file").GetString()!, ts, limits.Windows(ts), limits.PlanType));
                break;
            case "codexAuth":
                input.CodexKeys.Add((e.GetProperty("at").GetInt64(), AccountKeys.Key(salt, AccountKeys.CodexVendor, e.GetProperty("accountId").GetString()!)));
                break;
            case "claudeProfile":
                var org = e.GetProperty("org").GetString()!;
                input.ClaudeProfiles.Add(new ClaudeProfile(e.GetProperty("at").GetInt64(),
                    AccountKeys.Key(salt, AccountKeys.ClaudeVendor, org + ":" + e.GetProperty("account").GetString()),
                    AccountKeys.Key(salt, AccountKeys.DesktopVendor, org), AccountKeys.CleanPlan(OptionalString(e, "orgType")),
                    AccountKeys.CleanPlan(OptionalString(e, "tier"))));
                break;
            case "snapshot":
                var desktopOrg = OptionalString(e, "org");
                input.Snapshots.Add(new EstimateSnapshot(Source(e.GetProperty("source").GetString()), e.GetProperty("observedMs").GetInt64(),
                    [.. e.GetProperty("windows").EnumerateArray().Select(Window)],
                    desktopOrg is null ? null : AccountKeys.Key(salt, AccountKeys.DesktopVendor, desktopOrg)));
                break;
            case var other:
                throw new InvalidDataException(other);
        }
    }

    /// <summary>The reference's <c>generated_store</c>.</summary>
    private static JsonObject GeneratedStore(JsonElement g)
    {
        var t0 = g.GetProperty("t0").GetInt64();
        var account = g.GetProperty("account").GetString();
        var observations = new JsonArray();
        for (var i = 1; i <= g.GetProperty("observations").GetInt32(); i++)
        {
            observations.Add(new JsonObject
            {
                ["account"] = account, ["source"] = "claudeCode", ["kind"] = "sevenDay", ["name"] = null, ["minutes"] = 10080,
                ["t"] = t0 + i * Minute, ["tLo"] = t0 + i * Minute, ["p"] = Math.Round(i / 10.0, 1), ["R"] = t0 + 6 * Day,
                ["plan"] = "claude_max", ["tier"] = null,
            });
        }

        var instances = new JsonArray();
        for (var i = 1; i <= g.GetProperty("instances").GetInt32(); i++)
        {
            instances.Add(new JsonObject
            {
                ["class"] = new JsonArray("plan", "anthropic/claude_max", null, "fiveHour::300"), ["account"] = account,
                ["R"] = t0 - i * 5 * Hour, ["lo"] = 1e8, ["hi"] = 2e8, ["pMax"] = 40.0, ["tLast"] = t0 - i * 5 * Hour - Hour,
            });
        }

        return new JsonObject
        {
            ["version"] = g.GetProperty("version").GetInt32(),
            ["observations"] = observations,
            ["instances"] = instances,
            ["keys"] = new JsonArray(new JsonObject { ["source"] = "claudeCode", ["at"] = t0, ["key"] = account, ["plan"] = "claude_max", ["tier"] = null }),
        };
    }


    [Fact]
    public void AStoreRoundTripsThroughItsFile()
    {
        var c = Root.GetProperty("pipeline").GetProperty("store")[0];
        var store = EstimateStore.Parse(c.GetProperty("expected").GetProperty("store"))!;
        var again = EstimateStore.Parse(EstimateStore.Serialize(store))!;
        AssertSame(c.GetProperty("expected").GetProperty("store"), StoreJson(again), "round trip");
        Assert.Null(EstimateStore.Parse("{not json"u8));
    }
}
