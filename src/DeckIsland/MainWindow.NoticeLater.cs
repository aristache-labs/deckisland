using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using DeckIsland.Core.Agents;
using DeckIsland.Core.Notices;

namespace DeckIsland
{
    // What the notices page (MainWindow.Notices.cs, ported from BrimDeck) asks of parts that come in later steps, each standing in
    // for BrimDeck's own until then: there are no agent sessions yet, no mailboxes and no planner. Each later step deletes its
    // part of this file as it ports the real one.
    public partial class MainWindow
    {
        // ----- step 8: agents (BrimDeck's MainWindow.NoticeSessions.cs, AgentHookPresence, App.Agents) -----

        // The source filter offers "Agent" while a coding agent's hooks are installed or a session is known.
        private bool AgentsListed => false;
        private string? _turnsOf;
        private int _turnShown;
        private static readonly Dictionary<string, AgentSession> NoSessions = new(StringComparer.Ordinal);
        private static AgentSession? SessionOfHook(Notice notice, Dictionary<string, AgentSession> sessions) => null;
        private Dictionary<string, AgentSession> PageSessions() => NoSessions;
        private static bool IsSession(Notice notice) => false;
        private Notice SessionNotice(AgentSession session) => throw new InvalidOperationException("No agent sessions before step 8.");
        private AgentSession? SessionOf(Notice notice) => null;
        private static string SessionNoticeKey(AgentSession session) => "";
        private void ResetSessionPlaces() { }
        private static (string Text, string Color) SessionWord(AgentSession session) => ("", "");
        private string SessionMeta(AgentSession session, DateTimeOffset now) => "";
        private static int SessionRank(AgentSession session) => 0;
        private List<Notice> WithSessions(List<Notice> heads, NoticeListFilter filter, IReadOnlyList<string> terms, Dictionary<string, AgentSession> sessions) => heads;
        private FrameworkElement TurnsColumn(AgentSession session, DateTimeOffset now) => new Grid();
        private Button TurnsButton(AgentSession session) => new();
        private static FrameworkElement SessionSummary(IEnumerable<AgentSession> sessions) => new Grid();
        private Button SessionDeleteButton(AgentSession session, NoticeCenter center) => new();
        private FrameworkElement SessionColumn(Notice notice, AgentSession session, NoticeCenter center, DateTimeOffset now, bool allWords) => new Grid();

        // A dot and the words centred together by the letters as drawn (BrimDeck keeps it in MainWindow.NoticeSessions.cs).
        internal static StackPanel DotWords(string text, double size, double height, string dot, string color, double gap, FontWeight? weight = null)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            line.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = UI.Brush(dot), Margin = new Thickness(0, 0, gap, 0), VerticalAlignment = VerticalAlignment.Center });
            var words = AgendaDraw.Label(text, size, color, weight);
            var box = new Border { Height = height, Child = words, VerticalAlignment = VerticalAlignment.Center };
            words.FitHeight(box, height, text);
            line.Children.Add(box);
            return line;
        }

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
