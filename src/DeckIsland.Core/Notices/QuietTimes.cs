namespace DeckIsland.Core;

public enum QuietReason { None, Hours, FullScreen, Capture }

/// <summary>Why notices are held back by the user's automatic quiet times, apart from Windows' own focus and lock.</summary>
public static class QuietTimes
{
    public static bool Chosen(DeckSettings s) => s.NoticeQuietHours || s.NoticeQuietFullScreen || s.NoticeQuietCapture;

    public static QuietReason Reason(DeckSettings s, DateTime local, Func<bool> fullScreen, Func<bool> captured)
    {
        if (s.NoticeQuietHours && s.NoticeQuietFrom != s.NoticeQuietTo
            && new OffPeakPeriod { Start = s.NoticeQuietFrom, End = s.NoticeQuietTo }.Contains(local)) return QuietReason.Hours;
        if (s.NoticeQuietFullScreen && fullScreen()) return QuietReason.FullScreen;
        return s.NoticeQuietCapture && captured() ? QuietReason.Capture : QuietReason.None;
    }
}
