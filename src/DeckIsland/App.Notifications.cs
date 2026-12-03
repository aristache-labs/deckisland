using System.Runtime.InteropServices;
using DeckIsland.Core;
using DeckIsland.Core.Notices;
using DeckIsland.Native;
using Windows.ApplicationModel;

namespace DeckIsland;

public enum NotificationAccess { Starting, Ready, NeedsPackage, NeedsAccess, Denied, Unavailable }

// The notice center (NoticeCenter, ported from BrimDeck) reads Windows' notifications and brim's pipe; arriving notices show on
// the island (IslandNotice). Until the new notices page (step 6) arrives, the Notifications page lists them.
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

    // Application logos by app id for the Notifications page, read once each (WindowsNoticeSource.LogoAsync); null while being
    // read or when there is none. step 6: the notices page draws NoticeIcons instead.
    private readonly Dictionary<string, byte[]?> _noticeLogos = new(StringComparer.OrdinalIgnoreCase);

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
    }
}
