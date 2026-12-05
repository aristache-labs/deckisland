using System.IO;
using AgentSpeed.Core.Quota;

namespace DeckIsland.Native;

// Claude Code's quota through its status line (QUOTAS 5): Claude Code hands its usage only to a status line command, so with the user's
// say-so its settings.json points at DeckIsland's small helper, which saves the quota and then runs the user's own status line. The
// settings file is backed up first and restored when this is turned off. The helper is embedded in a release build.
internal static class StatuslineHelperSetup
{
    internal const string ResourceName = "DeckIsland.Statusline.exe";

    internal static bool Available
    {
        get { using var stream = typeof(StatuslineHelperSetup).Assembly.GetManifestResourceStream(ResourceName); return stream is not null; }
    }

    internal static ClaudeCliBridge Create(string dataFolder) => new(ClaudeCliPaths.Default(dataFolder: dataFolder), () => typeof(StatuslineHelperSetup).Assembly.GetManifestResourceStream(ResourceName));
}
