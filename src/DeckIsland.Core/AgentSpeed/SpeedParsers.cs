// Line parsers that turn Claude (Code and Desktop) and Codex transcripts into SpeedEngine input. Rules follow agent-speed's
// METRICS spec 3.2-4.2 (MIT, © 2026 zoefix); see THIRD-PARTY-NOTICES.
// shortcut: Codex copied-history rules and sub-agent ordinals are not applied; a copied response is dropped by key instead.
using System.Globalization;
using System.Text.Json;

namespace DeckIsland.Core.AgentSpeed;

internal static class SpeedJson
{
    private const long TokenCap = 1_000_000_000_000;

    public static long Tokens(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
            ? (double.IsFinite(v.GetDouble()) ? (long)Math.Clamp(Math.Truncate(v.GetDouble()), 0, TokenCap) : 0) : 0;

    public static string? Text(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    public static JsonElement Child(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var v) ? v : default;

    public static long? Time(JsonElement line) =>
        Text(line, "timestamp") is { } s && DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var t)
            ? t.ToUnixTimeMilliseconds() : null;

    public static bool IsTrue(JsonElement parent, string name) => parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.True;

    public static string Project(string? cwd) =>
        string.IsNullOrWhiteSpace(cwd) ? "" : Path.GetFileName(cwd.TrimEnd('\\', '/'));
}

// One Claude transcript file. Feed every appended line, in order.
public sealed class ClaudeSpeedFile(SpeedEngine engine, string agentKey, bool subagent = false)
{
    private readonly Dictionary<string, SpeedResponse> _local = [];
    // A sub-agent file lives in <session>/subagents/; its parent is that session's own file.
    private string? Parent => agentKey.LastIndexOf(Path.DirectorySeparatorChar + "subagents" + Path.DirectorySeparatorChar, StringComparison.Ordinal) is var at and > 0 ? agentKey[..at] + ".jsonl" : null;
    private readonly SpeedActions _actions = new();
    private string _source = SpeedSources.ClaudeCode, _project = "", _model = "";
    private string? _effort;
    private long? _pendingStart;
    private bool _precise, _sourceKnown, _registered;
    private long _lastLine;

    public void Feed(string text)
    {
        if (!_registered) { engine.SetActions(agentKey, _actions); _registered = true; }
        JsonDocument doc;
        try { doc = JsonDocument.Parse(text); } catch (JsonException) { return; }
        using (doc)
        {
            var line = doc.RootElement;
            if (line.ValueKind != JsonValueKind.Object || SpeedJson.Time(line) is not { } ts) return;
            if (!_sourceKnown && SpeedJson.Text(line, "entrypoint") is { } entry)
            {
                _sourceKnown = true;
                _source = entry.StartsWith("claude-desktop", StringComparison.Ordinal) ? SpeedSources.ClaudeDesktop : SpeedSources.ClaudeCode;
            }
            if (SpeedJson.Text(line, "cwd") is { } cwd) _project = SpeedJson.Project(cwd);
            _lastLine = Math.Max(_lastLine, ts);
            if (line.TryGetProperty("isSidechain", out var side) && side.ValueKind == JsonValueKind.True) subagent = true;
            switch (SpeedJson.Text(line, "type"))
            {
                case "api-request": _pendingStart = ts; _precise = true; Phase(SpeedPhase.Generating, ts, ts); break;
                case "user": User(line, ts); break;
                case "system" when SpeedJson.Text(line, "subtype") == "api_error": InFlightLost(ts); break;
                case "assistant": Assistant(line, ts); break;
                default: Touch(); break;
            }
        }
    }

    private void User(JsonElement line, long ts)
    {
        var message = SpeedJson.Child(line, "message");
        if (SpeedJson.Child(message, "content") is { ValueKind: JsonValueKind.Array } blocks)
            foreach (var block in blocks.EnumerateArray())
                if (SpeedJson.Text(block, "type") == "tool_result" && SpeedJson.Text(block, "tool_use_id") is { } id) _actions.Result(id, ts, SpeedJson.IsTrue(block, "is_error"));
        if (Interrupted(SpeedJson.Child(message, "content")) || line.TryGetProperty("toolEndsTurn", out var ends) && ends.ValueKind == JsonValueKind.True)
        {
            _pendingStart = null; _precise = false; Phase(SpeedPhase.Idle, ts, null); return;
        }
        if (!_precise) _pendingStart = ts;
        Phase(SpeedPhase.Generating, ts, _pendingStart);
    }

