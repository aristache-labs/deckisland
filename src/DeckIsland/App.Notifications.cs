using System.Runtime.InteropServices;
using DeckIsland.Core;
using DeckIsland.Core.Notices;
using DeckIsland.Native;
using Windows.ApplicationModel;

namespace DeckIsland;

public enum NotificationAccess { Starting, Ready, NeedsPackage, NeedsAccess, Denied, Unavailable }

// The notice center (NoticeCenter, ported from BrimDeck) reads Windows' notifications and brim's pipe. Until IslandNotice
// (step 4) and the new notices page (step 6) arrive, its notices show through the island's HUD and the Notifications page.
public partial class App
{
    // What the settings page says about reading Windows' notifications. The sparse package (scripts/notifications/register.ps1)
    // still gives DeckIsland its identity; without it Windows may refuse access altogether.
    internal NotificationAccess NotificationAccess => Notices?.WindowsState switch
    {
        NoticeSourceState.EventLog or NoticeSourceState.Polling => NotificationAccess.Ready,
        NoticeSourceState.NeedsAccess or NoticeSourceState.Denied when !HasPackageIdentity() => NotificationAccess.NeedsPackage,
        NoticeSourceState.NeedsAccess => NotificationAccess.NeedsAccess,
        NoticeSourceState.Denied => NotificationAccess.Denied,
        NoticeSourceState.Failed => NotificationAccess.Unavailable,
        _ => NotificationAccess.Starting
    };

    private static bool HasPackageIdentity()
    {
        try { return Package.Current.Id is not null; }
        catch (InvalidOperationException) { return false; }
        catch (COMException) { return false; }
    }

    // ----- The Notifications page (step 6 replaces it with BrimDeck's notices page) -----

    internal event Action? NoticesChanged;
    // The recent notices, newest first, as the Notifications page lists them.
    internal IReadOnlyList<NoticeItem> NoticeItems => Notices.Hub.Notices.OrderByDescending(notice => notice.ReceivedAt)
        .Select(notice => new NoticeItem(notice.AppName, notice.Title, notice.Body, notice.ReceivedAt, Logo(notice), notice.AppId, notice.Id)).ToList();
    internal void ClearNotices() => Notices.Clear();
    internal void DismissNotice(NoticeItem item) { if (item.Id is { } id && Notices.Hub.Find(id) is { } notice) Notices.Delete(notice); }
    private void BridgeNotices() => NoticesChanged?.Invoke();

    // ----- The island's HUD (step 4 replaces it with IslandNotice) -----

    // Application logos by app id, read once each (WindowsNoticeSource.LogoAsync); null while being read or when there is none.
    private readonly Dictionary<string, byte[]?> _noticeLogos = new(StringComparer.OrdinalIgnoreCase);
    private string? _noticeHud;

    private byte[]? Logo(Notice notice)
    {
        if (notice.Origin != NoticeOrigin.Windows || notice.AppId.Length == 0) return null;
        if (_noticeLogos.TryGetValue(notice.AppId, out var logo)) return logo;
        _noticeLogos[notice.AppId] = null;
        _ = LoadLogoAsync(notice.AppId);
        return null;
    }

    private async Task LoadLogoAsync(string appId)
    {
        byte[]? logo = null;
        try { logo = await Notices.WindowsLogoAsync(appId); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { NoticeCenter.Log(ex); }
        if (logo is null || Exiting) return;
        _noticeLogos[appId] = logo;
        NoticesChanged?.Invoke();
        // The notice showing now gets its picture.
        foreach (var deck in Decks)
            if (Notices.Attention.Current(deck.NoticeLane) is { IsNotice: true, Payload: Notice shown } item && shown.AppId == appId) { _noticeHud = null; ShowNoticeHud(item); break; }
    }

    // Called by each panel the coordinator shows the item on; the HUD is one for every panel, so it shows once.
    internal void ShowNoticeHud(AttentionItem item, bool update = false)
    {
        string key = "notice:" + item.Key;
        var hold = item.Persistent ? item.Limit ?? AttentionCoordinator.PersistentLimit : item.Duration;
        if (item.Payload is Notice notice)
        {
            if (_noticeHud == key && !update) return;
            _noticeHud = key;
            string title = notice.Title.Length > 0 ? notice.Title : notice.AppName, body = notice.Body.Length > 0 ? notice.Body : notice.AppName;
            ShowHud(new(key, HudIcon.Notice, title, Hold: hold, Lit: true, Label: $"{notice.AppName}: {notice.Title} {notice.Body}".Trim(), Body: body, Picture: Logo(notice)));
        }
        else if (item.Payload is int arrived && _noticeHud != key)
        {
            // What arrived while notices were held back (quiet times, pause), in one line.
            _noticeHud = key;
            string text = Loc.T($"{arrived} 条新通知", arrived == 1 ? "1 new notice" : $"{arrived} new notices");
            ShowHud(new(key, HudIcon.Notice, text, Hold: hold, Lit: true, Label: text));
        }
    }

    // Ended on a panel: the HUD goes once no panel shows the item any more (it was handled, deleted, or its time ran out).
    internal void EndNoticeHud(AttentionItem item)
    {
        if (Decks.Any(deck => Notices.Attention.Current(deck.NoticeLane)?.Key == item.Key)) return;
        string key = "notice:" + item.Key;
        if (_noticeHud == key) _noticeHud = null;
        ClearHud(key);
    }
}
