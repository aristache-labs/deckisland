using System.Windows;
using DeckIsland.Core;
using DeckIsland.Core.Notices;

namespace DeckIsland;

// The panel's part of dynamic notices (ported from BrimDeck's MainWindow.Notices): its lane in the attention coordinator and the
// notice shown on its island (IslandNotice). While the panel is open, arriving notices do not show on the island: the coordinator
// keeps them for the panel's page and plays their sound once (AttentionCoordinator.SetBusy, NoticeCenter.DeckExpanded); one that
// arrives once the pointer has left the panel waits for it to close and then shows from the island (DeckLeaving).
// step 6: the notices page itself (rows, focus, filters, search) comes with BrimDeck's notices page; until then the Notifications
// page lists the recent notices and a notice opens that page.
public partial class MainWindow
{
    private IslandNotice? _noticeWindow;
    private bool _noticesSubscribed, _keepPageOnOpen;

    // The coordinator's name for this panel: the main panel's stays the same when its monitor changes.
    internal string NoticeLane => _lead is null ? "main" : "display:" + (Display?.Id ?? "");
    // Nothing starts while the panel powers off.
    internal bool CanShowNotices => IsVisible && !IsSuppressed && !_preview && !_poweringOff;
    // Arriving notices show on this panel: the switch of the profile it shows.
    internal bool ShowsNewNotices => Settings.NoticeIsland;
    private bool NoticeCovering => _noticeWindow?.Covering == true;

    private void SubscribeNotices()
    {
        if (_retiring || _noticesSubscribed || _app.Notices is null) return;
        _noticesSubscribed = true;
        _app.Notices.Changed += NoticeStripChanged;
        _app.Notices.Icons.Loaded += NoticeStripIconLoaded;
        PrepareNoticeWindow();
    }

