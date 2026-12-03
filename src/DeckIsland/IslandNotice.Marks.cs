using System.Windows;
using DeckIsland.Core.Agents;
using DeckIsland.Core.Notices;

namespace DeckIsland;

// The marks an arriving notice shows that are not its application's icon (ported from BrimDeck's IslandNotice.Marks).
// BrimDeck's call marks (a ringing phone with its time) are left out: calls come only from the chat readers, which are not
// ported. step 8: a coding agent's approval or question (the tool's icon in the waiting state's ring, what it waits for at the
// right) comes with the agents; until then no notice has a mark of its own.
internal sealed partial class IslandNotice
{
    // The session a coding agent's notice waits for an answer from, and what it waits for; null for any other notice.
    private static (string Harness, AgentState State)? AgentAsk(Notice? notice)
        => notice is { Awaited: true } && AgentKeys.Ask(notice.ReplaceKey) is var (harness, _)
            ? (harness, notice.Questions.Count > 0 ? AgentState.Question : AgentState.Approval) : null;

    // step 8: the agent's icon in its state's ring.
    private static FrameworkElement? OwnMark(double size) => null;

    // Whether the icon that arrived is the one a coding agent's notice shows (step 8).
    private static bool OwnMarkIcon(string iconRef) => false;

    // The words at the right of the content, left of the buttons (step 8: what an agent waits for). Returns the room they take.
    private static double BuildTrailing(double scale, double left, double available, double gap) => 0;
}
