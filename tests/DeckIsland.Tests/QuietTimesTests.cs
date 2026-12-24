using DeckIsland.Core;
using DeckIsland.Core.Notices;

internal static class QuietTimesTests
{
    public static void Run(Action<string, bool> check)
    {
        void Is(string name, bool ok) => check("Quiet times: " + name, ok);
        var at = new DateTime(2026, 12, 25, 23, 0, 0);
        static bool Yes() => true;
        static bool No() => false;
        var s = new DeckSettings();
        Is("all off by default", !QuietTimes.Chosen(s) && QuietTimes.Reason(s, at, Yes, Yes) == QuietReason.None);
        s.NoticeQuietHours = true;
        Is("hours across midnight, late", QuietTimes.Reason(s, at, No, No) == QuietReason.Hours);
        Is("hours across midnight, early", QuietTimes.Reason(s, at.Date.AddHours(6.9), No, No) == QuietReason.Hours);
        Is("hours over", QuietTimes.Reason(s, at.Date.AddHours(7), No, No) == QuietReason.None);
        s.NoticeQuietTo = s.NoticeQuietFrom;
        Is("no length is no hours", QuietTimes.Reason(s, at, No, No) == QuietReason.None);
        s = new DeckSettings { NoticeQuietFullScreen = true, NoticeQuietCapture = true };
        Is("full screen", QuietTimes.Reason(s, at, Yes, No) == QuietReason.FullScreen);
        Is("captured", QuietTimes.Reason(s, at, No, Yes) == QuietReason.Capture);
        Is("neither", QuietTimes.Reason(s, at, No, No) == QuietReason.None);
        s.NoticeQuietFrom = -5; s.NoticeQuietTo = 9000; s.Normalize();
        Is("saved times are kept in the day", s.NoticeQuietFrom == 0 && s.NoticeQuietTo == OffPeakPeriod.Day - 1);

        var now = DateTimeOffset.UtcNow;
        AttentionItem Item(string key, bool urgent) => new() { Lane = "a", Kind = AttentionKind.Notice, Key = key, Urgent = urgent, Duration = TimeSpan.FromSeconds(5) };
        bool soft = true;
        var queue = new AttentionCoordinator { PassesSuppression = item => soft && item.Urgent };
        queue.SetSuppressed(true, now, out _);
        queue.Submit(Item("message", false), now);
        Is("a message is held back", queue.Current("a") is null && queue.SuppressedCount == 1);
        queue.CountSuppressed(Item("unseen call", true));
        Is("a call no island can show is counted", queue.SuppressedCount == 2);
        queue.Submit(Item("call", true), now);
        Is("a call still shows", queue.Current("a")?.Key == "call");
        queue.SetSuppressed(true, now, out _);
        Is("and stays while the quiet time runs", queue.Current("a")?.Key == "call");
        var hovered = new AttentionCoordinator { PassesSuppression = item => item.Urgent };
        hovered.Submit(Item("card", true), now);
        hovered.Hold("a", true, now);
        hovered.SetSuppressed(true, now, out _);
        hovered.Tick(now.AddMinutes(1));
        Is("a card under the pointer stays when quiet starts", hovered.Current("a")?.Key == "card");
        soft = false;
        queue.SetSuppressed(true, now, out _);
        Is("a lock or pause ends it too, keeping the count", queue.Current("a") is null && queue.SuppressedCount >= 1);
        queue.SetSuppressed(false, now, out int arrived);
        Is("what was held is summed up", arrived >= 1 && queue.SuppressedCount == 0);
    }
}