    // The first notice builds the notice window (its window, its theme's materials, its fonts), which took the UI thread tens of
    // milliseconds in the middle of the notice's own arrival. It is built a few seconds after the panel has started, while
    // nothing moves, with no window shown.
    private void PrepareNoticeWindow()
    {
        var timer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.ApplicationIdle, Dispatcher) { Interval = TimeSpan.FromSeconds(6) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (_noticesSubscribed && _noticeWindow is null && !_expanded && !_booting && !_bootWaiting && CanShowNotices && Settings.NoticeIsland) (_noticeWindow = new IslandNotice(this, _app)).Prepare();
        };
        timer.Start();
    }

    private void CloseNotices()
    {
        if (_noticesSubscribed) { _app.Notices.Changed -= NoticeStripChanged; _app.Notices.Icons.Loaded -= NoticeStripIconLoaded; }
        _noticesSubscribed = false;
        _noticeWindow?.Close(); _noticeWindow = null;
        _bootNotice?.Stop(); _noticeAfterBoot = null;
        _app.Notices?.DeckRetired(this);
    }

    // ----- The coordinator's steps for this panel -----

    // Track changes (AttentionKind.Track) are not submitted in DeckIsland: its music part shows the song itself.
    internal void AttentionStarted(AttentionItem item)
    {
        if (item.Kind is not (AttentionKind.Notice or AttentionKind.Summary)) { _app.Notices.Skip(this); return; }
        if (!CanShowNotices) { _app.Notices.Skip(this); return; }
        // One that arrives while the panel boots, closes or moves waits for it: covering the island then would hide the boot, and
        // the island would show in the wrong shape.
        if (HoldsNotices) { ShowAfterBoot(item); return; }
        (_noticeWindow ??= new IslandNotice(this, _app)).Present(item);
    }

    internal void AttentionEnded(AttentionItem item)
    {
        if (!item.IsNotice) return;
        if (_noticeAfterBoot?.Key == item.Key) _noticeAfterBoot = null;
        _noticeWindow?.End(item);
        // Ended because the panel opened: no exit motion over the opening panel.
        if (_expanded) _noticeWindow?.Abort();
    }

    internal void AttentionUpdated(AttentionItem item)
    {
        if (!item.IsNotice) return;
        if (_noticeAfterBoot?.Key == item.Key) _noticeAfterBoot = item;
        else _noticeWindow?.Update(item);
    }

    private AttentionItem? _noticeAfterBoot;
    private System.Windows.Threading.DispatcherTimer? _bootNotice;
    // When the held notice started waiting. A boot that never ends holds it no longer than BootNoticeLimit; the notice then shows
    // over whatever the island is.
    private long _bootNoticeSince;
    private const int BootNoticeLimit = 10_000;
    // When the panel's closing ends (SetExpanded); 0 when it is not closing.
    private long _collapseEnds;
    // A notice waits for the boot to play, for the panel to finish closing, and for the island to reach the width its content
    // last asked for; and while this island is being moved.
    private bool HoldsNotices => BootHoldsPointer || MovingIsland || Environment.TickCount64 < Math.Max(_collapseEnds, _contentResizeEnds);
    // From the double click that starts move mode until the island has settled where it was dropped.
    private bool MovingIsland => _moveArmed || _moveOverlay is not null || _edgeClearing || _edgeArriving;

    // Shows the item once the boot has played and the panel has closed; ended or updated meanwhile, the latest wins.
    private void ShowAfterBoot(AttentionItem item)
    {
        _noticeAfterBoot = item;
        if (_bootNotice is null)
        {
            _bootNotice = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Normal, Dispatcher);
            _bootNotice.Tick += (_, _) =>
            {
                long now = Environment.TickCount64;
                // A move has no known end: the next look is in 100 ms, and the limit counts from its end.
                if (MovingIsland && _noticeAfterBoot is not null) { _bootNoticeSince = now; _bootNotice.Interval = TimeSpan.FromMilliseconds(100); return; }
                if (HoldsNotices && _noticeAfterBoot is not null && now - _bootNoticeSince < BootNoticeLimit) { _bootNotice.Interval = BootNoticeWait(now); return; }
                _bootNotice.Stop();
                if (_noticeAfterBoot is not { } waiting) return;
                _noticeAfterBoot = null;
                if (!CanShowNotices || _expanded) { _app.Notices.Skip(this); return; }
                (_noticeWindow ??= new IslandNotice(this, _app)).Present(waiting);
            };
        }
        if (!_bootNotice.IsEnabled) _bootNoticeSince = Environment.TickCount64;
        _bootNotice.Interval = BootNoticeWait(Environment.TickCount64);
        _bootNotice.Start();
    }

    // Until the boot's or the closing's end, or a short look while the boot still waits, never past the limit.
    private TimeSpan BootNoticeWait(long now)
    {
        long ends = Math.Max(_bootEnds, Math.Max(_collapseEnds, _contentResizeEnds));
        long wait = _bootWaiting || ends <= now ? 100 : ends - now + 1;
        return TimeSpan.FromMilliseconds(Math.Clamp(wait, 1, Math.Max(1, _bootNoticeSince + BootNoticeLimit - now)));
    }

    // While a notice covers the island, the island itself is not drawn (see IslandNotice.Present and Finish). A notice that has
    // gone back into the island (reveal) leaves it without content; the island's own content then fades back in.
    private bool _islandCovered;
    internal void SetIslandCovered(bool covered, bool reveal = false)
    {
        _islandCovered = covered;
        HoverZone.Visibility = covered ? Visibility.Hidden : Visibility.Visible;
        if (covered) return;
        // The width the content asked for while the notice showed is taken once this call is done: it is reached from inside
        // SetExpanded (the panel opening over the notice) and ApplySettings, which a fit must not run within.
        if (_fitAfterNotice) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, FitCompactToContent);
        if (!_compactFaded) return;
        _compactFaded = false;
        bool fade = reveal && Soft.Enabled && !_expanded && !_poweringOff && !BootHoldsPointer;
        if (fade) Animate(Compact, OpacityProperty, 1, IslandNotice.FadeIn, new Track(0, 1), Soft.Out);
        else SetImmediate(Compact, OpacityProperty, 1d);
    }

    // The island's own content fades out before a notice takes the island, so the notice's words come in after it rather than over
    // it; done follows once it has gone (at once when nothing fades: the indicator has no content, an open panel, no animations).
    private bool _compactFaded;
    internal void FadeIslandContent(Action done)
    {
        if (_expanded || _poweringOff || BootHoldsPointer || !Soft.Enabled || Compact.Visibility != Visibility.Visible || Collapsed.Style == CompactStyle.Line) { done(); return; }
        _compactFaded = true;
        Animate(Compact, OpacityProperty, 0, IslandNotice.FadeOut, new Track(0, 1), Soft.InOut, done);
    }

    // While a notice shows on the island the island keeps its width (FitCompactToContent).
    private bool NoticeHoldsWidth => _islandCovered || _noticeWindow?.Item is not null;
    // The content asked for a new width while a notice held the island's.
    private bool _fitAfterNotice;

    // The panel has just closed: the unread count is not built while it is open (NoticeStripChanged), so what changed meanwhile
    // shows now.
    private void RefreshNoticeStrip()
    {
        if (_expanded || !Settings.ShowsNotices(EffectiveStyle)) return;
        var (count, apps) = NoticeStripContent();
        if (NoticeStripKey(count, apps) != _noticeStripShown) RenderCompact();
    }

    // The island moved or changed style, or the theme changed: a shown notice follows.
    private void NoticesLayoutChanged() => _noticeWindow?.Refresh();

    // The frame of the edge the island hangs from, in which Collapsed.Surface is given (MainWindow.Edge.cs).
    internal EdgeFrame Frame => _frame;

    // shortcut: BrimDeck lets a plain notice whose sender asks for a collapsed part's place (Notice.Slot) draw over that part alone;
    // DeckIsland's collapsed row does not tag its parts yet, so such a notice takes the whole island. Port BrimDeck's
    // CompactPartOf tagging (MainWindow.Hover.cs) when a sender needs it.
    internal Rect? CompactPartBounds(CompactPart part) => null;

    // Opens the panel on the notices page with the notice in front, as the expand hotkey opens it. byKey: the notices hotkey,
    // rather than the pointer resting on a notice on the island. step 6: BrimDeck's notices page and its focus; until then the
    // Notifications page, which lists the recent notices.
    internal void OpenNoticesPage(bool byKey = true, string? focus = null)
    {
        if (!DeckPages.Shown(Settings, DeckPage.Notifications)) { OpenFromHotkey(byKey: byKey); return; }
        if (_expanded) { SelectPage(DeckPage.Notifications); return; }
        SelectPage(DeckPage.Notifications, remember: false);
        // The opening keeps that page (ApplyDefaultMusicPage).
        _keepPageOnOpen = true;
        try { OpenFromHotkey(byKey: byKey); } finally { _keepPageOnOpen = false; }
    }
}
