namespace AgentSpeed.Core.Reporting;

// Port note: the member of upstream ReportBody the History CSV uses.
public static class ReportBody
{
    public static string SourceId(SourceKind kind) => kind switch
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
        SourceKind.ZCode => "zcode",
        SourceKind.Kimi => "kimi",
        SourceKind.GrokBuild => "grokBuild",
        SourceKind.Pi => "pi",
        SourceKind.OpenClaw => "openclaw",
        SourceKind.Hermes => "hermes",
        SourceKind.Droid => "droid",
        SourceKind.Devin => "devin",
        SourceKind.Qoder => "qoder",
        SourceKind.QoderCli => "qoderCli",
        SourceKind.CodeBuddyCode => "codebuddyCode",
        SourceKind.OpenBitFun => "openbitfun",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
