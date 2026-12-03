using System.Windows;

namespace DeckIsland;

// The collapsed row's notices (CompactPart.Notices), ported from BrimDeck: the unread notices (MainWindow.NoticeStrip.cs).
// step 8: the coding agents' sessions (AgentStrip, DeckSettings.NoticeStripAgents) and the merged stack
// (DeckSettings.NoticeAgentsMerged, MergedAttention) join here with the agents.
//
// The part is a fixed part, and a surface is never narrower than its fixed parts. With auto width the surface takes what it asks
// for. With a width of its own it keeps that width: the part gives up what does not fit, one step at a time (level), rather than
// widening it.
//   0 and 1: every application's icon, with the unread total.
//   2: the newest application's icon alone, with the unread total.
public partial class MainWindow
{
    private const int AttentionLevels = 3;

    private FrameworkElement? CompactAttention(double scale, int level) => NoticeStrip(scale, single: level >= 2);
}
