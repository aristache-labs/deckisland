// Input methods: ported from BrimDeck (MoFeng2223/BrimDeck). The selector and the result capsule live in App.InputMethods.cs.
namespace DeckIsland;

public partial class MainWindow
{
    internal bool CanPresentInputMethods => IsVisible && !IsSuppressed && !_preview && !_poweringOff && !Resizing;
}
