using DeckIsland.Core.Notices;

namespace DeckIsland;

// This panel as the notice center's coordinator sees it (ported from BrimDeck's MainWindow.Notices). step 4: IslandNotice
// presents what the coordinator starts here; until then the island's HUD shows it (App.ShowNoticeHud).
public partial class MainWindow
{
    // The coordinator's name for this panel: the main panel's stays the same when its monitor changes.
    internal string NoticeLane => _lead is null ? "main" : "display:" + (Display?.Id ?? "");
    internal bool CanShowNotices => IsVisible && !IsSuppressed && !_preview && !_poweringOff;
    // Arriving notices show on this panel: the switch of the profile it shows.
    internal bool ShowsNewNotices => Settings.NoticeIsland;

    internal void AttentionStarted(AttentionItem item)
    {
        if (!item.IsNotice) return;
        if (!CanShowNotices) { _app.Notices.Skip(this); return; }
        _app.ShowNoticeHud(item);
    }

    internal void AttentionUpdated(AttentionItem item) { if (item.IsNotice) _app.ShowNoticeHud(item, update: true); }

    internal void AttentionEnded(AttentionItem item) { if (item.IsNotice) _app.EndNoticeHud(item); }
}
