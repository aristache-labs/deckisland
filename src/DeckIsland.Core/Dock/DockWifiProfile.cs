using System.Text.RegularExpressions;

namespace DeckIsland.Core;

/// <summary>Whether Windows joins a saved Wi-Fi network by itself, in the XML of its profile.</summary>
public static partial class DockWifiProfile
{
    [GeneratedRegex(@"(?<=<connectionMode>)\s*\w+\s*(?=</connectionMode>)")] private static partial Regex Mode();

    // The schema's own default, where a profile leaves it out, is auto.
    public static bool Auto(string xml) => Mode().Match(xml) is not { Success: true } mode || mode.Value.Trim() != "manual";

    /// <summary>The same profile with that changed, every other byte (its protected key too) as it was.</summary>
    public static string WithAuto(string xml, bool auto)
    {
        string mode = auto ? "auto" : "manual";
        return Mode().IsMatch(xml) ? Mode().Replace(xml, mode, 1)
            : xml.Replace("</connectionType>", $"</connectionType><connectionMode>{mode}</connectionMode>", StringComparison.Ordinal);
    }
}