    private static bool Interrupted(JsonElement content)
    {
        const string Marker = "[Request interrupted by user";
        if (content.ValueKind == JsonValueKind.String) return content.GetString()?.StartsWith(Marker, StringComparison.Ordinal) == true;
        if (content.ValueKind != JsonValueKind.Array) return false;
        return content.EnumerateArray().Any(b => SpeedJson.Text(b, "type") == "text" && SpeedJson.Text(b, "text")?.StartsWith(Marker, StringComparison.Ordinal) == true);
    }

    private void Assistant(JsonElement line, long ts)
    {
        var message = SpeedJson.Child(line, "message");
        var model = SpeedJson.Text(message, "model") ?? _model;
        if (model == "<synthetic>")
        {
            if (line.TryGetProperty("isApiErrorMessage", out var err) && err.ValueKind == JsonValueKind.True)
            { _pendingStart = null; _precise = false; Phase(SpeedPhase.Idle, ts, null); }
            return;
        }
        var key = SpeedJson.Text(message, "id") ?? SpeedJson.Text(line, "requestId") ?? SpeedJson.Text(line, "uuid");
        if (key is null) return;
        var usage = SpeedJson.Child(message, "usage");
        var created = !_local.TryGetValue(key, out var old);
        if (created)
        {
            if (engine.OwnedElsewhere(key, agentKey)) return;
            old = new SpeedResponse(key, _source, agentKey, model, _pendingStart, ts, 0, 0, 0, 0, 0, false) { FirstMs = ts };
            _pendingStart = null; _precise = false;
        }
        var wasFinal = old!.Final;
        var replay = wasFinal && ts <= old.EndMs;
        var cacheWrite = SpeedJson.Tokens(usage, "cache_creation_input_tokens");
        var cacheRead = SpeedJson.Tokens(usage, "cache_read_input_tokens");
        var hour = Math.Min(cacheWrite, SpeedJson.Tokens(SpeedJson.Child(usage, "cache_creation"), "ephemeral_1h_input_tokens"));
        var stop = SpeedJson.Text(message, "stop_reason");
        var merged = old with
        {
            Source = _source, Model = model, EndMs = Math.Max(old.EndMs, ts), FirstMs = Math.Min(old.FirstMs ?? ts, ts),
            Input = Math.Max(old.Input, SpeedJson.Tokens(usage, "input_tokens") + cacheWrite + cacheRead),
            CacheRead = Math.Max(old.CacheRead, cacheRead), CacheWrite = Math.Max(old.CacheWrite, cacheWrite),
            CacheWrite1h = Math.Max(old.CacheWrite1h, hour), Output = Math.Max(old.Output, SpeedJson.Tokens(usage, "output_tokens")),
            Final = old.Final || stop is not null
        };
        _local[key] = merged; _model = model;
        if ((SpeedJson.Text(line, "perTurnEffort") ?? SpeedJson.Text(line, "effort")) is { } effort) _effort = effort;
        if (SpeedJson.Child(message, "content") is { ValueKind: JsonValueKind.Array } content)
            foreach (var block in content.EnumerateArray())
                if (SpeedJson.Text(block, "type") == "tool_use" && SpeedJson.Text(block, "id") is { } callId && SpeedJson.Text(block, "name") is not null) _actions.Call(callId, ts);
        engine.Upsert(merged);
        if (replay) { Touch(); return; }
        switch (stop)
        {
            case "tool_use": Phase(SpeedPhase.Tools, ts, null); break;
            case null: Phase(HasToolUse(SpeedJson.Child(message, "content")) ? SpeedPhase.Tools : SpeedPhase.Generating, ts, merged.StartMs ?? ts); break;
            case "pause_turn": Phase(SpeedPhase.Generating, ts, merged.StartMs ?? ts); break;
            default: Phase(SpeedPhase.Idle, ts, null); break;
        }
    }

    private static bool HasToolUse(JsonElement content) =>
        content.ValueKind == JsonValueKind.Array && content.EnumerateArray().Any(b => SpeedJson.Text(b, "type") == "tool_use");

    private SpeedPhase _phase = SpeedPhase.Idle;
    private long _phaseSince;
    private long? _inFlight;

