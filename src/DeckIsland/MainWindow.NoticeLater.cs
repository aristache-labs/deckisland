using System.Windows;
using DeckIsland.Core.Notices;

namespace DeckIsland;

public partial class MainWindow
{
    private bool ReplyKeepsPage(NoticeCenter center) => false;
    private FrameworkElement? NoticeReplyStrip(Notice notice, NoticeCenter center) => null;
}
