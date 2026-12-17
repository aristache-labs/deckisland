using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;
using DeckIsland.Core;
using DeckIsland.Native;
using G = DeckIsland.Core.DockReplacementGithub;

namespace DeckIsland;

// The GitHub widget (Step 30), after Crest's GithubPart: today's contributions as a square in the day's shade and the count, or the
// Overview's stars, open pull requests and open issues. Without a login it shows its icon dimmed, and a click opens its settings.
internal sealed partial class DockReplacementBar
{
    private FrameworkElement GithubItem() => TimeItem("github", GithubFace, present: on =>
    {
        if (on) DockGithub.Changed += Redraw; else DockGithub.Changed -= Redraw;
    });

    private (FrameworkElement?, string?) GithubFace()
    {
        string user = _settings.GithubUser;
        if (!G.ValidUser(user)) return (null, Loc.T("在设置中输入 GitHub 用户名", "Enter a GitHub username in Settings"));
        bool overview = Variant("github") == "overview";
        DockGithub.Ensure(user, _settings.GithubRepo, overview);
        string scope = _settings.GithubRepo.Length > 0 ? _settings.GithubRepo : user;
        if (overview)
        {
            if (DockGithub.Overview is not { } o || o.Scope != scope) return (null, DockGithub.Error);
            var row = DockGithubFaces.Overview(o.Stars, o.Prs, o.Issues, _ink, K);
            return (row, Loc.T($"{o.Stars} 个星标，{o.Prs} 个打开的拉取请求，{o.Issues} 个打开的议题", $"{o.Stars} stars, {o.Prs} open pull requests, {o.Issues} open issues"));
        }
        if (DockGithub.Calendar is not { } c || c.User != user || c.Days.Count == 0) return (null, DockGithub.Error);
        var (today, level) = G.Today(c.Days, DateOnly.FromDateTime(DateTime.Now));
        var face = DockGithubFaces.Today(today, level, _ink, K, _highContrast);
        return (face, Loc.T($"今天的 GitHub 贡献：{today}", $"GitHub contributions today: {today}"));
    }

    /// <summary>The login's profile, or the repository the Overview counts; without a login, nothing (its settings hold the field).</summary>
    public bool GithubClick()
    {
        string user = _settings.GithubUser;
        if (!G.ValidUser(user)) return false;
        string path = Variant("github") == "overview" && _settings.GithubRepo.Length > 0 ? _settings.GithubRepo : user;
        WindowsButtons.Open($"https://github.com/{path}");
        return true;
    }
}