    private void Phase(SpeedPhase phase, long ts, long? inFlight)
    {
        if (phase != _phase) { _phase = phase; _phaseSince = ts; }
        _inFlight = phase == SpeedPhase.Generating ? inFlight : null;
        Touch();
    }

    private void InFlightLost(long ts)
    {
        if (_phase == SpeedPhase.Generating) _inFlight = null;
        Touch();
    }

    private void Touch() => engine.SetAgent(new SpeedAgent(agentKey, _source, _project, _model, _phase, _phaseSince, _inFlight, _lastLine) { Effort = _effort, ParentKey = Parent });
}

// One Codex rollout file.
public sealed class CodexSpeedFile(SpeedEngine engine, string agentKey)
{
    private readonly SpeedActions _actions = new();
    private string _project = "", _model = "";
    private string? _effort;
    private long _firstOutput;
    private bool _registered;
    private string? _threadId;
    private string _thread => _threadId ?? agentKey;
    private long? _pendingStart;
    private bool _streaming, _sawModern, _sessionSeen;
    private long _lastLine;
    private SpeedPhase _phase = SpeedPhase.Idle;
    private long _phaseSince;
    private long? _inFlight;
    private (long Input, long Cached, long Output, long Total)? _previous;

    public void Feed(string text)
    {
        if (!_registered) { engine.SetActions(agentKey, _actions); _registered = true; }
        JsonDocument doc;
        try { doc = JsonDocument.Parse(text); } catch (JsonException) { return; }
        using (doc)
        {
            var line = doc.RootElement;
            if (line.ValueKind != JsonValueKind.Object || SpeedJson.Time(line) is not { } ts) return;
            _lastLine = Math.Max(_lastLine, ts);
            var type = SpeedJson.Text(line, "type");
            var payload = SpeedJson.Child(line, "payload");
            var inner = SpeedJson.Text(payload, "type");
            if (type == "session_meta")
            {
                if (_sessionSeen) return;
                _sessionSeen = true;
                _project = SpeedJson.Project(SpeedJson.Text(payload, "cwd"));
                _threadId = SpeedJson.Text(payload, "id");
            }
            else if (type == "turn_context")
            {
                _model = SpeedJson.Text(payload, "model") ?? _model;
                _effort = SpeedJson.Text(payload, "effort") ?? SpeedJson.Text(SpeedJson.Child(SpeedJson.Child(payload, "collaboration_mode"), "settings"), "reasoning_effort") ?? _effort;
                if (SpeedJson.Text(payload, "cwd") is { } cwd) _project = SpeedJson.Project(cwd);
            }
            else if (IsInput(type, inner, payload)) { Result(payload, inner, ts); if (!_streaming) { _pendingStart = ts; Phase(SpeedPhase.Generating, ts, _pendingStart); } }
            else if (IsOutput(type, inner, payload))
            {
                if (!_streaming) _firstOutput = ts;
                _streaming = true;
                Call(payload, inner, ts);
                Phase(SpeedPhase.Generating, ts, _pendingStart ?? ts);
            }
            else if (type == "token_usage_record") Modern(payload, ts);
            else if (type == "event_msg" && inner == "token_count")
            {
                if (_sawModern && _streaming) { _streaming = false; _pendingStart = ts; Phase(SpeedPhase.Tools, ts, null); }
                else Legacy(payload, ts);
            }
            else if (type == "event_msg" && inner is "task_complete" or "turn_aborted") { _pendingStart = null; _streaming = false; Phase(SpeedPhase.Idle, ts, null); }
            Touch();
        }
    }

    private void Call(JsonElement payload, string? inner, long ts)
    {
        if (inner is "function_call" or "custom_tool_call" && SpeedJson.Text(payload, "call_id") is { } id && SpeedJson.Text(payload, "name") is not null) _actions.Call(id, ts);
    }

    // The first result of a call; failed only when the output's leading JSON object has an integer exit_code other than 0.
    private void Result(JsonElement payload, string? inner, long ts)
    {
        if (inner?.EndsWith("_output", StringComparison.Ordinal) != true || SpeedJson.Text(payload, "call_id") is not { } id) return;
        _actions.Result(id, ts, ExitFailed(SpeedJson.Child(payload, "output")));
    }

