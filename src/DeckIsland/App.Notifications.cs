using System.Runtime.InteropServices;
using DeckIsland.Core;
using DeckIsland.Core.Notices;
using DeckIsland.Native;
using Windows.ApplicationModel;

namespace DeckIsland;

public enum NotificationAccess { Starting, Ready, NeedsPackage, NeedsAccess, Denied, Unavailable }

// The notice center (NoticeCenter, ported from BrimDeck) reads Windows' notifications and brim's pipe; arriving notices show on
// the island (IslandNotice) and on the notices page (MainWindow.Notices.cs).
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
}
