using System.Net.Http;
using System.Text.Json;
using DeckIsland.Core;
using G = DeckIsland.Core.DockReplacementGithub;

namespace DeckIsland;

// What the new Dock's GitHub widget reads (Step 30): the login's public contributions page once an hour, and the stars, open pull
// requests and open issues of the repository picked (else of all the login's own) every 5 minutes, from GitHub's public REST API.
// Read only while a bar asks (Ensure); what was read is kept for every bar.
internal static class DockGithub
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(12) };
    static DockGithub() => Http.DefaultRequestHeaders.UserAgent.ParseAdd("DeckIsland");

    internal static (string User, IReadOnlyList<GithubDay> Days, DateTime At)? Calendar { get; private set; }
    internal static (string Scope, long Stars, long Prs, long Issues, DateTime At)? Overview { get; private set; }
    /// <summary>What went wrong the last time, for the widget's label: not found, rate limited, offline.</summary>
    internal static string? Error { get; private set; }
    internal static event Action? Changed;

    /// <summary>Forgets what was read, so the next Ensure reads it again (the panel's refresh button).</summary>
    internal static void Invalidate() { Calendar = null; Overview = null; _calendarFailed = default; _countsFailed = default; }
    private static bool _reading;
    // The last failed read of each: Changed redraws the widget, which asks again at once, so a failure has to be remembered.
    private static (string? User, DateTime At) _calendarFailed;
    private static (string? Scope, DateTime At) _countsFailed;

    /// <summary>Reads again what is older than its interval, or was read for another login or repository.</summary>
    internal static void Ensure(string user, string repo, bool overview)
    {
        if (_reading || !G.ValidUser(user)) return;
        string scope = repo.Length > 0 ? repo : user;
        bool calendar = Calendar is not { } c || c.User != user || DateTime.UtcNow - c.At > G.CalendarEvery;
        bool counts = overview && (Overview is not { } o || o.Scope != scope || DateTime.UtcNow - o.At > G.OverviewEvery);
        calendar &= _calendarFailed.User != user || DateTime.UtcNow - _calendarFailed.At > G.OverviewEvery;
        counts &= _countsFailed.Scope != scope || DateTime.UtcNow - _countsFailed.At > G.OverviewEvery;
        if (!calendar && !counts) return;
        // A showcase reads nothing from GitHub: an invented year and counts stand in (Core.Showcase).
        if (Showcase.On)
        {
            if (calendar) Calendar = (user, Showcase.Contributions(DateOnly.FromDateTime(DateTime.Today)), DateTime.UtcNow);
            if (counts) Overview = (scope, 128, 3, 7, DateTime.UtcNow);
            Changed?.Invoke();
            return;
        }
        _reading = true;
        _ = Task.Run(async () =>
        {
            bool calendarRead = false, countsRead = false, countsAsked = false;
            try
            {
                if (calendar)
                {
                    string html = await Http.GetStringAsync($"https://github.com/users/{user}/contributions").ConfigureAwait(false);
                    Calendar = (user, G.ParsePage(html), DateTime.UtcNow);
                    calendarRead = true;
                }
                if (counts)
                {
                    countsAsked = true;
                    string q = repo.Length > 0 ? $"repo:{repo}" : $"user:{user}";
                    long stars = repo.Length > 0
                        ? (await Json($"https://api.github.com/repos/{repo}").ConfigureAwait(false)).GetProperty("stargazers_count").GetInt64()
                        // shortcut: the first 100 of the login's own repositories, enough for nearly everyone; page through past that if asked.
                        : (await Json($"https://api.github.com/users/{user}/repos?per_page=100&type=owner").ConfigureAwait(false)).EnumerateArray().Sum(r => r.GetProperty("stargazers_count").GetInt64());
                    long prs = (await Json($"https://api.github.com/search/issues?q={q}+is:pr+is:open&per_page=1").ConfigureAwait(false)).GetProperty("total_count").GetInt64();
                    long issues = (await Json($"https://api.github.com/search/issues?q={q}+is:issue+is:open&per_page=1").ConfigureAwait(false)).GetProperty("total_count").GetInt64();
                    Overview = (scope, stars, prs, issues, DateTime.UtcNow);
                    countsRead = true;
                }
                Error = null;
            }
            catch (HttpRequestException ex)
            {
                Error = (int?)ex.StatusCode switch
                {
                    404 => Loc.T("找不到", "Not found"),
                    403 or 429 => Loc.T("GitHub 限制了请求，稍后再试", "GitHub is limiting requests; trying again later"),
                    _ => Loc.T("无法连接 GitHub", "Can't reach GitHub"),
                };
            }
            catch (Exception ex) when (ex is TaskCanceledException or JsonException or InvalidOperationException or KeyNotFoundException)
            {
                Error = Loc.T("无法读取 GitHub", "Can't read GitHub");
            }
            finally
            {
                _reading = false;
                if (calendar && !calendarRead) _calendarFailed = (user, DateTime.UtcNow);
                if (countsAsked && !countsRead) _countsFailed = (scope, DateTime.UtcNow);
                Changed?.Invoke();
            }
        });
    }

    private static async Task<JsonElement> Json(string url)
    {
        using var response = await Http.GetAsync(url).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync().ConfigureAwait(false));
        return doc.RootElement.Clone();
    }
}
