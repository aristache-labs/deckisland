using DeckIsland.Core;
using DeckIsland.Core.Notices;

// The Apps settings page's two switches as the notice hub sees them, through DeckSettings (NoticeRule, NoticeReceives): Receive off
// drops an application's notices, Island off (Silent) keeps them in the list without showing them, and removing the rule gives
// the defaults back. The page writes only these rules; the banner switch is Windows' own (NoticeBannerTests).
internal static class NoticeAppsPageTests
{
    private static NoticeInput From(string key, string id) => new() { Origin = NoticeOrigin.Windows, AppKey = key, AppName = key, InstanceKey = id, Title = "Hi" };

    public static void Run(Action<string, bool> check)
    {
        var settings = new DeckSettings();
        var hub = new NoticeHub(key => settings.NoticeRule(key), key => settings.NoticeReceives(key));
        var now = DateTimeOffset.UtcNow;
        check("Apps: an application with no rule is received and shown", hub.Receive(From("windows:A", "1"), now) is { Receipt: NoticeReceipt.Accepted, Present: true });
        settings.NoticeApps.Add(new NoticeAppRule { Key = "windows:A", Name = "A", Level = NoticeLevel.Silent });
        var silent = hub.Receive(From("windows:A", "2"), now);
        check("Apps: Island off keeps the notice in the list and off the island", silent.Receipt == NoticeReceipt.Accepted && !silent.Present && hub.Notices.Contains(silent.Notice!));
        settings.NoticeApps[0].Enabled = false;
        int before = hub.Notices.Count;
        check("Apps: Receive off drops the notice", hub.Receive(From("windows:A", "3"), now).Receipt == NoticeReceipt.Filtered && hub.Notices.Count == before && !settings.NoticeReceives("windows:A"));
        settings.NoticeApps.RemoveAll(rule => rule.Key == "windows:A");
        check("Apps: removing the rule gives the defaults back", hub.Receive(From("windows:A", "4"), now) is { Receipt: NoticeReceipt.Accepted, Present: true } && settings.NoticeReceives("windows:A"));
        check("Apps: only a Windows application or a flash chat belongs on the list; an unnamed sender does not",
            NoticeKeys.OnAppList("windows:A") && !NoticeKeys.OnAppList(NoticeKeys.UnknownWindowsApp) && !NoticeKeys.OnAppList("cli:deploy"));
    }
}
