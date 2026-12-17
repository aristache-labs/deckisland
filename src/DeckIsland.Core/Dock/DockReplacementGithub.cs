using System.Globalization;
using System.Text.RegularExpressions;

namespace DeckIsland.Core;

public sealed record GithubDay(DateOnly Date, int Count, int Level);

// The GitHub widget (Step 30), after Crest's GithubPart and overview.ts: today's contributions from the profile's public calendar
// page, and the stars, open pull requests and open issues of a repository or of all the user's own. The page is parsed here.
public static partial class DockReplacementGithub
{
    /// <summary>How often the calendar and the overview are read.</summary>
    public static readonly TimeSpan CalendarEvery = TimeSpan.FromHours(1), OverviewEvery = TimeSpan.FromMinutes(5);

    /// <summary>A GitHub login: letters, digits and hyphens, at most 39 characters.</summary>
    public static bool ValidUser(string? user) => user is { Length: > 0 and <= 39 } && user.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');

    /// <summary>"owner/name" from what was typed or pasted (a github.com address, a .git ending); empty when it is not one.</summary>
    public static string CleanRepo(string? text)
    {
        var parts = RepoPrefix().Replace((text ?? "").Trim(), "").Split('/', StringSplitOptions.RemoveEmptyEntries).Take(2).ToArray();
        if (parts.Length < 2) return "";
        string name = parts[1].EndsWith(".git", StringComparison.OrdinalIgnoreCase) ? parts[1][..^4] : parts[1];
        return ValidUser(parts[0]) && RepoName().IsMatch(name) ? $"{parts[0]}/{name}" : "";
    }

    /// <summary>The days of the public contributions page: each cell's date and shade, and the count its tooltip states.</summary>
    public static IReadOnlyList<GithubDay> ParsePage(string html)
    {
        var counts = new Dictionary<string, int>();
        foreach (Match m in Tooltip().Matches(html))
        {
            var digits = new string([.. m.Groups["text"].Value.TrimStart().TakeWhile(c => char.IsAsciiDigit(c) || c == ',').Where(char.IsAsciiDigit)]);
            counts[m.Groups["for"].Value] = int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int n) ? n : 0;
        }
        var days = new List<GithubDay>();
        foreach (Match m in Cell().Matches(html))
        {
            string tag = m.Value;
            if (Attribute(tag, "data-date") is not { } date || !DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)) continue;
            int level = int.TryParse(Attribute(tag, "data-level"), NumberStyles.None, CultureInfo.InvariantCulture, out int l) ? Math.Clamp(l, 0, 4) : 0;
            days.Add(new GithubDay(day, Attribute(tag, "id") is { } id && counts.TryGetValue(id, out int c) ? c : 0, level));
        }
        return [.. days.OrderBy(d => d.Date)];
    }

    private static string? Attribute(string tag, string name) => Regex.Match(tag, $@"\s{Regex.Escape(name)}=""([^""]*)""") is { Success: true } m ? m.Groups[1].Value : null;

    /// <summary>Today's count and shade; a day with contributions is never drawn in the empty shade.</summary>
    public static (int Count, int Level) Today(IReadOnlyList<GithubDay> days, DateOnly today) =>
        days.FirstOrDefault(d => d.Date == today) is { } d ? (d.Count, d.Count > 0 ? Math.Max(1, d.Level) : d.Level) : (0, 0);

    /// <summary>A count read at a glance: whole up to 999, then k and M, one decimal under 10.</summary>
    public static string CompactCount(long n)
    {
        static string Unit(double v, string s) => (v < 9.95 ? Math.Round(v, 1).ToString("0.#", CultureInfo.InvariantCulture) : Math.Round(v, MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture)) + s;
        if (n < 1000) return n.ToString(CultureInfo.InvariantCulture);
        return Math.Round(n / 1000d) < 1000 ? Unit(n / 1000d, "k") : Unit(n / 1_000_000d, "M");
    }

    [GeneratedRegex(@"^https?://(www\.)?github\.com/", RegexOptions.IgnoreCase)] private static partial Regex RepoPrefix();
    [GeneratedRegex(@"^[A-Za-z0-9._-]{1,100}$")] private static partial Regex RepoName();
    [GeneratedRegex(@"<td\s[^>]*>", RegexOptions.IgnoreCase)] private static partial Regex Cell();
    [GeneratedRegex(@"<tool-tip\s[^>]*?\sfor=""(?<for>[^""]+)""[^>]*>(?<text>.*?)</tool-tip>", RegexOptions.IgnoreCase | RegexOptions.Singleline)] private static partial Regex Tooltip();
}
