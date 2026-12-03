using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using DeckIsland.Core.Agents;
using DeckIsland.Core.Notices;

namespace DeckIsland
{
    // What the notices page (MainWindow.Notices.cs, ported from BrimDeck) asks of parts that come in later steps, each standing in
    // for BrimDeck's own until then: there are no mailboxes and no planner yet. Each later step deletes its
    // part of this file as it ports the real one.
    public partial class MainWindow
    {
        // ----- step 9: mailboxes (Settings.MailAccounts) -----

        // The source filter offers "Mail" while a mailbox is set.
        private bool MailboxesSet => false;

        // ----- step 11: the planner (BrimDeck's MainWindow.NoticeAgenda.cs, MainWindow.NoticeForm.cs, AgendaReminders) -----

        // "Add event" and "Add to-do" stay hidden until the planner comes.
        private Button[] NoticeAddButtons(Notice notice) => [];
        private string AgendaKey(Notice notice) => "";
        private string NoticeAgendaRowKey(Notice notice, DateTimeOffset now) => "";
        private void AddNoticeAgendaMark(TextBlock line, Notice notice, DateTimeOffset now) { }
        private FrameworkElement? NoticeAgendaStrip(Notice notice) => null;
        internal bool AgendaReminderAction(Notice notice, string key, TimeSpan? delay = null, DateTime? at = null) => false;
        internal void AgendaKeyboard(TextBox box) => TakeKeyboardOnClick(box);
        private void KeepNoticeForm(Notice? focus) { }
        private bool NoticeFormOpen(Notice notice) => false;
        private bool NoticeFormKeepsPage(NoticeCenter center) => false;
        private FrameworkElement? NoticeFormFor(Notice notice, FrameworkElement status, FrameworkElement hero) => null;

        private static class AgendaReminders
        {
            public const string SnoozeAction = "deckisland:agenda-snooze";
            public static bool Owns(Notice notice) => false;
        }

        // ----- Not ported: answering a chat in place (BrimDeck's MainWindow.NoticeReply.cs, WeChat) -----

        private bool ReplyKeepsPage(NoticeCenter center) => false;
        private FrameworkElement? NoticeReplyStrip(Notice notice, NoticeCenter center) => null;
    }
}
