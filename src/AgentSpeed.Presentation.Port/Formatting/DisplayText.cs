using AgentSpeed.Core;
using AgentSpeed.Presentation.Localization;

namespace AgentSpeed.Presentation.Formatting;

// Port note: the members of upstream DisplayText the History view uses.
/// <summary>User-visible text built from live data. Never includes conversation content.</summary>
public static class DisplayText
{
    public static string SourceKey(SourceKind source) => source switch
    {
        SourceKind.Codex => "source.codex",
        SourceKind.ClaudeCode => "source.claudeCode",
        SourceKind.ClaudeDesktop => "source.claudeDesktop",
        SourceKind.DeepSeek => "source.deepseek",
        SourceKind.OpenCode => "source.opencode",
        SourceKind.Gemini => "source.gemini",
        SourceKind.Omp => "source.omp",
        SourceKind.Antigravity => "source.antigravity",
        SourceKind.WorkBuddy => "source.workbuddy",
        SourceKind.WorkBuddyAi => "source.workbuddyAi",
        SourceKind.ZCode => "source.zcode",
        SourceKind.Kimi => "source.kimi",
        SourceKind.GrokBuild => "source.grokBuild",
        SourceKind.Pi => "source.pi",
        SourceKind.OpenClaw => "source.openclaw",
        SourceKind.Hermes => "source.hermes",
        SourceKind.Droid => "source.droid",
        SourceKind.Devin => "source.devin",
        SourceKind.Qoder => "source.qoder",
        SourceKind.QoderCli => "source.qoderCli",
        SourceKind.CodeBuddyCode => "source.codebuddyCode",
        SourceKind.OpenBitFun => "source.openbitfun",
        _ => throw new ArgumentOutOfRangeException(nameof(source), source, null),
    };

    public static string TimeAgo(TimeSpan elapsed, Localizer localizer)
    {
        if (elapsed < TimeSpan.FromSeconds(5))
        {
            return localizer["time.justNow"];
        }

        if (elapsed < TimeSpan.FromMinutes(1))
        {
            return localizer.Format("time.secondsAgo", (int)elapsed.TotalSeconds);
        }

        return localizer.Format("time.minutesAgo", (int)elapsed.TotalMinutes);
    }
}
