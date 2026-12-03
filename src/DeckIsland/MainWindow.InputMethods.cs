// Input methods: ported from BrimDeck (MoFeng2223/BrimDeck). The selector and the result capsule live in App.InputMethods.cs.
using DeckIsland.Core;

namespace DeckIsland;

public partial class MainWindow
{
    internal (DipRect Work, DipRect Anchor, ScreenEdge Edge) InputMethodPopupFrame
    {
        get
        {
            DipRect Screen(DipRect rect) => rect with { X = rect.X + MonitorBoundsDip.X, Y = rect.Y + MonitorBoundsDip.Y };
            return (Screen(_screenWork), Screen(_frame.ToScreen(Collapsed.Surface)), _frame.Edge);
        }
    }

    internal bool CanPresentInputMethods => IsVisible && !IsSuppressed && !_preview && !_poweringOff && !Resizing;
}
