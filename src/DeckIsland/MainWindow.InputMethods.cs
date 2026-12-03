// Input methods: ported from BrimDeck (MoFeng2223/BrimDeck).
using DeckIsland.Core;

namespace DeckIsland;

public partial class MainWindow
{
    private InputMethodSelector? _inputMethodSelection;
    private bool _inputMethodWasExpanded;
    internal bool CanPresentInputMethods => IsVisible && !IsSuppressed && !_preview && !_poweringOff && !Resizing;

    internal void ShowInputMethodSelection(InputMethodCycle cycle, string hint)
    {
        bool opening = _inputMethodSelection is null;
        if (opening)
        {
            _inputMethodWasExpanded = _expanded;
            _hover.Stop(); _leave.Stop(); _pageSwitchHold.Stop();
            _inputMethodSelection = new InputMethodSelector { IsHitTestVisible = false, Focusable = false };
            ExpandedContent.Children.Add(_inputMethodSelection);
            System.Diagnostics.Debug.Assert(System.Windows.Window.GetWindow(_inputMethodSelection) == this);
        }
        _inputMethodSelection!.Present(cycle, this, hint);
        if (opening) SetExpanded(true);
    }

    internal void EndInputMethodSelection()
    {
        if (_inputMethodSelection is not { } selector) return;
        ExpandedContent.Children.Remove(selector);
        _inputMethodSelection = null;
        SetExpanded(_inputMethodWasExpanded && CanPresentInputMethods);
    }
}