    private static bool? ExitFailed(JsonElement output)
    {
        var text = output.ValueKind == JsonValueKind.String ? output.GetString()
            : output.ValueKind == JsonValueKind.Array ? output.EnumerateArray().Select(i => SpeedJson.Text(i, "type") == "input_text" ? SpeedJson.Text(i, "text") : null).FirstOrDefault(t => t is not null) : null;
        if (text is null || !text.TrimStart().StartsWith('{')) return null;
        try
        {
            var reader = new Utf8JsonReader(System.Text.Encoding.UTF8.GetBytes(text.TrimStart()));
            if (!reader.Read()) return null;
            using var doc = JsonDocument.ParseValue(ref reader);
            return doc.RootElement.TryGetProperty("exit_code", out var code) && code.ValueKind == JsonValueKind.Number && code.TryGetInt64(out var value) ? value != 0 : null;
        }
        catch (JsonException) { return null; }
    }

    private static bool IsInput(string? type, string? inner, JsonElement payload) =>
        type == "event_msg" && inner is "task_started" or "user_message"
        || type == "response_item" && (inner?.EndsWith("_output", StringComparison.Ordinal) == true
            || inner == "message" && SpeedJson.Text(payload, "role") is "user" or "developer" or "system");

    private static bool IsOutput(string? type, string? inner, JsonElement payload) =>
        type == "response_item" && (inner == "reasoning" || inner?.EndsWith("_call", StringComparison.Ordinal) == true
            || inner == "message" && SpeedJson.Text(payload, "role") == "assistant");

    private void Modern(JsonElement payload, long ts)
    {
        _sawModern = true;
        var key = SpeedJson.Text(payload, "response_id") ?? $"codex:{_thread}:{ts}";
        var usage = SpeedJson.Child(payload, "usage");
        Emit(key, ts, SpeedJson.Tokens(usage, "input_tokens"), SpeedJson.Tokens(usage, "cached_input_tokens"), SpeedJson.Tokens(usage, "cache_write_input_tokens"), SpeedJson.Tokens(usage, "output_tokens"), SpeedJson.Tokens(usage, "reasoning_output_tokens"));
    }

    private void Legacy(JsonElement payload, long ts)
    {
        var info = SpeedJson.Child(payload, "info");
        if (_sawModern || info.ValueKind != JsonValueKind.Object) return;
        var total = Read(SpeedJson.Child(info, "total_token_usage")); var last = Read(SpeedJson.Child(info, "last_token_usage"));
        (long Input, long Cached, long Output, long Total) tokens;
        if (_previous is not { } prev) tokens = last.Total > 0 ? last : total;
        else
        {
            var delta = (total.Input - prev.Input, total.Cached - prev.Cached, total.Output - prev.Output, total.Total - prev.Total);
            if (delta.Item4 == 0) return;
            tokens = delta.Item1 < 0 || delta.Item2 < 0 || delta.Item3 < 0 || delta.Item4 < 0 ? last : delta;
        }
        _previous = total;
        Emit($"codex-legacy:{_thread}:{total.Total}", ts, tokens.Input, tokens.Cached, 0, tokens.Output);
    }

    private static (long Input, long Cached, long Output, long Total) Read(JsonElement usage) =>
        (SpeedJson.Tokens(usage, "input_tokens"), SpeedJson.Tokens(usage, "cached_input_tokens"), SpeedJson.Tokens(usage, "output_tokens"), SpeedJson.Tokens(usage, "total_tokens"));

    private void Emit(string key, long ts, long input, long cached, long cacheWrite, long output, long reasoning = 0)
    {
        if (!engine.OwnedElsewhere(key, agentKey))
            engine.Upsert(new SpeedResponse(key, SpeedSources.Codex, agentKey, _model, _pendingStart, ts, input, cached, cacheWrite, 0, output, true) { FirstMs = _streaming ? _firstOutput : null, Reasoning = reasoning });
        _pendingStart = ts; _streaming = false; Phase(SpeedPhase.Tools, ts, null);
    }

    private void Phase(SpeedPhase phase, long ts, long? inFlight)
    {
        if (phase != _phase) { _phase = phase; _phaseSince = ts; }
        _inFlight = phase == SpeedPhase.Generating ? inFlight : null;
    }

    private void Touch() => engine.SetAgent(new SpeedAgent(agentKey, SpeedSources.Codex, _project, _model, _phase, _phaseSince, _inFlight, _lastLine) { Effort = _effort });
}
