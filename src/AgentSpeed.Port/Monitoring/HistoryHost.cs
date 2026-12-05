// What the history analyzer needs to know about where transcripts are: the families it reads and their folders. agent-speed's
// SourceLocations and Families (MIT, © 2026 zoefix) cover many more sources; this keeps the ones DeckIsland reads.
using AgentSpeed.Core.Antigravity;
using AgentSpeed.Core.IO;
using AgentSpeed.Core.Parsing;

namespace AgentSpeed.Core.Monitoring;

internal enum RootFamily { Codex, Claude, Gemini, Antigravity, Kimi, GrokBuild, OpenCode, Droid, Hermes, OpenBitFun }

internal static class Families
{
    public static readonly RootFamily[] FileFamilies = [RootFamily.Codex, RootFamily.Claude, RootFamily.Gemini, RootFamily.Antigravity, RootFamily.Kimi, RootFamily.GrokBuild];

    public static TranscriptNaming Naming(RootFamily family) => family switch
    {
        RootFamily.Codex => TranscriptNaming.CodexRollout,
        RootFamily.Gemini => TranscriptNaming.GeminiSession,
        RootFamily.Antigravity => TranscriptNaming.AntigravityDatabase,
        RootFamily.OpenCode => TranscriptNaming.OpenCodeDatabase,
        RootFamily.Kimi => TranscriptNaming.KimiSession,
        RootFamily.GrokBuild => TranscriptNaming.GrokBuildSession,
        _ => TranscriptNaming.Jsonl,
    };

    public static TranscriptParser CreateParser(RootFamily family, string path, IDeduper deduper, string root = "") => family switch
    {
        RootFamily.Codex => new CodexParser(path, deduper),
        RootFamily.Gemini => new Gemini.GeminiParser(path, deduper),
        RootFamily.Antigravity => new AntigravityParser(path, deduper),
        RootFamily.Kimi => new Kimi.KimiParser(path, deduper),
        RootFamily.GrokBuild => new GrokBuild.GrokParser(path, deduper),
        RootFamily.Claude => new ClaudeParser(path, deduper),
        _ => throw new ArgumentOutOfRangeException(nameof(family)),
    };

    public static TranscriptTailer CreateTailer(RootFamily family, string path) => family switch
    {
        RootFamily.Antigravity => new AntigravityTailer(path),
        RootFamily.GrokBuild => new GrokBuild.GrokTailer(path),
        _ => TranscriptTailer.For(path),
    };

    public static bool IsEnabled(RootFamily family, IReadOnlySet<SourceKind> enabled) => family switch
    {
        RootFamily.Codex => enabled.Contains(SourceKind.Codex),
        RootFamily.Claude => enabled.Contains(SourceKind.ClaudeCode) || enabled.Contains(SourceKind.ClaudeDesktop),
        RootFamily.Gemini => enabled.Contains(SourceKind.Gemini),
        RootFamily.Antigravity => enabled.Contains(SourceKind.Antigravity),
        RootFamily.OpenCode => enabled.Contains(SourceKind.OpenCode),
        RootFamily.Kimi => enabled.Contains(SourceKind.Kimi),
        RootFamily.GrokBuild => enabled.Contains(SourceKind.GrokBuild),
        _ => false,
    };
}

/// <summary>The sources read and where from; <see cref="Roots"/> gives a family's folders.</summary>
public sealed record MonitorConfiguration(IReadOnlySet<SourceKind> EnabledSources, Func<PortFamily, IReadOnlyList<string>> Roots);

internal sealed class SourceLocations(Func<PortFamily, IReadOnlyList<string>> roots)
{
    public static SourceLocations Resolve(MonitorConfiguration configuration) => new(configuration.Roots);

    public IReadOnlyList<string> OpenCodeRoots => roots(PortFamily.OpenCode);

    public IEnumerable<(RootFamily Family, string Path)> FileRoots()
    {
        foreach (var family in Families.FileFamilies)
            foreach (var path in roots(Enum.Parse<PortFamily>(family.ToString())))
                yield return (family, family == RootFamily.Antigravity ? AntigravityPaths.ConversationsOf(path) : path);
    }

    /// <summary>The <c>archived_sessions</c> folder beside a Codex <c>sessions</c> folder; empty when the folder is not named so.</summary>
    public static string ArchiveRootOf(string path)
    {
        var name = Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        var parent = Path.GetDirectoryName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
        return string.Equals(name, "sessions", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(parent) ? Path.Combine(parent, "archived_sessions") : string.Empty;
    }
}
