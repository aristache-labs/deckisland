using System.Collections.ObjectModel;

namespace AgentSpeed.Core;

public enum SourceKind
{
    Codex,
    ClaudeCode,
    ClaudeDesktop,
    DeepSeek,
    OpenCode,
    Gemini,

    /// <summary>omp (oh-my-pi), METRICS 4.7.</summary>
    Omp,

    /// <summary>Google Antigravity (CLI, desktop app, IDE), METRICS 4.8.</summary>
    Antigravity,

    /// <summary>Tencent WorkBuddy, China edition (<c>~/.workbuddy</c>), METRICS 4.9.</summary>
    WorkBuddy,

    /// <summary>WorkBuddy AI, international edition (<c>~/.workbuddy-ai</c>), METRICS 4.9.</summary>
    WorkBuddyAi,
    ZCode,
    Kimi,
    GrokBuild,

    /// <summary>Pi (Pi Coding Agent), the upstream of omp, METRICS 4.13.</summary>
    Pi,

    /// <summary>OpenClaw: agent databases of a Gateway on this computer, one agent per transcript window, METRICS 4.14.</summary>
    OpenClaw,

    /// <summary>Hermes Agent (Nous Research): API-call lines of its <c>logs/agent.log</c>, one agent per session id, METRICS 4.15.</summary>
    Hermes,

    /// <summary>Factory Droid: session transcripts with their settings files, one agent per transcript, METRICS 4.16.</summary>
    Droid,

    /// <summary>Devin CLI (Cognition): its SQLite session database, one agent per session, METRICS 4.17.</summary>
    Devin,

    /// <summary>Qoder IDE (Alibaba): the agent core's SQLite chat database per edition, one agent per chat session, METRICS 4.18.</summary>
    Qoder,

    /// <summary>Qoder CLI: Claude Code's transcript format in its own folders, METRICS 4.19.</summary>
    QoderCli,

    /// <summary>CodeBuddy Code (Tencent's CLI): WorkBuddy's transcript format in its own config folder, METRICS 4.20.</summary>
    CodeBuddyCode,

    /// <summary>OpenBitFun (desktop app and CLI): its usage ledger and session folders, one agent per session, METRICS 4.21.</summary>
    OpenBitFun,
}

public enum AgentPhase
{
    Generating,
    Tools,
    Idle,
}

public readonly record struct TokenTotals(
    long Requests = 0,
    long Input = 0,
    long CachedInput = 0,
    long CacheWriteInput = 0,
    long Output = 0,
    long Reasoning = 0)
{
    public long Total => Input + Output;

    public static TokenTotals Zero => default;

    public static TokenTotals operator +(TokenTotals a, TokenTotals b) => new(
        a.Requests + b.Requests, a.Input + b.Input, a.CachedInput + b.CachedInput, a.CacheWriteInput + b.CacheWriteInput,
        a.Output + b.Output, a.Reasoning + b.Reasoning);
}

/// <summary>An agent as the traffic measuring needs it: who it is, whether it works, and its transcript's id (METRICS 6.7, 10.6).</summary>
public sealed record AgentStatus(string Id, SourceKind Source, string Project, string? Model, AgentPhase Phase, bool IsSubagent, DateTimeOffset LastActivity, string? ParentId = null)
{
    public bool IsLocal => true;
}
