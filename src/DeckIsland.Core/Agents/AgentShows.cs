using DeckIsland.Core.Notices;

namespace DeckIsland.Core.Agents;

// How a notice shows on the island: its level, its look, and how long it stays at most while it stays until handled.
public sealed record NoticeShow(NoticeLevel Level, NoticeStyle Style, TimeSpan Stay)
{
    // How long it is on the island once it shows: a staying notice at most its Stay, a flashing (or plain) one its look's
    // Seconds; nothing for one that does not show.
    public TimeSpan OnIsland => Level switch
    {
        NoticeLevel.Silent => TimeSpan.Zero, NoticeLevel.Persistent => Stay, _ => TimeSpan.FromSeconds(Style.Seconds)
    };
}

// How a notice shows on the island (ported from BrimDeck's AgentShows). step 8: the coding agents' moments (Moment, LookOf, Of,
// Wait) come with the rest of AgentShows; until then every notice shows as its level says (General).
public static class AgentShows
{
    // Every notice: its level (NoticeLevels.Resolve), the look of that level (the application's own, else the settings'),
    // and a staying one stays the settings' time, or its sender's (Notice.Timeout) when shorter.
    public static NoticeShow General(Notice notice, NoticeAppRule? rule, DeckSettings settings, DateTimeOffset now)
    {
        var level = NoticeLevels.Resolve(notice, rule, now);
        var most = TimeSpan.FromSeconds(settings.NoticeStaySeconds);
        return new(level, NoticeLevelStyles.Of(level, rule, settings.NoticeStyles, notice.Call), notice.Timeout is { } asked && asked < most ? asked : most);
    }
}
