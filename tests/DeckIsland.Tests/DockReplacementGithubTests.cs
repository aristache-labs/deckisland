using DeckIsland.Core;
using G = DeckIsland.Core.DockReplacementGithub;

internal static class DockReplacementGithubTests
{
    public static void Run(Action<string, bool> check)
    {
        check("Dock GitHub: logins", G.ValidUser("octo-cat") && !G.ValidUser("") && !G.ValidUser("a b") && !G.ValidUser(new string('a', 40)));
        check("Dock GitHub: repos", G.CleanRepo("https://github.com/owner/repo.git") == "owner/repo" && G.CleanRepo(" owner/repo/tree/main ") == "owner/repo"
            && G.CleanRepo("owner") == "" && G.CleanRepo("own er/repo") == "");
        const string html = """
            <table><tr>
            <td tabindex="0" data-ix="0" data-date="2026-12-16" id="contribution-day-component-0-1" data-level="2" class="ContributionCalendar-day"></td>
            <td	data-date="2026-12-17" id="contribution-day-component-1-1" data-level="0" class="x"></td>
            <td data-date="2026-12-15" id="c3" data-level="9"></td>
            </tr></table>
            <tool-tip id="t1" for="contribution-day-component-0-1" class="sr-only">1,204 contributions on December 16th.</tool-tip>
            <tool-tip id="t2" for="contribution-day-component-1-1">3 contributions on December 17th.</tool-tip>
            <tool-tip id="t3" for="c3">No contributions on December 15th.</tool-tip>
            """;
        var days = G.ParsePage(html);
        check("Dock GitHub: the page's days", days.Count == 3 && days[0] == new GithubDay(new DateOnly(2026, 12, 15), 0, 4)
            && days[1].Count == 1204 && days[1].Level == 2 && days[2].Count == 3);
        check("Dock GitHub: today", G.Today(days, new DateOnly(2026, 12, 17)) == (3, 1) && G.Today(days, new DateOnly(2027, 1, 1)) == (0, 0));
        check("Dock GitHub: compact counts", G.CompactCount(999) == "999" && G.CompactCount(1234) == "1.2k" && G.CompactCount(12_500) == "13k"
            && G.CompactCount(999_600) == "1M" && G.CompactCount(25_000_000) == "25M");
        check("Dock GitHub: an empty page", G.ParsePage("<html></html>").Count == 0);
    }
}
