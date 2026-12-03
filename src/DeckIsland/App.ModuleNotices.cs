// Ported from BrimDeck (MoFeng2223/BrimDeck), renamed for DeckIsland.
using System.Windows.Threading;
using DeckIsland.Core;
using DeckIsland.Modules;

namespace DeckIsland;

// A module's notices (notifications.show), ported from BrimDeck. DeckIsland shows them as the island's readout (ShowHud): one at a
// time, rate-limited per module by the queue, and taken down with the module's activation.

public partial class App
{
    private readonly ModuleNoticeQueue _moduleNotices = new();
    private DispatcherTimer? _moduleNoticePump;
    private ModuleNoticeResult PostModuleNotice(string owner, CancellationToken lifetime, ModuleNotice notice)
    {
        ModuleNoticeQueue.Normalize(notice);
        if (Exiting || Dispatcher.HasShutdownStarted) return ModuleNoticeResult.Unavailable;
        if (!Dispatcher.CheckAccess()) return Dispatcher.Invoke(() => PostModuleNotice(owner, lifetime, notice));
        bool wasEmpty = _moduleNotices.Count == 0;
        var result = _moduleNotices.Enqueue(owner, lifetime, notice, DateTimeOffset.UtcNow);
        if (result != ModuleNoticeResult.Queued) return result;
        bool shown = FlushModuleNotices();
        if (_moduleNotices.Count > 0)
        {
            _moduleNoticePump ??= new(TimeSpan.FromMilliseconds(250), DispatcherPriority.Background, (_, _) => FlushModuleNotices(), Dispatcher);
            _moduleNoticePump.Start();
        }
        return shown && wasEmpty ? ModuleNoticeResult.Shown : ModuleNoticeResult.Queued;
    }
    private bool FlushModuleNotices()
    {
        if (Exiting) { _moduleNoticePump?.Stop(); return false; }
        _moduleNotices.Prune(DateTimeOffset.UtcNow);
        bool shown = false;
        if (DateTime.UtcNow >= _moduleNoticeUntil && _moduleNotices.Take(DateTimeOffset.UtcNow) is { } ticket)
        { ShowModuleNotice(ticket); shown = true; }
        if (_moduleNotices.Count == 0) _moduleNoticePump?.Stop();
        return shown;
    }
    private void DropModuleNotices(string owner, CancellationToken lifetime)
    {
        if (Dispatcher.HasShutdownStarted) return;
        void Drop()
        {
            _moduleNotices.Remove(owner, lifetime);
            if (_moduleNoticeShown is { } shown && shown.Owner == owner && shown.Lifetime == lifetime) { ClearHud(ModuleNoticeKey); _moduleNoticeShown = null; _moduleNoticeUntil = default; }
            if (_moduleNotices.Count == 0) _moduleNoticePump?.Stop();
        }
        if (Dispatcher.CheckAccess()) Drop(); else Dispatcher.BeginInvoke(Drop);
    }
    private const string ModuleNoticeKey = "module-notice";
    private ModuleNoticeQueue.Ticket? _moduleNoticeShown;
    private DateTime _moduleNoticeUntil;
    private void ShowModuleNotice(ModuleNoticeQueue.Ticket ticket)
    {
        var notice = ticket.Notice;
        var hold = TimeSpan.FromMilliseconds(notice.DurationMilliseconds);
        _moduleNoticeShown = ticket; _moduleNoticeUntil = DateTime.UtcNow + hold;
        var icon = notice.Tone switch { ModuleNoticeTone.Success => HudIcon.Done, ModuleNoticeTone.Warning => HudIcon.Cancel, _ => HudIcon.Notice };
        ShowHud(new HudMessage(ModuleNoticeKey, icon, notice.Title, Level: notice.ProgressPercent / 100, Hold: hold,
            Body: string.IsNullOrWhiteSpace(notice.Message) ? null : notice.Message, Label: ModuleName(ticket.Owner)));
    }
    private string ModuleName(string id) => Modules.Modules.FirstOrDefault(m => m.Id == id)?.Name ?? id;
}
